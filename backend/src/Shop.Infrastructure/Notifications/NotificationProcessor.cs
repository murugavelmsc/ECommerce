using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Shop.Application.Abstractions;
using Shop.Infrastructure.Persistence;

namespace Shop.Infrastructure.Notifications;

public sealed class NotificationProcessor(
    CommerceDbContext dbContext,
    IEmailSender emailSender,
    ILogger<NotificationProcessor> logger) : INotificationProcessor
{
    private const int MaximumAttempts = 6;

    public async Task<bool> ProcessOneAsync(CancellationToken cancellationToken = default)
    {
        var now = DateTimeOffset.UtcNow;
        Guid jobId;
        await using (var transaction = await dbContext.Database.BeginTransactionAsync(
                         System.Data.IsolationLevel.Serializable,
                         cancellationToken))
        {
            var job = await dbContext.NotificationJobs
                .Where(current =>
                    current.Status == "Pending" && current.NextAttemptAtUtc <= now ||
                    current.Status == "Processing" && current.LockedUntilUtc <= now)
                .OrderBy(current => current.NextAttemptAtUtc)
                .ThenBy(current => current.CreatedAtUtc)
                .FirstOrDefaultAsync(cancellationToken);
            if (job is null)
            {
                return false;
            }

            job.Status = "Processing";
            job.AttemptCount++;
            job.LockedUntilUtc = now.AddMinutes(2);
            job.LastError = null;
            jobId = job.Id;
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        var claimedJob = await dbContext.NotificationJobs
            .AsNoTracking()
            .FirstAsync(job => job.Id == jobId, cancellationToken);
        var template = await dbContext.NotificationTemplates.AsNoTracking()
            .FirstOrDefaultAsync(
                current => current.Key == claimedJob.TemplateKey && current.IsEnabled,
                cancellationToken);
        try
        {
            if (template is null)
            {
                throw new InvalidOperationException("The notification template is missing or disabled.");
            }

            var values = JsonSerializer.Deserialize<Dictionary<string, string>>(claimedJob.DataJson)
                         ?? throw new InvalidOperationException("Notification data could not be read.");
            var subject = Render(template.SubjectTemplate, values, encodeHtml: false);
            var body = Render(template.BodyTemplate, values, encodeHtml: true);
            await emailSender.SendAsync(claimedJob.Recipient, subject, body, cancellationToken);
            await CompleteAsync(claimedJob, delivered: true, null, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Notification delivery failed for job {NotificationJobId}.", jobId);
            await CompleteAsync(claimedJob, delivered: false, exception.Message, cancellationToken);
        }

        return true;
    }

    private async Task CompleteAsync(
        Shop.Domain.Entities.NotificationJob claimedJob,
        bool delivered,
        string? error,
        CancellationToken cancellationToken)
    {
        var job = await dbContext.NotificationJobs
            .FirstAsync(current => current.Id == claimedJob.Id, cancellationToken);
        var now = DateTimeOffset.UtcNow;
        var status = delivered
            ? "Delivered"
            : job.AttemptCount >= MaximumAttempts
                ? "Failed"
                : "Pending";
        job.Status = status;
        job.LockedUntilUtc = null;
        job.LastError = delivered ? null : Limit(error ?? "Delivery failed.", 1000);
        job.DeliveredAtUtc = delivered ? now : null;
        if (!delivered && status == "Pending")
        {
            var delayMinutes = Math.Min(60, 2 * (1 << Math.Min(job.AttemptCount - 1, 5)));
            job.NextAttemptAtUtc = now.AddMinutes(delayMinutes);
        }

        var lastAttemptNumber = await dbContext.NotificationDeliveryLogs
            .Where(log => log.NotificationJobId == job.Id)
            .MaxAsync(log => (int?)log.AttemptNumber, cancellationToken) ?? 0;
        dbContext.NotificationDeliveryLogs.Add(new Shop.Domain.Entities.NotificationDeliveryLog
        {
            Id = Guid.NewGuid(),
            NotificationJobId = job.Id,
            AttemptNumber = lastAttemptNumber + 1,
            Status = delivered ? "Delivered" : status == "Failed" ? "Failed" : "Retrying",
            Error = delivered ? null : job.LastError,
            OccurredAtUtc = now
        });
        if (delivered || status == "Failed")
        {
            await dbContext.OutboxMessages
                .Where(message => message.Id == job.OutboxMessageId)
                .ExecuteUpdateAsync(
                    setters => setters.SetProperty(message => message.ProcessedAtUtc, (DateTimeOffset?)now),
                    cancellationToken);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }

    private static string Render(
        string template,
        IReadOnlyDictionary<string, string> values,
        bool encodeHtml)
    {
        foreach (var (key, value) in values)
        {
            template = template.Replace(
                $"{{{{{key}}}}}",
                encodeHtml
                    ? HtmlEncoder.Default.Encode(value)
                    : value.Replace("\r", string.Empty, StringComparison.Ordinal)
                        .Replace("\n", string.Empty, StringComparison.Ordinal),
                StringComparison.Ordinal);
        }

        return template;
    }

    private static string Limit(string value, int maximumLength) =>
        value.Length <= maximumLength ? value : value[..maximumLength];
}

public interface INotificationProcessor
{
    Task<bool> ProcessOneAsync(CancellationToken cancellationToken = default);
}
