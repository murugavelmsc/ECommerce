namespace Shop.Domain.Entities;

public class PaymentRefund
{
    public Guid Id { get; set; }
    public Guid PaymentId { get; set; }
    public Payment? Payment { get; set; }
    public Guid? ReturnRequestId { get; set; }
    public ReturnRequest? ReturnRequest { get; set; }
    public string? ProviderRefundId { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; } = string.Empty;
    public string Status { get; set; } = "Pending";
    public string Reason { get; set; } = string.Empty;
    public Guid? RequestedByCustomerId { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
}
