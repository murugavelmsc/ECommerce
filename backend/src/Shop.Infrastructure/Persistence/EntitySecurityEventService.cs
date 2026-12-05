using System.Diagnostics;
using Microsoft.EntityFrameworkCore;
using Shop.Application.Abstractions;
using Shop.Domain.Entities;

namespace Shop.Infrastructure.Persistence;

public sealed class EntitySecurityEventService(CommerceDbContext dbContext) : ISecurityEventService
{
    public async Task RecordAsync(SecurityEventEntry entry, CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        var eventType = entry.EventType;
        var details = entry.Details;
        if (!string.IsNullOrWhiteSpace(entry.IpAddress) &&
            eventType is "AuthenticationFailure" or "RateLimitExceeded")
        {
            var lookback = eventType == "AuthenticationFailure"
                ? TimeSpan.FromMinutes(10)
                : TimeSpan.FromMinutes(5);
            var repeatedCount = await dbContext.SecurityEvents
                .CountAsync(
                    item => item.IpAddress == entry.IpAddress &&
                            item.EventType == eventType &&
                            item.OccurredAtUtc >= now.Subtract(lookback),
                    cancellationToken);
            var threshold = eventType == "AuthenticationFailure" ? 4 : 2;
            if (repeatedCount >= threshold)
            {
                eventType = eventType == "AuthenticationFailure"
                    ? "RepeatedAuthenticationFailures"
                    : "RepeatedRateLimitRequests";
                details = eventType == "RepeatedAuthenticationFailures"
                    ? "Repeated authentication failures were observed from this network address."
                    : "Repeated rate-limited requests were observed from this network address.";
            }
        }

        dbContext.SecurityEvents.Add(new SecurityEvent
        {
            Id = Guid.NewGuid(),
            EventType = Limit(eventType, 80),
            ActorId = entry.ActorId,
            Outcome = Limit(entry.Outcome, 40),
            Details = Limit(details, 500),
            IpAddress = entry.IpAddress is null ? null : Limit(entry.IpAddress, 64),
            CorrelationId = Limit(
                entry.CorrelationId ??
                Activity.Current?.GetTagItem("correlation.id")?.ToString() ??
                Activity.Current?.TraceId.ToString() ??
                string.Empty,
                64),
            OccurredAtUtc = now
        });
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<SecurityEventPage> GetPageAsync(
        int page,
        int pageSize,
        string? eventType,
        DateTimeOffset? fromUtc,
        DateTimeOffset? toUtc,
        CancellationToken cancellationToken = default)
    {
        var query = Filter(eventType, fromUtc, toUtc);
        var totalCount = await query.CountAsync(cancellationToken);
        var items = await query.OrderByDescending(item => item.OccurredAtUtc)
            .ThenByDescending(item => item.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
        return new SecurityEventPage(items, page, pageSize, totalCount);
    }

    public async Task<IReadOnlyList<SecurityEvent>> GetForExportAsync(
        string? eventType,
        DateTimeOffset? fromUtc,
        DateTimeOffset? toUtc,
        CancellationToken cancellationToken = default)
    {
        return await Filter(eventType, fromUtc, toUtc)
            .OrderByDescending(item => item.OccurredAtUtc)
            .ThenByDescending(item => item.Id)
            .Take(10_001)
            .ToListAsync(cancellationToken);
    }

    private IQueryable<SecurityEvent> Filter(
        string? eventType,
        DateTimeOffset? fromUtc,
        DateTimeOffset? toUtc)
    {
        var query = dbContext.SecurityEvents.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(eventType))
        {
            query = query.Where(item => item.EventType == eventType);
        }
        if (fromUtc.HasValue)
        {
            query = query.Where(item => item.OccurredAtUtc >= fromUtc.Value);
        }
        if (toUtc.HasValue)
        {
            query = query.Where(item => item.OccurredAtUtc < toUtc.Value);
        }

        return query;
    }

    private static string Limit(string value, int maximumLength) =>
        value.Length <= maximumLength ? value : value[..maximumLength];
}
