using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Shop.Application.Abstractions;
using Shop.Domain.Entities;
using Shop.Infrastructure.Notifications;
using Shop.Infrastructure.Payments;

namespace Shop.Infrastructure.Persistence;

public sealed class EntityReturnService(
    CommerceDbContext dbContext,
    IPaymentService paymentService,
    IConfiguration configuration) : IReturnService
{
    private const int MaximumReturnItems = 50;

    public async Task<ReturnRequestDto> CreateAsync(
        Guid customerId,
        CreateReturnRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.OrderId == Guid.Empty ||
            customerId == Guid.Empty ||
            string.IsNullOrWhiteSpace(request.Reason) ||
            request.Reason.Trim().Length > 500 ||
            request.Items is null ||
            request.Items.Count is 0 or > MaximumReturnItems ||
            request.Items.Any(item => item.OrderItemId == Guid.Empty || item.Quantity <= 0) ||
            request.Items.Select(item => item.OrderItemId).Distinct().Count() != request.Items.Count ||
            !IsValidEvidenceUrl(request.EvidenceUrl))
        {
            throw new ArgumentException("Provide an order, reason, HTTPS evidence URL, and unique positive item quantities.");
        }

        var configuredWindow = configuration["Returns:WindowDays"];
        var windowDays = configuredWindow is null
            ? 30
            : int.TryParse(configuredWindow, out var parsedWindow)
                ? parsedWindow
                : throw new InvalidOperationException("Returns:WindowDays must be a positive integer.");
        if (windowDays is < 1 or > 365)
        {
            throw new InvalidOperationException("Returns:WindowDays must be between 1 and 365.");
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.Serializable,
            cancellationToken);
        var order = await dbContext.Orders.Include(item => item.Items)
            .Include(item => item.StatusHistory)
            .FirstOrDefaultAsync(item => item.Id == request.OrderId && item.CustomerId == customerId, cancellationToken)
            ?? throw new KeyNotFoundException("Order not found.");
        var deliveredAt = order.StatusHistory
            .Where(history => history.Status == "Delivered")
            .Select(history => (DateTimeOffset?)history.OccurredAtUtc)
            .Max();
        if (order.Status != "Delivered" || deliveredAt is null ||
            deliveredAt.Value.AddDays(windowDays) < DateTimeOffset.UtcNow)
        {
            throw new InvalidOperationException($"Returns are available only within {windowDays} days of delivery.");
        }

        var requestedIds = request.Items.Select(item => item.OrderItemId).ToList();
        var orderItems = order.Items.Where(item => requestedIds.Contains(item.Id)).ToDictionary(item => item.Id);
        if (orderItems.Count != requestedIds.Count)
        {
            throw new ArgumentException("Every return item must belong to the selected order.");
        }

        var priorQuantities = await dbContext.ReturnItems.AsNoTracking()
            .Where(item => item.ReturnRequest!.OrderId == order.Id &&
                           item.ReturnRequest.Status != "Rejected" &&
                           item.ReturnRequest.Status != "Cancelled")
            .GroupBy(item => item.OrderItemId)
            .Select(group => new { OrderItemId = group.Key, Quantity = group.Sum(item => item.Quantity) })
            .ToDictionaryAsync(item => item.OrderItemId, item => item.Quantity, cancellationToken);
        foreach (var requested in request.Items)
        {
            var remaining = orderItems[requested.OrderItemId].Quantity -
                            priorQuantities.GetValueOrDefault(requested.OrderItemId);
            if (requested.Quantity > remaining)
            {
                throw new InvalidOperationException("The requested quantity exceeds the unreturned quantity for an order item.");
            }
        }

        var now = DateTimeOffset.UtcNow;
        var returnRequest = new ReturnRequest
        {
            Id = Guid.NewGuid(),
            OrderId = order.Id,
            CustomerId = customerId,
            Reason = request.Reason.Trim(),
            EvidenceUrl = request.EvidenceUrl?.Trim(),
            Status = "Submitted",
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
            Items = request.Items.Select(item => new ReturnItem
            {
                Id = Guid.NewGuid(),
                OrderItemId = item.OrderItemId,
                Quantity = item.Quantity,
                OrderItem = orderItems[item.OrderItemId]
            }).ToList(),
            StatusHistory =
            [
                NewHistory(Guid.Empty, "Submitted", "Customer submitted a return request.", customerId, now)
            ]
        };
        foreach (var history in returnRequest.StatusHistory)
        {
            history.ReturnRequest = returnRequest;
        }

        dbContext.ReturnRequests.Add(returnRequest);
        EnqueueStatus(returnRequest, order.OrderNumber);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Map(returnRequest, order);
    }

    public async Task<IReadOnlyList<ReturnRequestDto>> GetCustomerRequestsAsync(
        Guid customerId,
        CancellationToken cancellationToken = default)
    {
        var requests = await LoadRequests()
            .Where(request => request.CustomerId == customerId)
            .OrderByDescending(request => request.CreatedAtUtc)
            .Take(100)
            .ToListAsync(cancellationToken);
        return requests.Select(Map).ToList();
    }

    public async Task<ReturnRequestDto?> GetAsync(
        Guid requestId,
        Guid? customerId,
        CancellationToken cancellationToken = default)
    {
        var request = await LoadRequests()
            .FirstOrDefaultAsync(
                item => item.Id == requestId && (!customerId.HasValue || item.CustomerId == customerId.Value),
                cancellationToken);
        return request is null ? null : Map(request);
    }

    public async Task<IReadOnlyList<ReturnRequestDto>> GetAdminRequestsAsync(
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        if (page < 1 || pageSize is < 1 or > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(page), "Page must be positive and page size must be between 1 and 100.");
        }

        var requests = await LoadRequests()
            .OrderByDescending(request => request.CreatedAtUtc)
            .ThenBy(request => request.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
        return requests.Select(Map).ToList();
    }

    public async Task<ReturnRequestDto> ReviewAsync(
        Guid requestId,
        bool approve,
        string note,
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(note) || note.Trim().Length > 500)
        {
            throw new ArgumentException("A decision note of at most 500 characters is required.", nameof(note));
        }

        var request = await LoadRequests()
            .FirstOrDefaultAsync(item => item.Id == requestId, cancellationToken)
            ?? throw new KeyNotFoundException("Return request not found.");
        if (request.Status != "Submitted")
        {
            throw new InvalidOperationException("Only submitted return requests can be approved or rejected.");
        }

        var now = DateTimeOffset.UtcNow;
        request.Status = approve ? "Approved" : "Rejected";
        request.DecisionNote = note.Trim();
        request.ReviewedByCustomerId = actorId;
        request.UpdatedAtUtc = now;
        request.StatusHistory.Add(NewHistory(
            request.Id,
            request.Status,
            request.DecisionNote,
            actorId,
            now));
        EnqueueStatus(request, request.Order!.OrderNumber);
        await dbContext.SaveChangesAsync(cancellationToken);
        return Map(request);
    }

    public async Task<ReturnRequestDto> InspectAsync(
        Guid requestId,
        ReturnInspectionRequest request,
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Note) ||
            request.Note.Trim().Length > 500 ||
            request.Items is null ||
            request.Items.Count is 0 or > MaximumReturnItems ||
            request.Items.Any(item => item.ReturnItemId == Guid.Empty ||
                                      string.IsNullOrWhiteSpace(item.Condition) ||
                                      item.Condition.Trim().Length > 100) ||
            request.Items.Select(item => item.ReturnItemId).Distinct().Count() != request.Items.Count)
        {
            throw new ArgumentException("Provide inspection notes and a condition for each unique returned item.");
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.Serializable,
            cancellationToken);
        var returnRequest = await LoadRequests()
            .FirstOrDefaultAsync(item => item.Id == requestId, cancellationToken)
            ?? throw new KeyNotFoundException("Return request not found.");
        if (returnRequest.Status != "Approved")
        {
            throw new InvalidOperationException("Only approved returns can be inspected.");
        }

        var inspectionById = request.Items.ToDictionary(item => item.ReturnItemId);
        if (inspectionById.Count != returnRequest.Items.Count ||
            returnRequest.Items.Any(item => !inspectionById.ContainsKey(item.Id)))
        {
            throw new ArgumentException("Inspection must include every item in the return request exactly once.");
        }

        var now = DateTimeOffset.UtcNow;
        foreach (var item in returnRequest.Items)
        {
            var inspection = inspectionById[item.Id];
            item.InspectionCondition = inspection.Condition.Trim();
            item.Restock = inspection.Restock;
            if (!inspection.Restock)
            {
                continue;
            }

            var orderItem = item.OrderItem!;
            if (orderItem.ProductVariantId.HasValue)
            {
                var variantRows = await dbContext.ProductVariants
                    .Where(variant => variant.Id == orderItem.ProductVariantId.Value &&
                                      variant.ProductId == orderItem.ProductId &&
                                      variant.StockQuantity <= int.MaxValue - item.Quantity)
                    .ExecuteUpdateAsync(
                        setters => setters.SetProperty(
                            variant => variant.StockQuantity,
                            variant => variant.StockQuantity + item.Quantity),
                        cancellationToken);
                if (variantRows != 1)
                {
                    throw new InvalidOperationException("Could not safely restock the returned product variant.");
                }

                var productRows = await dbContext.Products
                    .Where(product => product.Id == orderItem.ProductId &&
                                      product.StockQuantity <= int.MaxValue - item.Quantity)
                    .ExecuteUpdateAsync(
                        setters => setters.SetProperty(
                            product => product.StockQuantity,
                            product => product.StockQuantity + item.Quantity),
                        cancellationToken);
                if (productRows != 1)
                {
                    throw new InvalidOperationException("Could not safely update the product stock summary.");
                }
            }
            else
            {
                var productRows = await dbContext.Products
                    .Where(product => product.Id == orderItem.ProductId &&
                                      product.StockQuantity <= int.MaxValue - item.Quantity &&
                                      !product.Variants.Any(variant => variant.IsActive))
                    .ExecuteUpdateAsync(
                        setters => setters.SetProperty(
                            product => product.StockQuantity,
                            product => product.StockQuantity + item.Quantity),
                        cancellationToken);
                if (productRows != 1)
                {
                    throw new InvalidOperationException("Could not safely restock the returned product.");
                }
            }

            dbContext.StockMovements.Add(new StockMovement
            {
                Id = Guid.NewGuid(),
                ProductId = orderItem.ProductId,
                ProductVariantId = orderItem.ProductVariantId,
                QuantityDelta = item.Quantity,
                Type = "ReturnRestock",
                Reason = $"Restocked return {returnRequest.Id:N}. {request.Note.Trim()}",
                ReferenceId = item.Id,
                CreatedByCustomerId = actorId,
                CreatedAtUtc = now
            });
            item.RestockApplied = true;
        }

        returnRequest.Status = "Inspected";
        returnRequest.InspectionNote = request.Note.Trim();
        returnRequest.ReceivedAtUtc = now;
        returnRequest.RestockedAtUtc = returnRequest.Items.All(item => !item.Restock || item.RestockApplied)
            ? now
            : null;
        returnRequest.ReviewedByCustomerId = actorId;
        returnRequest.UpdatedAtUtc = now;
        returnRequest.StatusHistory.Add(NewHistory(
            returnRequest.Id,
            "Inspected",
            returnRequest.InspectionNote,
            actorId,
            now));
        EnqueueStatus(returnRequest, returnRequest.Order!.OrderNumber);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return Map(returnRequest);
    }

    public async Task<ReturnRequestDto> RefundAsync(
        Guid requestId,
        Guid actorId,
        CancellationToken cancellationToken = default)
    {
        var returnRequest = await LoadRequests()
            .FirstOrDefaultAsync(item => item.Id == requestId, cancellationToken)
            ?? throw new KeyNotFoundException("Return request not found.");
        if (returnRequest.Status is not ("Inspected" or "RefundPending"))
        {
            throw new InvalidOperationException("A return must be inspected before its refund can be initiated.");
        }

        var payment = await dbContext.Payments
            .Include(current => current.Refunds)
            .FirstOrDefaultAsync(current => current.OrderId == returnRequest.OrderId, cancellationToken)
            ?? throw new InvalidOperationException("No payment is available for this order.");
        if (payment.Status is not ("Captured" or "PartiallyRefunded"))
        {
            throw new InvalidOperationException("Only captured payment amounts can be refunded.");
        }

        var amount = returnRequest.Items.Sum(item =>
        {
            var orderItem = item.OrderItem!;
            var promotionDiscount = orderItem.Quantity == 0
                ? 0
                : Math.Round(orderItem.PromotionDiscountAmount * item.Quantity / orderItem.Quantity, 2, MidpointRounding.AwayFromZero);
            var tax = orderItem.Quantity == 0
                ? 0
                : Math.Round(orderItem.TaxAmount * item.Quantity / orderItem.Quantity, 2, MidpointRounding.AwayFromZero);
            return orderItem.UnitPrice * item.Quantity - promotionDiscount + tax;
        });
        amount = Math.Round(amount, 2, MidpointRounding.AwayFromZero);
        if (amount <= 0)
        {
            throw new InvalidOperationException("The selected return has no refundable captured item amount.");
        }

        var existingRefund = payment.Refunds.FirstOrDefault(refund => refund.ReturnRequestId == returnRequest.Id);
        if (existingRefund is not null && existingRefund.Status != "Failed")
        {
            throw new InvalidOperationException($"A refund for this return already exists in {existingRefund.Status} status.");
        }

        if (returnRequest.Status != "RefundPending")
        {
            returnRequest.Status = "RefundPending";
            returnRequest.UpdatedAtUtc = DateTimeOffset.UtcNow;
            returnRequest.ReviewedByCustomerId = actorId;
            returnRequest.StatusHistory.Add(NewHistory(
                returnRequest.Id,
                "RefundPending",
                $"Refund requested for {payment.Currency} {amount:F2}.",
                actorId,
                returnRequest.UpdatedAtUtc));
            EnqueueStatus(returnRequest, returnRequest.Order!.OrderNumber);
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        RefundOutcome outcome;
        try
        {
            outcome = await paymentService.RefundAsync(
                payment.Id,
                amount,
                $"Return {returnRequest.Id:N}: {returnRequest.Reason}",
                actorId,
                cancellationToken,
                returnRequest.Id);
        }
        catch (PaymentProviderException exception)
        {
            if (!exception.OutcomeUnknown)
            {
                returnRequest.Status = "Inspected";
                returnRequest.UpdatedAtUtc = DateTimeOffset.UtcNow;
                returnRequest.StatusHistory.Add(NewHistory(
                    returnRequest.Id,
                    returnRequest.Status,
                    "Payment provider rejected the refund request; it may be retried.",
                    actorId,
                    returnRequest.UpdatedAtUtc));
                EnqueueStatus(returnRequest, returnRequest.Order!.OrderNumber);
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            throw;
        }

        var refundStatus = outcome.Payment.Refunds
            .FirstOrDefault(refund => refund.Reason == $"Return {returnRequest.Id:N}: {returnRequest.Reason}")
            ?.Status;
        returnRequest.Status = refundStatus == "Processed" ? "Refunded" : "RefundPending";
        returnRequest.RefundedAtUtc = refundStatus == "Processed" ? DateTimeOffset.UtcNow : null;
        returnRequest.UpdatedAtUtc = DateTimeOffset.UtcNow;
        returnRequest.ReviewedByCustomerId = actorId;
        returnRequest.StatusHistory.Add(NewHistory(
            returnRequest.Id,
            returnRequest.Status,
            refundStatus == "Processed"
                ? $"Refund completed for {payment.Currency} {amount:F2}."
                : $"Refund is {refundStatus ?? "pending"} for {payment.Currency} {amount:F2}.",
            actorId,
            returnRequest.UpdatedAtUtc));
        EnqueueStatus(returnRequest, returnRequest.Order!.OrderNumber);
        await dbContext.SaveChangesAsync(cancellationToken);
        return Map(returnRequest);
    }

    private IQueryable<ReturnRequest> LoadRequests() =>
        dbContext.ReturnRequests
            .Include(request => request.Order).ThenInclude(order => order!.StatusHistory)
            .Include(request => request.Items).ThenInclude(item => item.OrderItem)
            .Include(request => request.StatusHistory);

    private static ReturnStatusHistory NewHistory(
        Guid returnRequestId,
        string status,
        string description,
        Guid? actorId,
        DateTimeOffset occurredAtUtc) =>
        new()
        {
            Id = Guid.NewGuid(),
            ReturnRequestId = returnRequestId,
            Status = status,
            Description = description,
            ActorCustomerId = actorId,
            OccurredAtUtc = occurredAtUtc
        };

    private static bool IsValidEvidenceUrl(string? evidenceUrl) =>
        string.IsNullOrWhiteSpace(evidenceUrl) ||
        (Uri.TryCreate(evidenceUrl, UriKind.Absolute, out var uri) &&
         uri.Scheme == Uri.UriSchemeHttps);

    private void EnqueueStatus(ReturnRequest request, string orderNumber) =>
        NotificationOutbox.Enqueue(
            dbContext,
            "ReturnStatus",
            request.Order!.Email,
            new Dictionary<string, string>
            {
                ["orderNumber"] = orderNumber,
                ["returnStatus"] = request.Status
            });

    private static ReturnRequestDto Map(ReturnRequest request) =>
        Map(request, request.Order!);

    private static ReturnRequestDto Map(ReturnRequest request, Order order) =>
        new(
            request.Id,
            request.OrderId,
            order.OrderNumber,
            request.Status,
            request.Reason,
            request.EvidenceUrl,
            request.DecisionNote,
            request.InspectionNote,
            request.CreatedAtUtc,
            request.UpdatedAtUtc,
            request.ReceivedAtUtc,
            request.RestockedAtUtc,
            request.RefundedAtUtc,
            request.Items.Select(item => new ReturnItemDto(
                item.Id,
                item.OrderItemId,
                item.OrderItem?.ProductName ?? string.Empty,
                item.OrderItem?.VariantName,
                item.Quantity,
                item.InspectionCondition,
                item.Restock,
                item.RestockApplied)).ToList(),
            request.StatusHistory
                .OrderBy(history => history.OccurredAtUtc)
                .Select(history => new OrderStatusHistoryDto(
                    history.Id,
                    history.Status,
                    history.Description,
                    null,
                    history.OccurredAtUtc))
                .ToList());
}
