namespace Shop.Domain.Entities;

public class StockMovement
{
    public Guid Id { get; set; }
    public Guid ProductId { get; set; }
    public Guid? ProductVariantId { get; set; }
    public int QuantityDelta { get; set; }
    public string Type { get; set; } = string.Empty;
    public string Reason { get; set; } = string.Empty;
    public Guid? ReferenceId { get; set; }
    public Guid? CreatedByCustomerId { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
}
