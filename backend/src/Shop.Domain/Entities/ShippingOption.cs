namespace Shop.Domain.Entities;

public class ShippingOption
{
    public Guid Id { get; set; }
    public string CountryCode { get; set; } = string.Empty;
    public string Currency { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public decimal Fee { get; set; }
    public int EstimatedDeliveryDays { get; set; } = 5;
    public bool IsActive { get; set; } = true;
}
