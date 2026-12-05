using Shop.Application.Abstractions;

namespace Shop.WebApi.HostedServices;

public sealed class ContentPublicationWorker(
    IServiceScopeFactory scopeFactory,
    ILogger<ContentPublicationWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var contentService = scope.ServiceProvider.GetRequiredService<IContentManagementService>();
                var publishedCount = await contentService.PublishScheduledAsync(stoppingToken);
                if (publishedCount > 0)
                {
                    logger.LogInformation("Published {Count} scheduled content pages.", publishedCount);
                }

                await timer.WaitForNextTickAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogError(exception, "Scheduled content publication failed.");
                await Task.Delay(TimeSpan.FromSeconds(30), stoppingToken);
            }
        }
    }
}
