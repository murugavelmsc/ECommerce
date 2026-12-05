namespace Shop.Domain.Entities;

public class NotificationDeliveryLog
{
    public Guid Id { get; set; }
    public Guid NotificationJobId { get; set; }
    public NotificationJob? NotificationJob { get; set; }
    public int AttemptNumber { get; set; }
    public string Status { get; set; } = string.Empty;
    public string? Error { get; set; }
    public DateTimeOffset OccurredAtUtc { get; set; }
}
