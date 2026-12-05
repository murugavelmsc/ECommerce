namespace Shop.Domain.Entities;

public class Order
{
    public Guid Id { get; set; }
    public string OrderNumber { get; set; } = string.Empty;
    public Guid CustomerId { get; set; }
    public string Email { get; set; } = string.Empty;
    public string ShippingAddress { get; set; } = string.Empty;
    public string Status { get; set; } = "PendingPayment";
    public decimal TotalAmount { get; set; }
    public decimal SubtotalAmount { get; set; }
    public decimal PromotionDiscountAmount { get; set; }
    public decimal ShippingAmount { get; set; }
    public decimal TaxRatePercentage { get; set; }
    public decimal TaxAmount { get; set; }
    public decimal AdjustmentAmount { get; set; }
    public string? CouponCode { get; set; }
    public Guid? ShippingOptionId { get; set; }
    public string ShippingMethod { get; set; } = "Standard";
    public string? IdempotencyKey { get; set; }
    public string? RequestFingerprint { get; set; }
    public DateTimeOffset? TermsAcceptedAtUtc { get; set; }
    public string Currency { get; set; } = "USD";
    public string PaymentMethod { get; set; } = "Razorpay";
    public string PaymentProvider { get; set; } = "Razorpay";
    public string? ShippingRecipientName { get; set; }
    public string? ShippingPhone { get; set; }
    public string? DestinationCountryCode { get; set; }
    public string DestinationCurrencyPreference { get; set; } = "USD";
    public DateTimeOffset? EstimatedDeliveryAtUtc { get; set; }
    public string? CarrierName { get; set; }
    public string? TrackingNumber { get; set; }
    public string? TrackingUrl { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public List<OrderItem> Items { get; set; } = new();
    public List<OrderStatusHistory> StatusHistory { get; set; } = new();
    public List<OrderShipment> Shipments { get; set; } = new();
    public List<Payment> Payments { get; set; } = new();
    public List<OrderAdjustment> Adjustments { get; set; } = new();
}
