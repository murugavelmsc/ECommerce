namespace Shop.Domain.Entities;

public class Payment
{
    public Guid Id { get; set; }
    public Guid OrderId { get; set; }
    public Order? Order { get; set; }
    public string Provider { get; set; } = "Razorpay";
    public string Status { get; set; } = "Pending";
    public decimal Amount { get; set; }
    public decimal RefundedAmount { get; set; }
    public string Currency { get; set; } = string.Empty;
    public string ProviderReference { get; set; } = string.Empty;
    public string? ProviderPaymentLinkId { get; set; }
    public string? ProviderPaymentId { get; set; }
    public string? CheckoutUrl { get; set; }
    public string? FailureCode { get; set; }
    public string? FailureDescription { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
    public DateTimeOffset? CapturedAtUtc { get; set; }
    public List<PaymentTransaction> Transactions { get; set; } = [];
    public List<PaymentRefund> Refunds { get; set; } = [];
}
