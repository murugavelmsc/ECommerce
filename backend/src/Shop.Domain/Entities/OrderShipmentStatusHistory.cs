namespace Shop.Domain.Entities;

public class OrderShipmentStatusHistory
{
    public Guid Id { get; set; }
    public Guid ShipmentId { get; set; }
    public OrderShipment? Shipment { get; set; }
    public string Status { get; set; } = "Processing";
    public string Description { get; set; } = string.Empty;
    public string? Location { get; set; }
    public DateTimeOffset OccurredAtUtc { get; set; }
}
