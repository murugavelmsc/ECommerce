namespace Shop.Domain.Entities;

public class TaxRule
{
    public Guid Id { get; set; }
    public string CountryCode { get; set; } = string.Empty;
    public string Currency { get; set; } = string.Empty;
    public decimal TaxRatePercentage { get; set; }
    public decimal ShippingFee { get; set; }
    public bool IsActive { get; set; } = true;
}
