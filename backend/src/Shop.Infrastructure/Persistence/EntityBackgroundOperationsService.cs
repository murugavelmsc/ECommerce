using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Shop.Application.Abstractions;

namespace Shop.Infrastructure.Persistence;

public sealed class EntityBackgroundOperationsService(
    CommerceDbContext dbContext,
    IConfiguration configuration)
    : IBackgroundOperationsService
{
    public async Task<BackgroundJobOperationsStatus> GetStatusAsync(
        CancellationToken cancellationToken = default)
    {
        var pending = await dbContext.NotificationJobs.CountAsync(
            job => job.Status == "Pending",
            cancellationToken);
        var processing = await dbContext.NotificationJobs.CountAsync(
            job => job.Status == "Processing",
            cancellationToken);
        var failed = await dbContext.NotificationJobs.CountAsync(
            job => job.Status == "Failed",
            cancellationToken);
        var unprocessed = await dbContext.OutboxMessages.CountAsync(
            message => message.ProcessedAtUtc == null,
            cancellationToken);
        var latestRun = await dbContext.PaymentReconciliationRuns.AsNoTracking()
            .OrderByDescending(run => run.StartedAtUtc)
            .Select(run => new
            {
                run.StartedAtUtc,
                run.Status,
                run.MismatchesFound
            })
            .FirstOrDefaultAsync(cancellationToken);
        var reconciliationScheduled = bool.TryParse(
            configuration["BackgroundJobs:PaymentReconciliation:Enabled"],
            out var scheduled) && scheduled;
        var intervalMinutes = int.TryParse(
            configuration["BackgroundJobs:PaymentReconciliation:IntervalMinutes"],
            out var configuredInterval)
            ? configuredInterval
            : 15;

        return new BackgroundJobOperationsStatus(
            pending,
            processing,
            failed,
            unprocessed,
            reconciliationScheduled,
            intervalMinutes,
            latestRun?.StartedAtUtc,
            latestRun?.Status,
            latestRun?.MismatchesFound);
    }
}
