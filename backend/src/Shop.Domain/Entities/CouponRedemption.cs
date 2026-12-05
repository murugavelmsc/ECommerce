namespace Shop.Domain.Entities;

public class CouponRedemption
{
    public Guid Id { get; set; }
    public Guid PromotionId { get; set; }
    public Promotion? Promotion { get; set; }
    public Guid CustomerId { get; set; }
    public Guid OrderId { get; set; }
    public Order? Order { get; set; }
    public decimal DiscountAmount { get; set; }
    public DateTimeOffset RedeemedAtUtc { get; set; }
}
