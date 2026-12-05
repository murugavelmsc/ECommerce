namespace Shop.Domain.Entities;

public class NotificationJob
{
    public Guid Id { get; set; }
    public Guid OutboxMessageId { get; set; }
    public OutboxMessage? OutboxMessage { get; set; }
    public string TemplateKey { get; set; } = string.Empty;
    public string Recipient { get; set; } = string.Empty;
    public string DataJson { get; set; } = string.Empty;
    public string Status { get; set; } = "Pending";
    public int AttemptCount { get; set; }
    public DateTimeOffset NextAttemptAtUtc { get; set; }
    public DateTimeOffset? LockedUntilUtc { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset? DeliveredAtUtc { get; set; }
    public string? LastError { get; set; }
}
