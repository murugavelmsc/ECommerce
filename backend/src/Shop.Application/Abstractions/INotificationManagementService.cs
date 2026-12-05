namespace Shop.Application.Abstractions;

public sealed record NotificationTemplateDto(
    Guid Id,
    string Key,
    string SubjectTemplate,
    string BodyTemplate,
    bool IsEnabled,
    DateTimeOffset UpdatedAtUtc);

public sealed record UpdateNotificationTemplateRequest(
    string SubjectTemplate,
    string BodyTemplate,
    bool IsEnabled);

public sealed record NotificationDeliveryLogDto(
    Guid JobId,
    string TemplateKey,
    string Recipient,
    string JobStatus,
    int AttemptCount,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset? DeliveredAtUtc,
    DateTimeOffset NextAttemptAtUtc,
    string? LastError,
    IReadOnlyList<NotificationDeliveryAttemptDto> Attempts);

public sealed record NotificationDeliveryAttemptDto(
    int AttemptNumber,
    string Status,
    string? Error,
    DateTimeOffset OccurredAtUtc);

public interface INotificationManagementService
{
    Task<IReadOnlyList<NotificationTemplateDto>> GetTemplatesAsync(CancellationToken cancellationToken = default);
    Task<NotificationTemplateDto?> UpdateTemplateAsync(
        string key,
        UpdateNotificationTemplateRequest request,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<NotificationDeliveryLogDto>> GetDeliveryLogsAsync(
        int page,
        int pageSize,
        string? status,
        CancellationToken cancellationToken = default);
    Task<bool> RetryAsync(Guid jobId, CancellationToken cancellationToken = default);
}
