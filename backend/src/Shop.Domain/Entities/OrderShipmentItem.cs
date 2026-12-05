namespace Shop.Domain.Entities;

public class OrderShipmentItem
{
    public Guid ShipmentId { get; set; }
    public OrderShipment? Shipment { get; set; }
    public Guid OrderItemId { get; set; }
    public OrderItem? OrderItem { get; set; }
    public int Quantity { get; set; }
}
