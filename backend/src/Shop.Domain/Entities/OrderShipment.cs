namespace Shop.Domain.Entities;

public class OrderShipment
{
    public Guid Id { get; set; }
    public Guid OrderId { get; set; }
    public Order? Order { get; set; }
    public string SellerName { get; set; } = "MarketMate";
    public string SellerContactEmail { get; set; } = string.Empty;
    public string Status { get; set; } = "Processing";
    public string? CarrierName { get; set; }
    public string? TrackingNumber { get; set; }
    public string? TrackingUrl { get; set; }
    public string? LabelUrl { get; set; }
    public DateTimeOffset? EstimatedDeliveryAtUtc { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public List<OrderShipmentItem> Items { get; set; } = new();
    public List<OrderShipmentStatusHistory> StatusHistory { get; set; } = new();
}
