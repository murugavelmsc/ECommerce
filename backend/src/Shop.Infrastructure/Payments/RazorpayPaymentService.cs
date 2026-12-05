using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Shop.Application.Abstractions;
using Shop.Domain.Entities;
using Shop.Infrastructure.Notifications;
using Shop.Infrastructure.Persistence;

namespace Shop.Infrastructure.Payments;

public sealed class PaymentProviderException(string message, bool outcomeUnknown, Exception? innerException = null)
    : Exception(message, innerException)
{
    public bool OutcomeUnknown { get; } = outcomeUnknown;
}

public sealed class RazorpayPaymentService(
    CommerceDbContext dbContext,
    HttpClient httpClient,
    IConfiguration configuration,
    ILogger<RazorpayPaymentService> logger) : IPaymentService
{
    private const string ProviderName = "Razorpay";
    private readonly HttpClient _httpClient = httpClient;

    public async Task<PaymentDto> InitiateAsync(
        Guid orderId,
        Guid customerId,
        CancellationToken cancellationToken = default)
    {
        var order = await dbContext.Orders.AsNoTracking()
            .FirstOrDefaultAsync(current => current.Id == orderId && current.CustomerId == customerId, cancellationToken)
            ?? throw new KeyNotFoundException("Order not found.");
        if (!string.Equals(order.PaymentProvider, ProviderName, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(order.PaymentMethod, "CashOnDelivery", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("This order does not require a Razorpay payment.");
        }

        if (order.Status is not ("PendingPayment" or "PaymentFailed"))
        {
            throw new InvalidOperationException("Payment can only be initiated for an order awaiting payment.");
        }

        var reservationStatuses = await dbContext.StockReservations.AsNoTracking()
            .Where(reservation => reservation.OrderId == orderId)
            .Select(reservation => reservation.Status)
            .ToListAsync(cancellationToken);
        if (reservationStatuses.Any(status => status is "Expired" or "Released"))
        {
            throw new InvalidOperationException(
                "This order's inventory reservation has expired. Place a new order before attempting payment.");
        }

        var existing = await dbContext.Payments
            .Include(payment => payment.Transactions)
            .Include(payment => payment.Refunds)
            .Where(payment => payment.OrderId == orderId)
            .OrderByDescending(payment => payment.CreatedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);
        if (existing is not null)
        {
            if (existing.Status == "Captured")
            {
                return Map(existing);
            }
            if (existing.Status is "Authorized" or "Disputed" or "PartiallyRefunded" or "Refunded")
            {
                throw new InvalidOperationException(
                    $"A payment attempt in {existing.Status} status cannot be restarted.");
            }

            if (existing.Status == "Created" && !string.IsNullOrWhiteSpace(existing.CheckoutUrl))
            {
                return Map(existing);
            }

            if (existing.Status is "Initiating" or "InitiationUnknown" or "NeedsReview")
            {
                throw new PaymentProviderException(
                    "The previous payment attempt needs reconciliation before another attempt can be created.",
                    outcomeUnknown: true);
            }
        }

        EnsureProviderConfiguration(webhookRequired: false);
        var now = DateTimeOffset.UtcNow;
        var payment = existing ?? new Payment
        {
            Id = Guid.NewGuid(),
            OrderId = order.Id,
            Provider = ProviderName,
            CreatedAtUtc = now
        };
        payment.Status = "Initiating";
        payment.Amount = order.TotalAmount;
        payment.Currency = order.Currency;
        payment.ProviderReference = Guid.NewGuid().ToString("N");
        payment.ProviderPaymentLinkId = null;
        payment.ProviderPaymentId = null;
        payment.CheckoutUrl = null;
        payment.FailureCode = null;
        payment.FailureDescription = null;
        payment.CapturedAtUtc = null;
        payment.RefundedAmount = 0;
        payment.UpdatedAtUtc = now;
        payment.Transactions.Add(CreateTransaction(payment, "Initiation", "Initiating", null, payment.Amount, payment.Currency, "Payment link request started."));
        if (existing is null)
        {
            dbContext.Payments.Add(payment);
        }
        await dbContext.SaveChangesAsync(cancellationToken);

        try
        {
            var callbackBaseUrl = configuration["Frontend:BaseUrl"];
            if (!Uri.TryCreate(callbackBaseUrl, UriKind.Absolute, out var frontendUri) ||
                frontendUri.Scheme != Uri.UriSchemeHttps)
            {
                throw new InvalidOperationException("A valid HTTPS Frontend:BaseUrl is required for Razorpay checkout callbacks.");
            }

            var callbackUrl = new Uri(frontendUri, "/?payment=razorpay").ToString();
            var response = await _httpClient.PostAsJsonAsync(
                "payment_links",
                new
                {
                    amount = ToMinorUnits(order.TotalAmount),
                    currency = order.Currency,
                    accept_partial = false,
                    reference_id = payment.ProviderReference,
                    description = $"Order {order.OrderNumber}",
                    customer = new
                    {
                        name = order.ShippingRecipientName ?? order.Email,
                        email = order.Email,
                        contact = order.ShippingPhone
                    },
                    notify = new { sms = false, email = false },
                    reminder_enable = false,
                    callback_url = callbackUrl,
                    callback_method = "get"
                },
                cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var definitiveFailure = (int)response.StatusCode is >= 400 and < 500;
                payment.Status = definitiveFailure ? "InitiationFailed" : "InitiationUnknown";
                payment.FailureCode = $"HTTP_{(int)response.StatusCode}";
                payment.FailureDescription = "Razorpay did not confirm payment link creation.";
                payment.UpdatedAtUtc = DateTimeOffset.UtcNow;
                payment.Transactions.Add(CreateTransaction(
                    payment,
                    "Initiation",
                    payment.Status,
                    null,
                    payment.Amount,
                    payment.Currency,
                    payment.FailureDescription,
                    payment.FailureCode));
                await dbContext.SaveChangesAsync(cancellationToken);
                throw new PaymentProviderException(
                    definitiveFailure
                        ? "Razorpay could not create a payment session. You can try again."
                        : "Razorpay payment-session creation could not be confirmed. The attempt is held for reconciliation.",
                    outcomeUnknown: !definitiveFailure);
            }

            using var document = await JsonDocument.ParseAsync(
                await response.Content.ReadAsStreamAsync(cancellationToken),
                cancellationToken: cancellationToken);
            var root = document.RootElement;
            var providerLinkId = GetString(root, "id");
            var checkoutUrl = GetString(root, "short_url");
            if (string.IsNullOrWhiteSpace(providerLinkId) || string.IsNullOrWhiteSpace(checkoutUrl))
            {
                payment.Status = "InitiationUnknown";
                payment.FailureDescription = "Razorpay response did not contain a usable payment session.";
                payment.UpdatedAtUtc = DateTimeOffset.UtcNow;
                payment.Transactions.Add(CreateTransaction(
                    payment,
                    "Initiation",
                    payment.Status,
                    null,
                    payment.Amount,
                    payment.Currency,
                    payment.FailureDescription));
                await dbContext.SaveChangesAsync(cancellationToken);
                throw new PaymentProviderException(payment.FailureDescription, outcomeUnknown: true);
            }

            payment.ProviderPaymentLinkId = providerLinkId;
            payment.CheckoutUrl = checkoutUrl;
            payment.Status = "Created";
            payment.UpdatedAtUtc = DateTimeOffset.UtcNow;
            payment.Transactions.Add(CreateTransaction(
                payment,
                "Initiation",
                payment.Status,
                providerLinkId,
                payment.Amount,
                payment.Currency,
                "Razorpay hosted payment session created."));
            await dbContext.SaveChangesAsync(cancellationToken);
            return Map(payment);
        }
        catch (PaymentProviderException)
        {
            throw;
        }
        catch (HttpRequestException exception)
        {
            logger.LogWarning(exception, "Razorpay payment-link request failed for payment {PaymentId}.", payment.Id);
            payment.Status = "InitiationUnknown";
            payment.FailureDescription = "Razorpay payment-session creation could not be confirmed.";
            payment.UpdatedAtUtc = DateTimeOffset.UtcNow;
            payment.Transactions.Add(CreateTransaction(
                payment,
                "Initiation",
                payment.Status,
                null,
                payment.Amount,
                payment.Currency,
                payment.FailureDescription));
            await dbContext.SaveChangesAsync(cancellationToken);
            throw new PaymentProviderException(payment.FailureDescription, outcomeUnknown: true, exception);
        }
    }

    public async Task<PaymentDto?> GetAsync(
        Guid paymentId,
        Guid? customerId,
        CancellationToken cancellationToken = default)
    {
        var query = dbContext.Payments.AsNoTracking()
            .Include(payment => payment.Transactions)
            .Include(payment => payment.Refunds)
            .Where(payment => payment.Id == paymentId);
        if (customerId.HasValue)
        {
            query = query.Where(payment => payment.Order != null && payment.Order.CustomerId == customerId.Value);
        }

        var payment = await query.FirstOrDefaultAsync(cancellationToken);
        return payment is null ? null : Map(payment);
    }

    public async Task<PaymentDto> ConfirmCallbackAsync(
        string paymentLinkId,
        string referenceId,
        string paymentLinkStatus,
        string providerPaymentId,
        string signature,
        CancellationToken cancellationToken = default)
    {
        EnsureProviderConfiguration(webhookRequired: false);
        var keySecret = configuration["Payments:Razorpay:KeySecret"]!;
        var callbackMessage = $"{paymentLinkId}|{referenceId}|{paymentLinkStatus}|{providerPaymentId}";
        if (!VerifyHmac(keySecret, callbackMessage, signature))
        {
            throw new UnauthorizedAccessException("Razorpay callback signature is invalid.");
        }

        var payment = await dbContext.Payments
            .Include(current => current.Order).ThenInclude(order => order!.StatusHistory)
            .Include(current => current.Transactions)
            .Include(current => current.Refunds)
            .FirstOrDefaultAsync(
                current => current.Provider == ProviderName &&
                           current.ProviderPaymentLinkId == paymentLinkId &&
                           current.ProviderReference == referenceId,
                cancellationToken)
            ?? throw new KeyNotFoundException("Payment attempt was not found.");

        var normalizedStatus = paymentLinkStatus.Trim().ToLowerInvariant();
        if (normalizedStatus == "paid")
        {
            await MarkCapturedAsync(payment, providerPaymentId, "Hosted checkout callback verified.", cancellationToken);
        }
        else if (normalizedStatus is "cancelled" or "expired")
        {
            await MarkFailedAsync(payment, "Cancelled", "PAYMENT_LINK_" + normalizedStatus.ToUpperInvariant(), "Customer cancelled or payment link expired.", cancellationToken);
        }
        else
        {
            throw new InvalidOperationException("Razorpay callback returned an unsupported payment-link status.");
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        return Map(payment);
    }

    public async Task<PaymentWebhookResult> ProcessWebhookAsync(
        string provider,
        string eventId,
        string signature,
        string payload,
        CancellationToken cancellationToken = default)
    {
        if (!string.Equals(provider, ProviderName, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("The payment provider is not supported.");
        }

        EnsureProviderConfiguration(webhookRequired: true);
        if (string.IsNullOrWhiteSpace(eventId) || eventId.Length > 120)
        {
            throw new InvalidOperationException("Razorpay event id is required.");
        }

        if (!VerifyHmac(configuration["Payments:Razorpay:WebhookSecret"]!, payload, signature))
        {
            throw new UnauthorizedAccessException("Razorpay webhook signature is invalid.");
        }

        using var document = JsonDocument.Parse(payload);
        var root = document.RootElement;
        var eventType = GetString(root, "event") ?? throw new InvalidOperationException("Razorpay event type is missing.");
        var paymentEntity = GetEntity(root, "payment");
        var paymentLinkEntity = GetEntity(root, "payment_link");
        var providerPaymentId = paymentEntity.HasValue ? GetString(paymentEntity.Value, "id") : null;
        var providerLinkId = paymentLinkEntity.HasValue ? GetString(paymentLinkEntity.Value, "id") : null;
        var providerReference = paymentLinkEntity.HasValue
            ? GetString(paymentLinkEntity.Value, "reference_id")
            : paymentEntity.HasValue && paymentEntity.Value.TryGetProperty("notes", out var notes)
                ? GetString(notes, "payment_reference")
                : null;

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var existingEvent = await dbContext.PaymentWebhookEvents.FirstOrDefaultAsync(
            current => current.Provider == ProviderName && current.ProviderEventId == eventId,
            cancellationToken);
        if (existingEvent is not null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return new PaymentWebhookResult(Duplicate: true, Processed: existingEvent.ProcessedAtUtc.HasValue);
        }

        var webhookEvent = new PaymentWebhookEvent
        {
            Id = Guid.NewGuid(),
            Provider = ProviderName,
            ProviderEventId = eventId,
            EventType = eventType,
            ProviderPaymentId = providerPaymentId,
            SignatureVerified = true,
            ReceivedAtUtc = DateTimeOffset.UtcNow
        };
        dbContext.PaymentWebhookEvents.Add(webhookEvent);

        var payment = await FindPaymentForWebhookAsync(
            providerLinkId,
            providerReference,
            providerPaymentId,
            cancellationToken);
        if (payment is null)
        {
            webhookEvent.ProcessingError = "No matching local payment attempt was found.";
            webhookEvent.ProcessedAtUtc = DateTimeOffset.UtcNow;
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return new PaymentWebhookResult(Duplicate: false, Processed: false);
        }

        switch (eventType)
        {
            case "payment.captured":
            case "payment_link.paid":
                if (string.IsNullOrWhiteSpace(providerPaymentId))
                {
                    webhookEvent.ProcessingError = "Provider payment id was missing from the success event.";
                    break;
                }

                var paidAmount = eventType == "payment.captured" && paymentEntity.HasValue
                    ? GetDecimal(paymentEntity.Value, "amount")
                    : paymentLinkEntity.HasValue
                        ? GetDecimal(paymentLinkEntity.Value, "amount_paid")
                        : null;
                var paidCurrency = paymentEntity.HasValue
                    ? GetString(paymentEntity.Value, "currency")
                    : paymentLinkEntity.HasValue
                        ? GetString(paymentLinkEntity.Value, "currency")
                        : null;
                if (paidAmount != ToMinorUnits(payment.Amount) ||
                    !string.Equals(paidCurrency, payment.Currency, StringComparison.OrdinalIgnoreCase))
                {
                    payment.Status = "NeedsReview";
                    payment.FailureDescription =
                        "Razorpay success webhook amount or currency did not match the local payment attempt.";
                    payment.UpdatedAtUtc = DateTimeOffset.UtcNow;
                    webhookEvent.ProcessingError = payment.FailureDescription;
                    break;
                }

                await MarkCapturedAsync(payment, providerPaymentId, $"Verified webhook: {eventType}.", cancellationToken);
                break;

            case "payment.authorized":
                payment.Status = "Authorized";
                payment.ProviderPaymentId = providerPaymentId;
                payment.UpdatedAtUtc = DateTimeOffset.UtcNow;
                payment.Transactions.Add(CreateTransaction(
                    payment, "Authorization", "Authorized", providerPaymentId, payment.Amount, payment.Currency, "Payment authorized by Razorpay."));
                break;

            case "payment.failed":
                var errorCode = paymentEntity.HasValue && paymentEntity.Value.TryGetProperty("error_code", out var errorCodeElement)
                    ? errorCodeElement.GetString()
                    : null;
                var errorDescription = paymentEntity.HasValue && paymentEntity.Value.TryGetProperty("error_description", out var errorDescriptionElement)
                    ? errorDescriptionElement.GetString()
                    : null;
                await MarkFailedAsync(payment, "Failed", errorCode, errorDescription ?? "Razorpay reported payment failure.", cancellationToken);
                break;

            case "payment_link.cancelled":
                await MarkFailedAsync(payment, "Cancelled", "PAYMENT_LINK_CANCELLED", "Razorpay payment link was cancelled.", cancellationToken);
                break;

            case "refund.processed":
            case "refund.failed":
                await ApplyRefundWebhookAsync(root, payment, eventType, cancellationToken);
                break;

            case "payment.dispute.created":
                payment.Status = "Disputed";
                payment.UpdatedAtUtc = DateTimeOffset.UtcNow;
                payment.Transactions.Add(CreateTransaction(
                    payment, "Dispute", "Disputed", providerPaymentId, payment.Amount, payment.Currency, "Razorpay reported a payment dispute."));
                AppendOrderHistory(payment.Order!, "PaymentDisputed", "Razorpay reported a payment dispute.");
                break;

            default:
                webhookEvent.ProcessingError = $"Unsupported event type: {eventType}.";
                break;
        }

        webhookEvent.ProcessedAtUtc = DateTimeOffset.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new PaymentWebhookResult(Duplicate: false, Processed: webhookEvent.ProcessingError is null);
    }

    public async Task<RefundOutcome> RefundAsync(
        Guid paymentId,
        decimal amount,
        string reason,
        Guid? requestedByCustomerId,
        CancellationToken cancellationToken = default,
        Guid? returnRequestId = null)
    {
        if (amount <= 0 || decimal.Round(amount, 2) != amount ||
            string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 500)
        {
            throw new InvalidOperationException("Refund amount must be positive with at most two decimals and a reason up to 500 characters.");
        }

        EnsureProviderConfiguration(webhookRequired: false);
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.Serializable,
            cancellationToken);
        var payment = await dbContext.Payments
            .Include(current => current.Order).ThenInclude(order => order!.StatusHistory)
            .Include(current => current.Transactions)
            .Include(current => current.Refunds)
            .FirstOrDefaultAsync(current => current.Id == paymentId, cancellationToken)
            ?? throw new KeyNotFoundException("Payment not found.");
        if (payment.Status is not ("Captured" or "PartiallyRefunded" or "Disputed") ||
            string.IsNullOrWhiteSpace(payment.ProviderPaymentId))
        {
            throw new InvalidOperationException("Only captured payments with a provider payment reference can be refunded.");
        }

        var reservedRefunds = payment.Refunds
            .Where(refund => refund.Status is "Initiating" or "Pending" or "Processing" or "NeedsReview" or "Processed")
            .Sum(refund => refund.Amount);
        if (amount > payment.Amount - reservedRefunds)
        {
            throw new InvalidOperationException("Refund amount exceeds the remaining captured amount.");
        }

        var now = DateTimeOffset.UtcNow;
        var refund = returnRequestId.HasValue
            ? payment.Refunds.FirstOrDefault(current => current.ReturnRequestId == returnRequestId.Value)
            : null;
        if (refund is not null && refund.Status != "Failed")
        {
            throw new InvalidOperationException(
                $"A refund request for this return already exists in {refund.Status} status.");
        }

        if (refund is null)
        {
            refund = new PaymentRefund
            {
                Id = Guid.NewGuid(),
                PaymentId = payment.Id,
                Amount = amount,
                Currency = payment.Currency,
                Status = "Initiating",
                Reason = reason.Trim(),
                RequestedByCustomerId = requestedByCustomerId,
                ReturnRequestId = returnRequestId,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };
            payment.Refunds.Add(refund);
        }
        else
        {
            refund.Amount = amount;
            refund.Currency = payment.Currency;
            refund.Status = "Initiating";
            refund.Reason = reason.Trim();
            refund.RequestedByCustomerId = requestedByCustomerId;
            refund.ProviderRefundId = null;
            refund.UpdatedAtUtc = now;
        }
        payment.Transactions.Add(CreateTransaction(
            payment, "Refund", "Initiating", null, amount, payment.Currency, refund.Reason));
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        try
        {
            using var response = await _httpClient.PostAsJsonAsync(
                $"payments/{Uri.EscapeDataString(payment.ProviderPaymentId)}/refund",
                new
                {
                    amount = ToMinorUnits(amount),
                    notes = new { reason = refund.Reason, refund_reference = refund.Id.ToString("N") }
                },
                cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                var definitiveFailure = (int)response.StatusCode is >= 400 and < 500;
                refund.Status = definitiveFailure ? "Failed" : "NeedsReview";
                refund.UpdatedAtUtc = DateTimeOffset.UtcNow;
                payment.Transactions.Add(CreateTransaction(
                    payment,
                    "Refund",
                    refund.Status,
                    null,
                    amount,
                    payment.Currency,
                    "Razorpay did not confirm refund creation.",
                    $"HTTP_{(int)response.StatusCode}"));
                await dbContext.SaveChangesAsync(cancellationToken);
                throw new PaymentProviderException(
                    definitiveFailure
                        ? "Razorpay rejected the refund."
                        : "Razorpay refund outcome is uncertain and requires reconciliation.",
                    outcomeUnknown: !definitiveFailure);
            }

            using var responseDocument = await JsonDocument.ParseAsync(
                await response.Content.ReadAsStreamAsync(cancellationToken),
                cancellationToken: cancellationToken);
            var refundRoot = responseDocument.RootElement;
            refund.ProviderRefundId = GetString(refundRoot, "id");
            refund.Status = NormalizeRefundStatus(GetString(refundRoot, "status"));
            refund.UpdatedAtUtc = DateTimeOffset.UtcNow;
            if (refund.Status == "Processed")
            {
                payment.RefundedAmount += amount;
                payment.Status = payment.RefundedAmount == payment.Amount ? "Refunded" : "PartiallyRefunded";
                payment.UpdatedAtUtc = DateTimeOffset.UtcNow;
                payment.Transactions.Add(CreateTransaction(
                    payment, "Refund", "Processed", refund.ProviderRefundId, amount, payment.Currency, refund.Reason));
                UpdateOrderRefundStatus(payment.Order!, payment);
                EnqueueRefundNotification(dbContext, payment, refund.Status);
            }

            await dbContext.SaveChangesAsync(cancellationToken);
            return new RefundOutcome(Map(payment), RequiresReview: refund.Status is "NeedsReview" or "Pending");
        }
        catch (PaymentProviderException)
        {
            throw;
        }
        catch (HttpRequestException exception)
        {
            logger.LogWarning(exception, "Razorpay refund request failed for payment {PaymentId}.", payment.Id);
            refund.Status = "NeedsReview";
            refund.UpdatedAtUtc = DateTimeOffset.UtcNow;
            payment.Transactions.Add(CreateTransaction(
                payment,
                "Refund",
                "NeedsReview",
                null,
                amount,
                payment.Currency,
                "Razorpay refund outcome could not be confirmed."));
            await dbContext.SaveChangesAsync(cancellationToken);
            throw new PaymentProviderException(
                "Razorpay refund outcome could not be confirmed and requires reconciliation.",
                outcomeUnknown: true,
                exception);
        }
    }

    public async Task<IReadOnlyList<PaymentDto>> GetRecentPaymentsAsync(CancellationToken cancellationToken = default)
    {
        var payments = await dbContext.Payments.AsNoTracking()
            .Include(payment => payment.Transactions)
            .Include(payment => payment.Refunds)
            .OrderByDescending(payment => payment.CreatedAtUtc)
            .Take(100)
            .ToListAsync(cancellationToken);
        return payments.Select(Map).ToList();
    }

    public async Task<PaymentReconciliationDto> ReconcileAsync(CancellationToken cancellationToken = default)
    {
        EnsureProviderConfiguration(webhookRequired: false);
        var run = new PaymentReconciliationRun
        {
            Id = Guid.NewGuid(),
            Provider = ProviderName,
            Status = "Running",
            StartedAtUtc = DateTimeOffset.UtcNow
        };
        dbContext.PaymentReconciliationRuns.Add(run);
        await dbContext.SaveChangesAsync(cancellationToken);

        try
        {
            var payments = await dbContext.Payments
                .Include(payment => payment.Order).ThenInclude(order => order!.StatusHistory)
                .Include(payment => payment.Transactions)
                .Include(payment => payment.Refunds)
                .Where(payment => payment.Provider == ProviderName &&
                                  (payment.Status == "Created" ||
                                   payment.Status == "Authorized" ||
                                   payment.Status == "InitiationUnknown" ||
                                   payment.Status == "NeedsReview") &&
                                  (payment.ProviderPaymentLinkId != null ||
                                   payment.Status == "InitiationUnknown" ||
                                   payment.Status == "NeedsReview"))
                .OrderBy(payment => payment.UpdatedAtUtc)
                .Take(50)
                .ToListAsync(cancellationToken);

            foreach (var payment in payments)
            {
                run.PaymentsChecked++;
                try
                {
                    if (string.IsNullOrWhiteSpace(payment.ProviderPaymentLinkId) &&
                        !await TryRecoverPaymentLinkAsync(payment, cancellationToken))
                    {
                        run.MismatchesFound++;
                        continue;
                    }

                    using var response = await _httpClient.GetAsync(
                        $"payment_links/{Uri.EscapeDataString(payment.ProviderPaymentLinkId!)}",
                        cancellationToken);
                    if (!response.IsSuccessStatusCode)
                    {
                        run.MismatchesFound++;
                        continue;
                    }

                    using var document = await JsonDocument.ParseAsync(
                        await response.Content.ReadAsStreamAsync(cancellationToken),
                        cancellationToken: cancellationToken);
                    var root = document.RootElement;
                    var providerAmount = GetDecimal(root, "amount");
                    var providerCurrency = GetString(root, "currency");
                    var status = GetString(root, "status");
                    if (providerAmount != ToMinorUnits(payment.Amount) ||
                        !string.Equals(providerCurrency, payment.Currency, StringComparison.OrdinalIgnoreCase))
                    {
                        payment.Status = "NeedsReview";
                        payment.FailureDescription = "Provider amount or currency does not match the order.";
                        payment.UpdatedAtUtc = DateTimeOffset.UtcNow;
                        run.MismatchesFound++;
                        run.PaymentsUpdated++;
                        continue;
                    }

                    if (string.Equals(status, "paid", StringComparison.OrdinalIgnoreCase) &&
                        string.IsNullOrWhiteSpace(payment.ProviderPaymentId))
                    {
                        payment.Status = "NeedsReview";
                        payment.FailureDescription = "Provider reports paid, but a payment id is missing. Await a verified webhook.";
                        payment.UpdatedAtUtc = DateTimeOffset.UtcNow;
                        run.MismatchesFound++;
                        run.PaymentsUpdated++;
                    }
                    else if (string.Equals(status, "paid", StringComparison.OrdinalIgnoreCase) &&
                             payment.Status != "Captured")
                    {
                        await MarkCapturedAsync(
                            payment,
                            payment.ProviderPaymentId!,
                            "Payment confirmed during reconciliation.",
                            cancellationToken);
                        run.PaymentsUpdated++;
                    }
                    else if (status is "cancelled" or "expired" &&
                             payment.Status is "Created" or "InitiationUnknown")
                    {
                        await MarkFailedAsync(
                            payment,
                            "Cancelled",
                            "PAYMENT_LINK_EXPIRED",
                            "Payment link expired or was cancelled during reconciliation.",
                            cancellationToken);
                        run.PaymentsUpdated++;
                    }
                    else if (status is "created" or "issued" &&
                             payment.Status == "InitiationUnknown")
                    {
                        payment.Status = "Created";
                        payment.FailureCode = null;
                        payment.FailureDescription = null;
                        payment.UpdatedAtUtc = DateTimeOffset.UtcNow;
                        payment.Transactions.Add(CreateTransaction(
                            payment,
                            "Initiation",
                            "Created",
                            payment.ProviderPaymentLinkId,
                            payment.Amount,
                            payment.Currency,
                            "Payment link recovered during reconciliation."));
                        run.PaymentsUpdated++;
                    }
                }
                catch (HttpRequestException exception)
                {
                    logger.LogWarning(exception, "Razorpay reconciliation failed for payment {PaymentId}.", payment.Id);
                    run.MismatchesFound++;
                }
            }

            run.Status = run.MismatchesFound > 0 ? "CompletedWithMismatches" : "Completed";
            run.Summary = $"Checked {run.PaymentsChecked}; updated {run.PaymentsUpdated}; mismatches {run.MismatchesFound}.";
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Razorpay payment reconciliation run {RunId} failed.", run.Id);
            run.Status = "Failed";
            run.Summary = "Reconciliation failed. Review service logs for the run identifier.";
        }

        run.CompletedAtUtc = DateTimeOffset.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);
        return new PaymentReconciliationDto(
            run.Id,
            run.Status,
            run.PaymentsChecked,
            run.PaymentsUpdated,
            run.MismatchesFound,
            run.Summary,
            run.StartedAtUtc,
            run.CompletedAtUtc);
    }

    private async Task<bool> TryRecoverPaymentLinkAsync(
        Payment payment,
        CancellationToken cancellationToken)
    {
        using var response = await _httpClient.GetAsync(
            $"payment_links?reference_id={Uri.EscapeDataString(payment.ProviderReference)}",
            cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            payment.FailureDescription =
                "Razorpay could not reconcile the uncertain payment-link request by its provider reference.";
            payment.UpdatedAtUtc = DateTimeOffset.UtcNow;
            return false;
        }

        using var document = await JsonDocument.ParseAsync(
            await response.Content.ReadAsStreamAsync(cancellationToken),
            cancellationToken: cancellationToken);
        var root = document.RootElement;
        if (!root.TryGetProperty("payment_links", out var links) ||
            links.ValueKind != JsonValueKind.Array ||
            links.GetArrayLength() != 1)
        {
            payment.FailureDescription =
                "Payment-link creation outcome could not be uniquely reconciled by its provider reference.";
            payment.UpdatedAtUtc = DateTimeOffset.UtcNow;
            return false;
        }

        var link = links[0];
        var linkId = GetString(link, "id");
        var reference = GetString(link, "reference_id");
        var checkoutUrl = GetString(link, "short_url");
        if (!string.Equals(reference, payment.ProviderReference, StringComparison.Ordinal) ||
            string.IsNullOrWhiteSpace(linkId) ||
            string.IsNullOrWhiteSpace(checkoutUrl) ||
            GetDecimal(link, "amount") != ToMinorUnits(payment.Amount) ||
            !string.Equals(GetString(link, "currency"), payment.Currency, StringComparison.OrdinalIgnoreCase))
        {
            payment.Status = "NeedsReview";
            payment.FailureDescription =
                "Recovered Razorpay payment link does not match the order reference, amount, or currency.";
            payment.UpdatedAtUtc = DateTimeOffset.UtcNow;
            return false;
        }

        payment.ProviderPaymentLinkId = linkId;
        payment.CheckoutUrl = checkoutUrl;
        payment.UpdatedAtUtc = DateTimeOffset.UtcNow;
        return true;
    }

    private async Task<Payment?> FindPaymentForWebhookAsync(
        string? providerLinkId,
        string? providerReference,
        string? providerPaymentId,
        CancellationToken cancellationToken)
    {
        var query = dbContext.Payments
            .Include(payment => payment.Order).ThenInclude(order => order!.StatusHistory)
            .Include(payment => payment.Transactions)
            .Include(payment => payment.Refunds)
            .Where(payment => payment.Provider == ProviderName);
        if (!string.IsNullOrWhiteSpace(providerLinkId))
        {
            var byLink = await query.FirstOrDefaultAsync(
                payment => payment.ProviderPaymentLinkId == providerLinkId,
                cancellationToken);
            if (byLink is not null) return byLink;
        }

        if (!string.IsNullOrWhiteSpace(providerReference))
        {
            var byReference = await query.FirstOrDefaultAsync(
                payment => payment.ProviderReference == providerReference,
                cancellationToken);
            if (byReference is not null) return byReference;
        }

        return string.IsNullOrWhiteSpace(providerPaymentId)
            ? null
            : await query.FirstOrDefaultAsync(
                payment => payment.ProviderPaymentId == providerPaymentId,
                cancellationToken);
    }

    private async Task ApplyRefundWebhookAsync(
        JsonElement root,
        Payment payment,
        string eventType,
        CancellationToken cancellationToken)
    {
        if (!root.TryGetProperty("payload", out var payload) ||
            !payload.TryGetProperty("refund", out var refundPayload) ||
            !refundPayload.TryGetProperty("entity", out var refundEntity))
        {
            return;
        }

        var providerRefundId = GetString(refundEntity, "id");
        var refund = payment.Refunds.FirstOrDefault(current =>
            current.ProviderRefundId == providerRefundId ||
            current.ProviderRefundId == null &&
            refundEntity.TryGetProperty("notes", out var notes) &&
            GetString(notes, "refund_reference") == current.Id.ToString("N"));
        if (refund is null)
        {
            return;
        }

        refund.ProviderRefundId ??= providerRefundId;
        refund.UpdatedAtUtc = DateTimeOffset.UtcNow;
        if (eventType == "refund.processed" && refund.Status != "Processed")
        {
            refund.Status = "Processed";
            payment.RefundedAmount += refund.Amount;
            payment.Status = payment.RefundedAmount == payment.Amount ? "Refunded" : "PartiallyRefunded";
            payment.UpdatedAtUtc = DateTimeOffset.UtcNow;
            payment.Transactions.Add(CreateTransaction(
                payment, "Refund", "Processed", providerRefundId, refund.Amount, refund.Currency, refund.Reason));
            UpdateOrderRefundStatus(payment.Order!, payment);
            EnqueueRefundNotification(dbContext, payment, refund.Status);
        }
        else if (eventType == "refund.failed" && refund.Status != "Failed")
        {
            refund.Status = "Failed";
            payment.Transactions.Add(CreateTransaction(
                payment, "Refund", "Failed", providerRefundId, refund.Amount, refund.Currency, refund.Reason));
            EnqueueRefundNotification(dbContext, payment, refund.Status);
        }

        if (refund.ReturnRequestId.HasValue)
        {
            var returnRequest = await dbContext.ReturnRequests
                .Include(current => current.StatusHistory)
                .FirstOrDefaultAsync(current => current.Id == refund.ReturnRequestId.Value, cancellationToken);
            if (returnRequest is not null &&
                (refund.Status == "Processed" && returnRequest.Status != "Refunded" ||
                 refund.Status == "Failed" && returnRequest.Status == "RefundPending"))
            {
                returnRequest.Status = refund.Status == "Processed" ? "Refunded" : "Inspected";
                returnRequest.RefundedAtUtc = refund.Status == "Processed" ? DateTimeOffset.UtcNow : null;
                returnRequest.UpdatedAtUtc = DateTimeOffset.UtcNow;
                returnRequest.StatusHistory.Add(new ReturnStatusHistory
                {
                    Id = Guid.NewGuid(),
                    ReturnRequestId = returnRequest.Id,
                    Status = returnRequest.Status,
                    Description = refund.Status == "Processed"
                        ? "Payment provider confirmed the return refund."
                        : "Payment provider rejected the return refund; it may be retried.",
                    OccurredAtUtc = returnRequest.UpdatedAtUtc
                });
            }
        }
    }

    private async Task MarkCapturedAsync(
        Payment payment,
        string providerPaymentId,
        string description,
        CancellationToken cancellationToken)
    {
        if (payment.ProviderPaymentId == providerPaymentId &&
            payment.Status is "Captured" or "PartiallyRefunded" or "Refunded" or "Disputed")
        {
            return;
        }
        if (payment.Status is "PartiallyRefunded" or "Refunded" or "Disputed")
        {
            payment.Status = "NeedsReview";
            payment.FailureDescription = "A conflicting capture event was received after a refund or dispute.";
            payment.UpdatedAtUtc = DateTimeOffset.UtcNow;
            return;
        }

        payment.Status = "Captured";
        payment.ProviderPaymentId = providerPaymentId;
        payment.CapturedAtUtc ??= DateTimeOffset.UtcNow;
        payment.UpdatedAtUtc = DateTimeOffset.UtcNow;
        payment.FailureCode = null;
        payment.FailureDescription = null;
        payment.Transactions.Add(CreateTransaction(
            payment, "Capture", "Captured", providerPaymentId, payment.Amount, payment.Currency, description));

        var order = payment.Order ?? await dbContext.Orders
            .Include(current => current.StatusHistory)
            .FirstAsync(current => current.Id == payment.OrderId, cancellationToken);
        var reservations = await dbContext.StockReservations
            .Where(reservation => reservation.OrderId == payment.OrderId)
            .ToListAsync(cancellationToken);
        if (reservations.Any(reservation => reservation.Status is "Expired" or "Released"))
        {
            AppendOrderHistory(
                order,
                "PaymentCapturedAfterReservationExpired",
                "Payment was captured after inventory was released; manual review and refund are required.");
            EnqueuePaymentNotification(dbContext, order, "NeedsReview");
            return;
        }

        foreach (var reservation in reservations.Where(reservation => reservation.Status == "Reserved"))
        {
            reservation.Status = "Committed";
            reservation.UpdatedAtUtc = DateTimeOffset.UtcNow;
        }

        if (order.Status is "PendingPayment" or "PaymentFailed")
        {
            order.Status = "Paid";
            AppendOrderHistory(order, "Paid", "Razorpay payment captured.");
        }
        else if (order.Status == "Cancelled")
        {
            AppendOrderHistory(
                order,
                "PaymentCapturedAfterCancellation",
                "Razorpay captured payment for a cancelled order; review and refund are required.");
        }

        EnqueuePaymentNotification(dbContext, order, payment.Status);
    }

    private async Task MarkFailedAsync(
        Payment payment,
        string status,
        string? failureCode,
        string? failureDescription,
        CancellationToken cancellationToken)
    {
        if (payment.Status == status)
        {
            return;
        }

        payment.Status = status;
        payment.FailureCode = Truncate(failureCode, 100);
        payment.FailureDescription = Truncate(failureDescription, 500);
        payment.UpdatedAtUtc = DateTimeOffset.UtcNow;
        payment.Transactions.Add(CreateTransaction(
            payment, "Payment", status, payment.ProviderPaymentId, 0, payment.Currency, failureDescription, failureCode));
        var order = payment.Order ?? await dbContext.Orders
            .Include(current => current.StatusHistory)
            .FirstAsync(current => current.Id == payment.OrderId, cancellationToken);
        if (order.Status == "PendingPayment")
        {
            order.Status = "PaymentFailed";
            AppendOrderHistory(order, "PaymentFailed", failureDescription ?? "Payment was not completed.");
        }
        EnqueuePaymentNotification(dbContext, order, payment.Status);
    }

    private static void EnqueuePaymentNotification(
        CommerceDbContext context,
        Order order,
        string status) =>
        NotificationOutbox.Enqueue(
            context,
            "PaymentStatus",
            order.Email,
            new Dictionary<string, string>
            {
                ["orderNumber"] = order.OrderNumber,
                ["paymentStatus"] = status
            });

    private static void EnqueueRefundNotification(
        CommerceDbContext context,
        Payment payment,
        string status) =>
        NotificationOutbox.Enqueue(
            context,
            "RefundStatus",
            payment.Order!.Email,
            new Dictionary<string, string>
            {
                ["orderNumber"] = payment.Order.OrderNumber,
                ["refundStatus"] = status
            });

    private static void UpdateOrderRefundStatus(Order order, Payment payment)
    {
        var nextStatus = payment.Status == "Refunded" ? "Refunded" : "PartiallyRefunded";
        if (order.Status == nextStatus) return;
        order.Status = nextStatus;
        AppendOrderHistory(
            order,
            nextStatus,
            $"Razorpay refund total: {payment.Currency} {payment.RefundedAmount:F2}.");
    }

    private static void AppendOrderHistory(Order order, string status, string description)
    {
        order.StatusHistory.Add(new OrderStatusHistory
        {
            Id = Guid.NewGuid(),
            Status = status,
            Description = Truncate(description, 500) ?? status,
            OccurredAtUtc = DateTimeOffset.UtcNow
        });
    }

    private static PaymentTransaction CreateTransaction(
        Payment payment,
        string type,
        string status,
        string? reference,
        decimal amount,
        string currency,
        string? description,
        string? failureCode = null) =>
        new()
        {
            Id = Guid.NewGuid(),
            PaymentId = payment.Id,
            Type = type,
            Status = status,
            ProviderReference = Truncate(reference, 100),
            Amount = amount,
            Currency = currency,
            Description = Truncate(description, 500),
            FailureCode = Truncate(failureCode, 100),
            OccurredAtUtc = DateTimeOffset.UtcNow
        };

    private static PaymentDto Map(Payment payment) =>
        new(
            payment.Id,
            payment.OrderId,
            payment.Provider,
            payment.Status,
            payment.Amount,
            payment.RefundedAmount,
            payment.Currency,
            payment.ProviderPaymentLinkId,
            payment.ProviderPaymentId,
            payment.CheckoutUrl,
            payment.FailureCode,
            payment.FailureDescription,
            payment.CreatedAtUtc,
            payment.UpdatedAtUtc,
            payment.Transactions.OrderBy(transaction => transaction.OccurredAtUtc)
                .Select(transaction => new PaymentTransactionDto(
                    transaction.Id,
                    transaction.Type,
                    transaction.Status,
                    transaction.ProviderReference,
                    transaction.Amount,
                    transaction.Currency,
                    transaction.FailureCode,
                    transaction.Description,
                    transaction.OccurredAtUtc))
                .ToList(),
            payment.Refunds.OrderBy(refund => refund.CreatedAtUtc)
                .Select(refund => new PaymentRefundDto(
                    refund.Id,
                    refund.ProviderRefundId,
                    refund.Amount,
                    refund.Currency,
                    refund.Status,
                    refund.Reason,
                    refund.CreatedAtUtc))
                .ToList());

    private void EnsureProviderConfiguration(bool webhookRequired)
    {
        if (string.IsNullOrWhiteSpace(configuration["Payments:Razorpay:KeyId"]) ||
            string.IsNullOrWhiteSpace(configuration["Payments:Razorpay:KeySecret"]) ||
            webhookRequired && string.IsNullOrWhiteSpace(configuration["Payments:Razorpay:WebhookSecret"]))
        {
            throw new PaymentProviderException(
                webhookRequired
                    ? "Razorpay payment and webhook credentials are not configured."
                    : "Razorpay payment credentials are not configured.",
                outcomeUnknown: false);
        }
    }

    private static string NormalizeRefundStatus(string? status) => status?.ToLowerInvariant() switch
    {
        "processed" => "Processed",
        "pending" => "Pending",
        "failed" => "Failed",
        _ => "NeedsReview"
    };

    private static string? GetString(JsonElement element, string propertyName) =>
        element.ValueKind == JsonValueKind.Object &&
        element.TryGetProperty(propertyName, out var value) &&
        value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static decimal? GetDecimal(JsonElement element, string propertyName) =>
        element.ValueKind == JsonValueKind.Object &&
        element.TryGetProperty(propertyName, out var value) &&
        value.TryGetDecimal(out var result)
            ? result
            : null;

    private static JsonElement? GetEntity(JsonElement root, string key) =>
        root.TryGetProperty("payload", out var payload) &&
        payload.TryGetProperty(key, out var entityWrapper) &&
        entityWrapper.TryGetProperty("entity", out var entity)
            ? entity
            : null;

    private static long ToMinorUnits(decimal amount)
    {
        var minorUnits = amount * 100m;
        if (minorUnits != decimal.Truncate(minorUnits) || minorUnits > long.MaxValue)
        {
            throw new InvalidOperationException("Razorpay checkout supports two-decimal currencies and the amount is outside the provider limit.");
        }

        return decimal.ToInt64(minorUnits);
    }

    private static bool VerifyHmac(string secret, string message, string signature)
    {
        if (string.IsNullOrWhiteSpace(signature))
        {
            return false;
        }

        try
        {
            var expected = HMACSHA256.HashData(
                Encoding.UTF8.GetBytes(secret),
                Encoding.UTF8.GetBytes(message));
            var supplied = Convert.FromHexString(signature);
            return supplied.Length == expected.Length &&
                   CryptographicOperations.FixedTimeEquals(supplied, expected);
        }
        catch (FormatException)
        {
            return false;
        }
    }

    private static string? Truncate(string? value, int maxLength) =>
        string.IsNullOrEmpty(value) || value.Length <= maxLength
            ? value
            : value[..maxLength];
}
