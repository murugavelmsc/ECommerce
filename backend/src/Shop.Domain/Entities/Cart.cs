namespace Shop.Domain.Entities;

public class Cart
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public Guid CustomerId { get; set; }
    public List<CartItem> Items { get; set; } = new();
    public string Currency { get; set; } = "USD";
    public decimal TotalAmount => Items.Sum(item => item.UnitPrice * item.Quantity);
    public DateTimeOffset UpdatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}
