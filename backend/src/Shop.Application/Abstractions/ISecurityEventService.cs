using Shop.Domain.Entities;

namespace Shop.Application.Abstractions;

/// <summary>Describes a security event without credentials or request payloads.</summary>
public sealed record SecurityEventEntry(
    string EventType,
    Guid? ActorId,
    string Outcome,
    string Details,
    string? IpAddress,
    string? CorrelationId = null);

/// <summary>Represents one bounded page of security monitoring events.</summary>
public sealed record SecurityEventPage(
    IReadOnlyList<SecurityEvent> Items,
    int Page,
    int PageSize,
    int TotalCount);

public interface ISecurityEventService
{
    Task RecordAsync(SecurityEventEntry entry, CancellationToken cancellationToken = default);
    Task<SecurityEventPage> GetPageAsync(
        int page,
        int pageSize,
        string? eventType,
        DateTimeOffset? fromUtc,
        DateTimeOffset? toUtc,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SecurityEvent>> GetForExportAsync(
        string? eventType,
        DateTimeOffset? fromUtc,
        DateTimeOffset? toUtc,
        CancellationToken cancellationToken = default);
}
