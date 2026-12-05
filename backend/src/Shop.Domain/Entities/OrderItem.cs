using System.Text.Json.Serialization;

namespace Shop.Domain.Entities;

public class OrderItem
{
    public Guid Id { get; set; }
    public Guid OrderId { get; set; }
    [JsonIgnore]
    public Order? Order { get; set; }
    public Guid ProductId { get; set; }
    public Guid? ProductVariantId { get; set; }
    public string ProductName { get; set; } = string.Empty;
    public string? VariantName { get; set; }
    public string? VariantSku { get; set; }
    public string Sku { get; set; } = string.Empty;
    public decimal UnitPrice { get; set; }
    public decimal OriginalUnitPrice { get; set; }
    public decimal ProductDiscountAmount { get; set; }
    public decimal PromotionDiscountAmount { get; set; }
    public decimal TaxAmount { get; set; }
    public int Quantity { get; set; }
    public string Currency { get; set; } = "USD";
    public string SellerName { get; set; } = "MarketMate";
    public string SellerContactEmail { get; set; } = string.Empty;
}
