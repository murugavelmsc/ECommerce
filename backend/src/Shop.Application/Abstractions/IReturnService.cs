namespace Shop.Application.Abstractions;

public sealed record ReturnItemRequest(Guid OrderItemId, int Quantity);

public sealed record CreateReturnRequest(
    Guid OrderId,
    string Reason,
    IReadOnlyList<ReturnItemRequest> Items,
    string? EvidenceUrl);

public sealed record ReturnInspectionItem(
    Guid ReturnItemId,
    string Condition,
    bool Restock);

public sealed record ReturnInspectionRequest(
    string Note,
    IReadOnlyList<ReturnInspectionItem> Items);

public sealed record ReturnItemDto(
    Guid ReturnItemId,
    Guid OrderItemId,
    string ProductName,
    string? VariantName,
    int Quantity,
    string? InspectionCondition,
    bool Restock,
    bool RestockApplied);

public sealed record ReturnRequestDto(
    Guid Id,
    Guid OrderId,
    string OrderNumber,
    string Status,
    string Reason,
    string? EvidenceUrl,
    string? DecisionNote,
    string? InspectionNote,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    DateTimeOffset? ReceivedAtUtc,
    DateTimeOffset? RestockedAtUtc,
    DateTimeOffset? RefundedAtUtc,
    IReadOnlyList<ReturnItemDto> Items,
    IReadOnlyList<OrderStatusHistoryDto> StatusHistory);

public interface IReturnService
{
    Task<ReturnRequestDto> CreateAsync(Guid customerId, CreateReturnRequest request, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ReturnRequestDto>> GetCustomerRequestsAsync(Guid customerId, CancellationToken cancellationToken = default);
    Task<ReturnRequestDto?> GetAsync(Guid requestId, Guid? customerId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ReturnRequestDto>> GetAdminRequestsAsync(int page, int pageSize, CancellationToken cancellationToken = default);
    Task<ReturnRequestDto> ReviewAsync(Guid requestId, bool approve, string note, Guid actorId, CancellationToken cancellationToken = default);
    Task<ReturnRequestDto> InspectAsync(Guid requestId, ReturnInspectionRequest request, Guid actorId, CancellationToken cancellationToken = default);
    Task<ReturnRequestDto> RefundAsync(Guid requestId, Guid actorId, CancellationToken cancellationToken = default);
}
