namespace Shop.Domain.Entities;

public class ShipmentWebhookEvent
{
    public Guid Id { get; set; }
    public string Provider { get; set; } = string.Empty;
    public string ProviderEventId { get; set; } = string.Empty;
    public string TrackingNumber { get; set; } = string.Empty;
    public string EventType { get; set; } = string.Empty;
    public bool SignatureVerified { get; set; }
    public DateTimeOffset ReceivedAtUtc { get; set; }
    public DateTimeOffset? ProcessedAtUtc { get; set; }
    public string? ProcessingError { get; set; }
}
