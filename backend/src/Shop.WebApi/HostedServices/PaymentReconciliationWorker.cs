using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Shop.Application.Abstractions;
using Shop.Infrastructure.Persistence;

namespace Shop.WebApi.HostedServices;

public sealed class PaymentReconciliationWorker(
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    ILogger<PaymentReconciliationWorker> logger) : BackgroundService
{
    private const string JobName = "PaymentReconciliation";
    private static readonly TimeSpan LeaseDuration = TimeSpan.FromMinutes(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!configuration.GetValue<bool>("BackgroundJobs:PaymentReconciliation:Enabled"))
        {
            logger.LogInformation("Scheduled payment reconciliation is disabled.");
            return;
        }

        var intervalMinutes = configuration.GetValue<int?>(
            "BackgroundJobs:PaymentReconciliation:IntervalMinutes") ?? 15;
        if (intervalMinutes is < 5 or > 1440)
        {
            throw new InvalidOperationException(
                "BackgroundJobs:PaymentReconciliation:IntervalMinutes must be between 5 and 1440.");
        }

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(intervalMinutes));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await RunOnceAsync(stoppingToken);
        }
    }

    private async Task RunOnceAsync(CancellationToken cancellationToken)
    {
        var ownerId = Guid.NewGuid().ToString("N");
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var dbContext = scope.ServiceProvider.GetRequiredService<CommerceDbContext>();
            var now = DateTimeOffset.UtcNow;
            var acquired = await dbContext.BackgroundJobLeases
                .Where(lease => lease.JobName == JobName && lease.LockedUntilUtc <= now)
                .ExecuteUpdateAsync(
                    setters => setters
                        .SetProperty(lease => lease.OwnerId, ownerId)
                        .SetProperty(lease => lease.LockedUntilUtc, now.Add(LeaseDuration)),
                    cancellationToken);
            if (acquired == 0)
            {
                logger.LogInformation(
                    "Skipping scheduled payment reconciliation because another worker owns the lease.");
                return;
            }

            try
            {
                var paymentService = scope.ServiceProvider.GetRequiredService<IPaymentService>();
                var result = await paymentService.ReconcileAsync(cancellationToken);
                logger.LogInformation(
                    "Scheduled payment reconciliation {RunId} finished with status {Status}; checked {Checked}, updated {Updated}, mismatches {Mismatches}.",
                    result.RunId,
                    result.Status,
                    result.PaymentsChecked,
                    result.PaymentsUpdated,
                    result.MismatchesFound);
            }
            finally
            {
                await dbContext.BackgroundJobLeases
                    .Where(lease => lease.JobName == JobName && lease.OwnerId == ownerId)
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(lease => lease.OwnerId, string.Empty)
                            .SetProperty(lease => lease.LockedUntilUtc, DateTimeOffset.MinValue),
                        CancellationToken.None);
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Scheduled payment reconciliation failed.");
        }
    }
}
