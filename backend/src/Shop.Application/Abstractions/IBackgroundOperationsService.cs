namespace Shop.Application.Abstractions;

/// <summary>Summarizes durable background work and the latest payment reconciliation.</summary>
public sealed record BackgroundJobOperationsStatus(
    int PendingNotifications,
    int ProcessingNotifications,
    int FailedNotifications,
    int UnprocessedOutboxMessages,
    bool PaymentReconciliationScheduled,
    int PaymentReconciliationIntervalMinutes,
    DateTimeOffset? LastPaymentReconciliationAtUtc,
    string? LastPaymentReconciliationStatus,
    int? LastPaymentReconciliationMismatches);

public interface IBackgroundOperationsService
{
    Task<BackgroundJobOperationsStatus> GetStatusAsync(CancellationToken cancellationToken = default);
}
