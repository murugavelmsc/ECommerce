using Microsoft.EntityFrameworkCore;
using Shop.Application.Abstractions;
using Shop.Domain.Entities;

namespace Shop.Infrastructure.Persistence;

public sealed class EntitySupportService(CommerceDbContext dbContext) : ISupportService
{
    private const int MaximumPageSize = 50;
    private static readonly string[] TicketStatuses = ["Open", "InProgress", "WaitingForCustomer", "Resolved", "Closed"];
    private static readonly string[] TicketPriorities = ["Low", "Normal", "High", "Urgent"];

    public async Task<SupportTicketDto> CreateAsync(
        Guid customerId,
        CreateSupportTicketRequest request,
        CancellationToken cancellationToken = default)
    {
        ValidateText(request.Subject, 180, "subject");
        ValidateText(request.Message, 5000, "message");
        var customer = await dbContext.Customers.AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == customerId, cancellationToken)
            ?? throw new KeyNotFoundException("Customer not found.");
        Order? order = null;
        if (request.OrderId is { } orderId)
        {
            order = await dbContext.Orders.AsNoTracking()
                .FirstOrDefaultAsync(item => item.Id == orderId && item.CustomerId == customerId, cancellationToken);
            if (order is null)
            {
                throw new KeyNotFoundException("The order was not found for this customer.");
            }
        }

        var now = DateTimeOffset.UtcNow;
        var ticket = new SupportTicket
        {
            Id = Guid.NewGuid(),
            TicketNumber = $"SUP-{now:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..8].ToUpperInvariant()}",
            CustomerId = customerId,
            OrderId = order?.Id,
            Subject = request.Subject.Trim(),
            Status = "Open",
            Priority = "Normal",
            CreatedAtUtc = now,
            UpdatedAtUtc = now,
            Messages =
            [
                new SupportMessage
                {
                    Id = Guid.NewGuid(),
                    AuthorId = customerId,
                    AuthorRole = "Customer",
                    Body = request.Message.Trim(),
                    CreatedAtUtc = now
                }
            ],
            StatusHistory =
            [
                new SupportStatusHistory
                {
                    Id = Guid.NewGuid(),
                    ActorId = customerId,
                    Status = "Open",
                    Description = "Ticket created by customer.",
                    OccurredAtUtc = now
                }
            ]
        };
        dbContext.SupportTickets.Add(ticket);
        await dbContext.SaveChangesAsync(cancellationToken);
        var createdTicket = await LoadTicketGraph(dbContext.SupportTickets.AsNoTracking()
                .Where(item => item.Id == ticket.Id))
            .FirstAsync(cancellationToken);
        return Map(createdTicket, includeInternal: false);
    }

    public async Task<IReadOnlyList<SupportTicketDto>> GetCustomerTicketsAsync(
        Guid customerId,
        CancellationToken cancellationToken = default)
    {
        var tickets = await LoadTicketGraph(dbContext.SupportTickets.AsNoTracking()
                .Where(ticket => ticket.CustomerId == customerId))
            .OrderByDescending(ticket => ticket.UpdatedAtUtc)
            .Take(50)
            .ToListAsync(cancellationToken);
        return tickets.Select(ticket => Map(ticket, includeInternal: false)).ToList();
    }

    public async Task<SupportTicketDto?> GetCustomerTicketAsync(
        Guid ticketId,
        Guid customerId,
        CancellationToken cancellationToken = default)
    {
        var ticket = await LoadTicketGraph(dbContext.SupportTickets.AsNoTracking()
                .Where(item => item.Id == ticketId && item.CustomerId == customerId))
            .FirstOrDefaultAsync(cancellationToken);
        return ticket is null ? null : Map(ticket, includeInternal: false);
    }

    public async Task<SupportTicketDto> AddCustomerMessageAsync(
        Guid ticketId,
        Guid customerId,
        string body,
        CancellationToken cancellationToken = default)
    {
        ValidateText(body, 5000, "message");
        var ticket = await LoadTicketGraph(dbContext.SupportTickets
                .Where(item => item.Id == ticketId && item.CustomerId == customerId))
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new KeyNotFoundException("Support ticket not found.");
        if (ticket.Status == "Closed")
        {
            throw new InvalidOperationException("A closed ticket cannot receive additional messages.");
        }

        var now = DateTimeOffset.UtcNow;
        ticket.Messages.Add(NewMessage(ticketId, customerId, "Customer", body.Trim(), false, now));
        if (ticket.Status is "Resolved" or "WaitingForCustomer")
        {
            ticket.Status = "Open";
            ticket.StatusHistory.Add(NewStatusHistory(ticketId, customerId, "Open", "Customer replied; ticket reopened.", now));
        }

        ticket.UpdatedAtUtc = now;
        await dbContext.SaveChangesAsync(cancellationToken);
        return Map(ticket, includeInternal: false);
    }

    public async Task<IReadOnlyList<SupportTicketDto>> SearchTicketsAsync(
        string? query,
        string? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        ValidatePaging(page, pageSize);
        if (!string.IsNullOrWhiteSpace(status) && !TicketStatuses.Contains(status, StringComparer.Ordinal))
        {
            throw new ArgumentException("The ticket status is not supported.");
        }

        var tickets = dbContext.SupportTickets.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(status))
        {
            tickets = tickets.Where(ticket => ticket.Status == status);
        }

        if (!string.IsNullOrWhiteSpace(query))
        {
            var search = query.Trim();
            if (search.Length > 320)
            {
                throw new ArgumentException("Ticket search text must be at most 320 characters.");
            }

            var emailSearch = search.ToUpperInvariant();
            tickets = tickets.Where(ticket =>
                ticket.TicketNumber == search ||
                ticket.Subject.Contains(search) ||
                ticket.Customer!.NormalizedEmail == emailSearch ||
                ticket.Customer.FirstName.Contains(search) ||
                ticket.Customer.LastName.Contains(search) ||
                (ticket.Order != null && ticket.Order.OrderNumber == search));
        }

        var result = await LoadTicketGraph(tickets)
            .OrderByDescending(ticket => ticket.UpdatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
        return result.Select(ticket => Map(ticket, includeInternal: true)).ToList();
    }

    public async Task<SupportTicketDto?> GetStaffTicketAsync(
        Guid ticketId,
        CancellationToken cancellationToken = default)
    {
        var ticket = await LoadTicketGraph(dbContext.SupportTickets.AsNoTracking()
                .Where(item => item.Id == ticketId))
            .FirstOrDefaultAsync(cancellationToken);
        return ticket is null ? null : Map(ticket, includeInternal: true);
    }

    public async Task<SupportTicketDto> AddStaffMessageAsync(
        Guid ticketId,
        Guid actorId,
        string actorRole,
        string body,
        bool isInternal,
        CancellationToken cancellationToken = default)
    {
        ValidateText(body, 5000, "message");
        if (actorId == Guid.Empty || actorRole is not ("Admin" or "Support"))
        {
            throw new ArgumentException("A valid support agent identity is required.");
        }

        var ticket = await LoadTicketGraph(dbContext.SupportTickets.Where(item => item.Id == ticketId))
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new KeyNotFoundException("Support ticket not found.");
        if (ticket.Status == "Closed" && !isInternal)
        {
            throw new InvalidOperationException("A customer-visible reply cannot be added to a closed ticket.");
        }

        var now = DateTimeOffset.UtcNow;
        ticket.Messages.Add(NewMessage(ticketId, actorId, actorRole, body.Trim(), isInternal, now));
        if (!isInternal && ticket.Status == "Open")
        {
            ticket.Status = "WaitingForCustomer";
            ticket.StatusHistory.Add(NewStatusHistory(
                ticketId, actorId, "WaitingForCustomer", "Support agent sent a customer-visible reply.", now));
        }

        ticket.UpdatedAtUtc = now;
        await dbContext.SaveChangesAsync(cancellationToken);
        return Map(ticket, includeInternal: true);
    }

    public async Task<SupportTicketDto> UpdateTicketAsync(
        Guid ticketId,
        Guid actorId,
        Guid? assignedToId,
        string? status,
        string? priority,
        bool escalate,
        CancellationToken cancellationToken = default)
    {
        if (actorId == Guid.Empty ||
            status is not null && !TicketStatuses.Contains(status, StringComparer.Ordinal) ||
            priority is not null && !TicketPriorities.Contains(priority, StringComparer.Ordinal))
        {
            throw new ArgumentException("Provide a valid agent, ticket status, and priority.");
        }

        if (assignedToId is { } assigneeId)
        {
            var assigneeRole = await dbContext.Customers.AsNoTracking()
                .Where(customer => customer.Id == assigneeId)
                .Select(customer => customer.Role)
                .FirstOrDefaultAsync(cancellationToken);
            if (assigneeRole is not ("Admin" or "Support"))
            {
                throw new ArgumentException("Tickets may only be assigned to Admin or Support users.");
            }
        }

        var ticket = await LoadTicketGraph(dbContext.SupportTickets.Where(item => item.Id == ticketId))
            .FirstOrDefaultAsync(cancellationToken)
            ?? throw new KeyNotFoundException("Support ticket not found.");
        var now = DateTimeOffset.UtcNow;
        var changes = new List<string>();
        if (ticket.AssignedToId != assignedToId)
        {
            ticket.AssignedToId = assignedToId;
            changes.Add(assignedToId is null ? "Ticket unassigned." : "Ticket assignment updated.");
        }

        if (status is not null && ticket.Status != status)
        {
            if (!CanTransition(ticket.Status, status))
            {
                throw new InvalidOperationException($"A ticket cannot move from {ticket.Status} to {status}.");
            }

            ticket.Status = status;
            ticket.StatusHistory.Add(NewStatusHistory(ticketId, actorId, status, $"Status changed to {status}.", now));
        }

        if (priority is not null)
        {
            ticket.Priority = priority;
            changes.Add($"Priority set to {priority}.");
        }

        if (escalate && ticket.EscalatedAtUtc is null)
        {
            ticket.EscalatedAtUtc = now;
            ticket.Priority = "Urgent";
            changes.Add("Ticket escalated.");
        }

        if (changes.Count > 0)
        {
            ticket.StatusHistory.Add(NewStatusHistory(
                ticketId, actorId, ticket.Status, string.Join(" ", changes), now, isInternal: true));
        }

        ticket.UpdatedAtUtc = now;
        await dbContext.SaveChangesAsync(cancellationToken);
        return Map(ticket, includeInternal: true);
    }

    public async Task<IReadOnlyList<SupportOrderSearchDto>> SearchOrdersAsync(
        string query,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        ValidatePaging(page, pageSize);
        if (string.IsNullOrWhiteSpace(query) || query.Trim().Length > 320)
        {
            throw new ArgumentException("Provide an order number or customer email to search.");
        }

        var search = query.Trim();
        var orders = await dbContext.Orders.AsNoTracking()
            .Where(order =>
                order.OrderNumber == search ||
                order.Email == search)
            .Include(order => order.StatusHistory.OrderByDescending(history => history.OccurredAtUtc).Take(100))
            .Include(order => order.Payments)
                .ThenInclude(payment => payment.Transactions.OrderByDescending(transaction => transaction.OccurredAtUtc).Take(100))
            .Include(order => order.Shipments)
                .ThenInclude(shipment => shipment.StatusHistory.OrderByDescending(history => history.OccurredAtUtc).Take(100))
            .AsSplitQuery()
            .OrderByDescending(order => order.CreatedAtUtc)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
        var customerIds = orders.Select(order => order.CustomerId).Distinct().ToList();
        var customers = await dbContext.Customers.AsNoTracking()
            .Where(customer => customerIds.Contains(customer.Id))
            .Select(customer => new { customer.Id, customer.FirstName, customer.LastName, customer.Email })
            .ToDictionaryAsync(customer => customer.Id, cancellationToken);
        return orders.Select(order =>
        {
            customers.TryGetValue(order.CustomerId, out var customer);
            return new SupportOrderSearchDto(
                order.Id,
                order.OrderNumber,
                customer is null ? "Customer" : $"{customer.FirstName} {customer.LastName}",
                customer?.Email ?? order.Email,
                order.Status,
                order.CreatedAtUtc,
                order.TotalAmount,
                order.Currency,
                order.Payments.Select(payment => payment.Status).ToList(),
                order.Shipments.Select(shipment => shipment.Status).ToList(),
                OrderTimeline(order),
                PaymentTimeline(order),
                ShipmentTimeline(order));
        }).ToList();
    }

    private static IQueryable<SupportTicket> LoadTicketGraph(IQueryable<SupportTicket> tickets) =>
        tickets
            .Include(ticket => ticket.Customer)
            .Include(ticket => ticket.Order)
                .ThenInclude(order => order!.StatusHistory.OrderByDescending(history => history.OccurredAtUtc).Take(100))
            .Include(ticket => ticket.Order)
                .ThenInclude(order => order!.Payments)
                .ThenInclude(payment => payment.Transactions.OrderByDescending(transaction => transaction.OccurredAtUtc).Take(100))
            .Include(ticket => ticket.Order)
                .ThenInclude(order => order!.Shipments)
                .ThenInclude(shipment => shipment.StatusHistory.OrderByDescending(history => history.OccurredAtUtc).Take(100))
            .Include(ticket => ticket.Messages
                .OrderByDescending(message => message.CreatedAtUtc)
                .Take(50))
            .Include(ticket => ticket.StatusHistory
                .OrderByDescending(history => history.OccurredAtUtc)
                .Take(50))
            .AsSplitQuery();

    private static SupportTicketDto Map(SupportTicket ticket, bool includeInternal)
    {
        var messages = ticket.Messages
            .Where(message => includeInternal || !message.IsInternal)
            .OrderBy(message => message.CreatedAtUtc)
            .TakeLast(50)
            .Select(message => new SupportMessageDto(
                message.Id, message.AuthorId, message.AuthorRole, message.Body, message.IsInternal, message.CreatedAtUtc))
            .ToList();
        var history = ticket.StatusHistory
            .Where(item => includeInternal || !item.IsInternal)
            .OrderBy(item => item.OccurredAtUtc)
            .TakeLast(50)
            .Select(item => new SupportStatusHistoryDto(
                item.Id, item.Status, item.Description, item.OccurredAtUtc, item.IsInternal))
            .ToList();
        var order = ticket.Order is null
            ? null
            : new SupportOrderContextDto(
                ticket.Order.Id,
                ticket.Order.OrderNumber,
                ticket.Order.Status,
                ticket.Order.CreatedAtUtc,
                ticket.Order.TotalAmount,
                ticket.Order.Currency,
                ticket.Order.Payments.Select(payment => payment.Status).ToList(),
                ticket.Order.Shipments.Select(shipment => shipment.Status).ToList(),
                OrderTimeline(ticket.Order),
                PaymentTimeline(ticket.Order),
                ShipmentTimeline(ticket.Order));

        return new SupportTicketDto(
            ticket.Id,
            ticket.TicketNumber,
            ticket.CustomerId,
            ticket.Customer is null ? "Customer" : $"{ticket.Customer.FirstName} {ticket.Customer.LastName}",
            ticket.Customer?.Email ?? string.Empty,
            ticket.OrderId,
            ticket.Subject,
            ticket.Status,
            ticket.Priority,
            includeInternal ? ticket.AssignedToId : null,
            ticket.EscalatedAtUtc,
            ticket.CreatedAtUtc,
            ticket.UpdatedAtUtc,
            order,
            messages,
            history);
    }

    private static IReadOnlyList<SupportTimelineEventDto> OrderTimeline(Order order) =>
        order.StatusHistory
            .OrderBy(history => history.OccurredAtUtc)
            .TakeLast(100)
            .Select(history => new SupportTimelineEventDto(
                "Order", history.Status, history.Description, history.OccurredAtUtc))
            .ToList();

    private static IReadOnlyList<SupportTimelineEventDto> PaymentTimeline(Order order) =>
        order.Payments
            .SelectMany(payment => payment.Transactions.Count > 0
                ? payment.Transactions.Select(transaction => new SupportTimelineEventDto(
                    "Payment",
                    transaction.Status,
                    transaction.Type,
                    transaction.OccurredAtUtc))
                : [new SupportTimelineEventDto("Payment", payment.Status, payment.Status, payment.UpdatedAtUtc)])
            .OrderBy(item => item.OccurredAtUtc)
            .TakeLast(100)
            .ToList();

    private static IReadOnlyList<SupportTimelineEventDto> ShipmentTimeline(Order order) =>
        order.Shipments
            .SelectMany(shipment => shipment.StatusHistory.Count > 0
                ? shipment.StatusHistory.Select(history => new SupportTimelineEventDto(
                    "Shipment",
                    history.Status,
                    string.IsNullOrWhiteSpace(history.Location)
                        ? history.Description
                        : $"{history.Description} · {history.Location}",
                    history.OccurredAtUtc))
                : [new SupportTimelineEventDto("Shipment", shipment.Status, shipment.Status, shipment.CreatedAtUtc)])
            .OrderBy(item => item.OccurredAtUtc)
            .TakeLast(100)
            .ToList();

    private static SupportMessage NewMessage(
        Guid ticketId,
        Guid authorId,
        string authorRole,
        string body,
        bool isInternal,
        DateTimeOffset now) =>
        new()
        {
            Id = Guid.NewGuid(),
            SupportTicketId = ticketId,
            AuthorId = authorId,
            AuthorRole = authorRole,
            Body = body,
            IsInternal = isInternal,
            CreatedAtUtc = now
        };

    private static SupportStatusHistory NewStatusHistory(
        Guid ticketId,
        Guid actorId,
        string status,
        string description,
        DateTimeOffset now,
        bool isInternal = false) =>
        new()
        {
            Id = Guid.NewGuid(),
            SupportTicketId = ticketId,
            ActorId = actorId,
            Status = status,
            Description = description,
            IsInternal = isInternal,
            OccurredAtUtc = now
        };

    private static void ValidateText(string? value, int maximumLength, string field)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Trim().Length > maximumLength)
        {
            throw new ArgumentException($"A {field} is required and must be at most {maximumLength} characters.");
        }
    }

    private static void ValidatePaging(int page, int pageSize)
    {
        if (page < 1 || pageSize is < 1 or > MaximumPageSize)
        {
            throw new ArgumentOutOfRangeException(nameof(page), $"Page must be positive and page size must be between 1 and {MaximumPageSize}.");
        }
    }

    private static bool CanTransition(string current, string next) =>
        current switch
        {
            "Open" => next is "InProgress" or "WaitingForCustomer" or "Resolved" or "Closed",
            "InProgress" => next is "Open" or "WaitingForCustomer" or "Resolved" or "Closed",
            "WaitingForCustomer" => next is "Open" or "InProgress" or "Resolved" or "Closed",
            "Resolved" => next is "Open" or "Closed",
            "Closed" => next == "Open",
            _ => false
        };
}
