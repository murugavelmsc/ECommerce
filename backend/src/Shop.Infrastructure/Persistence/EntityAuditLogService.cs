using Microsoft.EntityFrameworkCore;
using Shop.Application.Abstractions;
using Shop.Domain.Entities;
using System.Diagnostics;

namespace Shop.Infrastructure.Persistence;

public sealed class EntityAuditLogService(
    CommerceDbContext dbContext) : IAuditLogService
{
    public async Task WriteAsync(AuditLogEntry entry, CancellationToken cancellationToken = default)
    {
        dbContext.AuditLogs.Add(new AuditLog
        {
            Id = Guid.NewGuid(),
            ActorId = entry.ActorId,
            ActorEmail = Limit(entry.ActorEmail, 320),
            ActorRole = Limit(entry.ActorRole, 30),
            Action = Limit(entry.Action, 100),
            EntityType = Limit(entry.EntityType, 100),
            EntityId = Limit(entry.EntityId, 100),
            Details = Limit(entry.Details, 2000),
            IpAddress = entry.IpAddress is null ? null : Limit(entry.IpAddress, 64),
            CorrelationId = Limit(
                entry.CorrelationId ??
                Activity.Current?.GetTagItem("correlation.id")?.ToString() ??
                Activity.Current?.TraceId.ToString() ??
                string.Empty,
                64),
            OccurredAtUtc = DateTimeOffset.UtcNow
        });
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<AuditLogPage> GetPageAsync(
        int page,
        int pageSize,
        string? action,
        string? entityType,
        CancellationToken cancellationToken = default,
        string? actorEmail = null,
        string? entityId = null,
        DateTimeOffset? fromUtc = null,
        DateTimeOffset? toUtc = null)
    {
        var query = Filter(action, entityType, actorEmail, entityId, fromUtc, toUtc);
        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query.OrderByDescending(log => log.OccurredAtUtc)
            .ThenByDescending(log => log.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
        return new AuditLogPage(items, page, pageSize, totalCount);
    }

    public async Task<IReadOnlyList<AuditLog>> GetForExportAsync(
        string? action,
        string? entityType,
        string? actorEmail,
        string? entityId,
        DateTimeOffset? fromUtc,
        DateTimeOffset? toUtc,
        CancellationToken cancellationToken = default)
    {
        return await Filter(action, entityType, actorEmail, entityId, fromUtc, toUtc)
            .OrderByDescending(log => log.OccurredAtUtc)
            .ThenByDescending(log => log.Id)
            .Take(10_001)
            .ToListAsync(cancellationToken);
    }

    private IQueryable<AuditLog> Filter(
        string? action,
        string? entityType,
        string? actorEmail,
        string? entityId,
        DateTimeOffset? fromUtc,
        DateTimeOffset? toUtc)
    {
        var query = dbContext.AuditLogs.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(action))
        {
            query = query.Where(log => log.Action == action);
        }

        if (!string.IsNullOrWhiteSpace(entityType))
        {
            query = query.Where(log => log.EntityType == entityType);
        }
        if (!string.IsNullOrWhiteSpace(actorEmail))
        {
            query = query.Where(log => log.ActorEmail == actorEmail);
        }
        if (!string.IsNullOrWhiteSpace(entityId))
        {
            query = query.Where(log => log.EntityId == entityId);
        }
        if (fromUtc.HasValue)
        {
            query = query.Where(log => log.OccurredAtUtc >= fromUtc.Value);
        }
        if (toUtc.HasValue)
        {
            query = query.Where(log => log.OccurredAtUtc < toUtc.Value);
        }

        return query;
    }

    private static string Limit(string value, int maximumLength)
    {
        return value.Length <= maximumLength ? value : value[..maximumLength];
    }
}
