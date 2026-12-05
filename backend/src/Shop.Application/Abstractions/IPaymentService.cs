namespace Shop.Application.Abstractions;

public sealed record PaymentDto(
    Guid PaymentId,
    Guid OrderId,
    string Provider,
    string Status,
    decimal Amount,
    decimal RefundedAmount,
    string Currency,
    string? ProviderPaymentLinkId,
    string? ProviderPaymentId,
    string? CheckoutUrl,
    string? FailureCode,
    string? FailureDescription,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    IReadOnlyList<PaymentTransactionDto> Transactions,
    IReadOnlyList<PaymentRefundDto> Refunds);

public sealed record PaymentTransactionDto(
    Guid Id,
    string Type,
    string Status,
    string? ProviderReference,
    decimal Amount,
    string Currency,
    string? FailureCode,
    string? Description,
    DateTimeOffset OccurredAtUtc);

public sealed record PaymentRefundDto(
    Guid RefundId,
    string? ProviderRefundId,
    decimal Amount,
    string Currency,
    string Status,
    string Reason,
    DateTimeOffset CreatedAtUtc);

public sealed record InitiatePaymentRequest(Guid OrderId, Guid CustomerId);

public sealed record RefundPaymentRequest(decimal Amount, string Reason);

public sealed record PaymentWebhookResult(bool Duplicate, bool Processed);

public sealed record PaymentReconciliationDto(
    Guid RunId,
    string Status,
    int PaymentsChecked,
    int PaymentsUpdated,
    int MismatchesFound,
    string? Summary,
    DateTimeOffset StartedAtUtc,
    DateTimeOffset? CompletedAtUtc);

public sealed record RefundOutcome(
    PaymentDto Payment,
    bool RequiresReview);

public interface IPaymentService
{
    Task<PaymentDto> InitiateAsync(
        Guid orderId,
        Guid customerId,
        CancellationToken cancellationToken = default);

    Task<PaymentDto?> GetAsync(
        Guid paymentId,
        Guid? customerId,
        CancellationToken cancellationToken = default);

    Task<PaymentDto> ConfirmCallbackAsync(
        string paymentLinkId,
        string referenceId,
        string paymentLinkStatus,
        string providerPaymentId,
        string signature,
        CancellationToken cancellationToken = default);

    Task<PaymentWebhookResult> ProcessWebhookAsync(
        string provider,
        string eventId,
        string signature,
        string payload,
        CancellationToken cancellationToken = default);

    Task<RefundOutcome> RefundAsync(
        Guid paymentId,
        decimal amount,
        string reason,
        Guid? requestedByCustomerId,
        CancellationToken cancellationToken = default,
        Guid? returnRequestId = null);

    Task<IReadOnlyList<PaymentDto>> GetRecentPaymentsAsync(CancellationToken cancellationToken = default);

    Task<PaymentReconciliationDto> ReconcileAsync(CancellationToken cancellationToken = default);
}
