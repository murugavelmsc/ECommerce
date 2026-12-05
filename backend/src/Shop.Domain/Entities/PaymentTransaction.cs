namespace Shop.Domain.Entities;

public class PaymentTransaction
{
    public Guid Id { get; set; }
    public Guid PaymentId { get; set; }
    public Payment? Payment { get; set; }
    public string Type { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string? ProviderReference { get; set; }
    public decimal Amount { get; set; }
    public string Currency { get; set; } = string.Empty;
    public string? FailureCode { get; set; }
    public string? Description { get; set; }
    public DateTimeOffset OccurredAtUtc { get; set; }
}
