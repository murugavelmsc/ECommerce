namespace Shop.Domain.Entities;

public class Promotion
{
    public Guid Id { get; set; }
    public string Code { get; set; } = string.Empty;
    public string NormalizedCode { get; set; } = string.Empty;
    public string DiscountType { get; set; } = "Percentage";
    public decimal DiscountValue { get; set; }
    public decimal MinimumSubtotal { get; set; }
    public string Currency { get; set; } = "USD";
    public int? MaximumRedemptions { get; set; }
    public int RedemptionCount { get; set; }
    public int MaximumRedemptionsPerCustomer { get; set; } = 1;
    public DateTimeOffset StartsAtUtc { get; set; }
    public DateTimeOffset? EndsAtUtc { get; set; }
    public bool IsActive { get; set; } = true;
}
