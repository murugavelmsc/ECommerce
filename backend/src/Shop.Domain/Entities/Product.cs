using System.Text.Json.Serialization;

namespace Shop.Domain.Entities;

public class Product
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Brand { get; set; } = "Unbranded";
    public string SellerName { get; set; } = "MarketMate";
    public string SellerContactEmail { get; set; } = string.Empty;
    public int EstimatedDeliveryDays { get; set; } = 5;
    public string Slug { get; set; } = string.Empty;
    public string Sku { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public decimal Price { get; set; }
    public decimal DiscountPercentage { get; set; }
    public decimal EffectivePrice => Math.Round(Price * (1 - DiscountPercentage / 100), 2);
    public string? CardOffer { get; set; }
    public string Currency { get; set; } = "USD";
    public string ImageUrl { get; set; } = string.Empty;
    public bool IsFeatured { get; set; }
    public bool IsActive { get; set; } = true;
    public string PublicationStatus { get; set; } = "Draft";
    public string? SeoTitle { get; set; }
    public string? SeoDescription { get; set; }
    public DateTimeOffset? PublishedAtUtc { get; set; }
    public DateTimeOffset? ArchivedAtUtc { get; set; }
    public Guid CategoryId { get; set; }
    [JsonIgnore]
    public Category? Category { get; set; }
    public int StockQuantity { get; set; }
    public List<ProductVariant> Variants { get; set; } = [];
    public List<ProductImage> Images { get; set; } = [];
    public string StockStatus => (Variants.Count > 0 ? Variants.Where(variant => variant.IsActive).Sum(variant => variant.StockQuantity) : StockQuantity) > 0 ? "in-stock" : "out-of-stock";
    public double AverageRating { get; set; }
    public int ReviewCount { get; set; }
}
