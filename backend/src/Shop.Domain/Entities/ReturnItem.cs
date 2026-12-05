namespace Shop.Domain.Entities;

public class ReturnItem
{
    public Guid Id { get; set; }
    public Guid ReturnRequestId { get; set; }
    public ReturnRequest? ReturnRequest { get; set; }
    public Guid OrderItemId { get; set; }
    public OrderItem? OrderItem { get; set; }
    public int Quantity { get; set; }
    public string? InspectionCondition { get; set; }
    public bool Restock { get; set; }
    public bool RestockApplied { get; set; }
}
