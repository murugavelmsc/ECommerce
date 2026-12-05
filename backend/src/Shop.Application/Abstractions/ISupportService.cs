namespace Shop.Application.Abstractions;

/// <summary>Customer request to open a support ticket.</summary>
public sealed record CreateSupportTicketRequest(Guid? OrderId, string Subject, string Message);

/// <summary>Message added to an existing support ticket.</summary>
public sealed record CreateSupportMessageRequest(string Body);

/// <summary>A ticket message, excluding internal notes from customer views.</summary>
public sealed record SupportMessageDto(
    Guid Id,
    Guid AuthorId,
    string AuthorRole,
    string Body,
    bool IsInternal,
    DateTimeOffset CreatedAtUtc);

/// <summary>A status-history entry for a support ticket.</summary>
public sealed record SupportStatusHistoryDto(
    Guid Id,
    string Status,
    string Description,
    DateTimeOffset OccurredAtUtc,
    bool IsInternal);

/// <summary>A redacted lifecycle event exposed to authorized support staff.</summary>
public sealed record SupportTimelineEventDto(
    string Source,
    string Status,
    string Description,
    DateTimeOffset OccurredAtUtc);

/// <summary>Minimal order context permitted for support investigation.</summary>
public sealed record SupportOrderContextDto(
    Guid Id,
    string OrderNumber,
    string Status,
    DateTimeOffset CreatedAtUtc,
    decimal TotalAmount,
    string Currency,
    IReadOnlyList<string> PaymentStatuses,
    IReadOnlyList<string> ShipmentStatuses,
    IReadOnlyList<SupportTimelineEventDto> OrderTimeline,
    IReadOnlyList<SupportTimelineEventDto> PaymentTimeline,
    IReadOnlyList<SupportTimelineEventDto> ShipmentTimeline);

/// <summary>Support ticket details visible to a customer or authorized support staff.</summary>
public sealed record SupportTicketDto(
    Guid Id,
    string TicketNumber,
    Guid CustomerId,
    string CustomerName,
    string CustomerEmail,
    Guid? OrderId,
    string Subject,
    string Status,
    string Priority,
    Guid? AssignedToId,
    DateTimeOffset? EscalatedAtUtc,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    SupportOrderContextDto? Order,
    IReadOnlyList<SupportMessageDto> Messages,
    IReadOnlyList<SupportStatusHistoryDto> StatusHistory);

/// <summary>Admin search result for an order, with only support-relevant information.</summary>
public sealed record SupportOrderSearchDto(
    Guid Id,
    string OrderNumber,
    string CustomerName,
    string CustomerEmail,
    string Status,
    DateTimeOffset CreatedAtUtc,
    decimal TotalAmount,
    string Currency,
    IReadOnlyList<string> PaymentStatuses,
    IReadOnlyList<string> ShipmentStatuses,
    IReadOnlyList<SupportTimelineEventDto> OrderTimeline,
    IReadOnlyList<SupportTimelineEventDto> PaymentTimeline,
    IReadOnlyList<SupportTimelineEventDto> ShipmentTimeline);

public interface ISupportService
{
    Task<SupportTicketDto> CreateAsync(Guid customerId, CreateSupportTicketRequest request, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SupportTicketDto>> GetCustomerTicketsAsync(Guid customerId, CancellationToken cancellationToken = default);
    Task<SupportTicketDto?> GetCustomerTicketAsync(Guid ticketId, Guid customerId, CancellationToken cancellationToken = default);
    Task<SupportTicketDto> AddCustomerMessageAsync(Guid ticketId, Guid customerId, string body, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SupportTicketDto>> SearchTicketsAsync(string? query, string? status, int page, int pageSize, CancellationToken cancellationToken = default);
    Task<SupportTicketDto?> GetStaffTicketAsync(Guid ticketId, CancellationToken cancellationToken = default);
    Task<SupportTicketDto> AddStaffMessageAsync(Guid ticketId, Guid actorId, string actorRole, string body, bool isInternal, CancellationToken cancellationToken = default);
    Task<SupportTicketDto> UpdateTicketAsync(Guid ticketId, Guid actorId, Guid? assignedToId, string? status, string? priority, bool escalate, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SupportOrderSearchDto>> SearchOrdersAsync(string query, int page, int pageSize, CancellationToken cancellationToken = default);
}
