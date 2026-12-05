using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Shop.Application.Abstractions;
using Shop.Infrastructure.Persistence;

namespace Shop.Infrastructure.Notifications;

public sealed class EntityNotificationManagementService(CommerceDbContext dbContext)
    : INotificationManagementService
{
    private static readonly Regex UnsafeMarkup = new(
        @"<\s*(script|iframe|object|embed)\b|javascript\s*:|\bon[a-z]+\s*=",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public async Task<IReadOnlyList<NotificationTemplateDto>> GetTemplatesAsync(
        CancellationToken cancellationToken = default)
    {
        return await dbContext.NotificationTemplates.AsNoTracking()
            .OrderBy(template => template.Key)
            .Select(template => new NotificationTemplateDto(
                template.Id,
                template.Key,
                template.SubjectTemplate,
                template.BodyTemplate,
                template.IsEnabled,
                template.UpdatedAtUtc))
            .ToListAsync(cancellationToken);
    }

    public async Task<NotificationTemplateDto?> UpdateTemplateAsync(
        string key,
        UpdateNotificationTemplateRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.SubjectTemplate) ||
            request.SubjectTemplate.Trim().Length > 300 ||
            request.SubjectTemplate.Contains('\r') ||
            request.SubjectTemplate.Contains('\n') ||
            string.IsNullOrWhiteSpace(request.BodyTemplate) ||
            request.BodyTemplate.Length > 12000 ||
            UnsafeMarkup.IsMatch(request.BodyTemplate))
        {
            throw new ArgumentException("Template subject/body is invalid or contains unsafe markup.");
        }

        var template = await dbContext.NotificationTemplates
            .FirstOrDefaultAsync(current => current.Key == key, cancellationToken);
        if (template is null)
        {
            return null;
        }

        template.SubjectTemplate = request.SubjectTemplate.Trim();
        template.BodyTemplate = request.BodyTemplate;
        template.IsEnabled = request.IsEnabled;
        template.UpdatedAtUtc = DateTimeOffset.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);
        return new NotificationTemplateDto(
            template.Id,
            template.Key,
            template.SubjectTemplate,
            template.BodyTemplate,
            template.IsEnabled,
            template.UpdatedAtUtc);
    }

    public async Task<IReadOnlyList<NotificationDeliveryLogDto>> GetDeliveryLogsAsync(
        int page,
        int pageSize,
        string? status,
        CancellationToken cancellationToken = default)
    {
        if (page < 1 || pageSize is < 1 or > 100)
        {
            throw new ArgumentOutOfRangeException(nameof(page), "Page must be positive and page size must be between 1 and 100.");
        }

        var query = dbContext.NotificationJobs.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(status))
        {
            query = query.Where(job => job.Status == status);
        }

        var jobs = await query
            .Include(job => job.OutboxMessage)
            .OrderByDescending(job => job.CreatedAtUtc)
            .ThenByDescending(job => job.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
        var jobIds = jobs.Select(job => job.Id).ToList();
        var logs = await dbContext.NotificationDeliveryLogs.AsNoTracking()
            .Where(log => jobIds.Contains(log.NotificationJobId))
            .OrderBy(log => log.AttemptNumber)
            .ToListAsync(cancellationToken);
        var logsByJob = logs.GroupBy(log => log.NotificationJobId)
            .ToDictionary(group => group.Key, group => (IReadOnlyList<NotificationDeliveryAttemptDto>)group.Select(log =>
                new NotificationDeliveryAttemptDto(log.AttemptNumber, log.Status, log.Error, log.OccurredAtUtc)).ToList());

        return jobs.Select(job => new NotificationDeliveryLogDto(
            job.Id,
            job.TemplateKey,
            job.Recipient,
            job.Status,
            job.AttemptCount,
            job.CreatedAtUtc,
            job.DeliveredAtUtc,
            job.NextAttemptAtUtc,
            job.LastError,
            logsByJob.GetValueOrDefault(job.Id, []))).ToList();
    }

    public async Task<bool> RetryAsync(Guid jobId, CancellationToken cancellationToken = default)
    {
        var job = await dbContext.NotificationJobs
            .FirstOrDefaultAsync(current => current.Id == jobId, cancellationToken);
        if (job is null)
        {
            return false;
        }

        if (job.Status is not ("Failed" or "Pending"))
        {
            throw new InvalidOperationException("Only failed or pending notifications can be retried.");
        }

        job.Status = "Pending";
        job.AttemptCount = 0;
        job.LastError = null;
        job.NextAttemptAtUtc = DateTimeOffset.UtcNow;
        job.DeliveredAtUtc = null;
        await dbContext.OutboxMessages
            .Where(message => message.Id == job.OutboxMessageId)
            .ExecuteUpdateAsync(setters => setters.SetProperty(message => message.ProcessedAtUtc, (DateTimeOffset?)null), cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }
}
