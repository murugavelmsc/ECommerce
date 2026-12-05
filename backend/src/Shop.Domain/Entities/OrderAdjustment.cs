namespace Shop.Domain.Entities;

public class OrderAdjustment
{
    public Guid Id { get; set; }
    public Guid OrderId { get; set; }
    public Order? Order { get; set; }
    public string Type { get; set; } = string.Empty;
    public decimal Amount { get; set; }
    public string Currency { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public Guid? CreatedByCustomerId { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
}
