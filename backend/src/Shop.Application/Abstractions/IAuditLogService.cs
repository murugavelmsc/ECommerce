using Shop.Domain.Entities;

namespace Shop.Application.Abstractions;

public record AuditLogEntry(
    Guid? ActorId,
    string ActorEmail,
    string ActorRole,
    string Action,
    string EntityType,
    string EntityId,
    string Details,
    string? IpAddress,
    string? CorrelationId = null);

public record AuditLogPage(
    IReadOnlyList<AuditLog> Items,
    int Page,
    int PageSize,
    int TotalCount);

public interface IAuditLogService
{
    Task WriteAsync(AuditLogEntry entry, CancellationToken cancellationToken = default);
    Task<AuditLogPage> GetPageAsync(
        int page,
        int pageSize,
        string? action,
        string? entityType,
        CancellationToken cancellationToken = default,
        string? actorEmail = null,
        string? entityId = null,
        DateTimeOffset? fromUtc = null,
        DateTimeOffset? toUtc = null);
    Task<IReadOnlyList<AuditLog>> GetForExportAsync(
        string? action,
        string? entityType,
        string? actorEmail,
        string? entityId,
        DateTimeOffset? fromUtc,
        DateTimeOffset? toUtc,
        CancellationToken cancellationToken = default);
}
