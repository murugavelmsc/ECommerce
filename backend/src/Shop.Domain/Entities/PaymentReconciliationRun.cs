namespace Shop.Domain.Entities;

public class PaymentReconciliationRun
{
    public Guid Id { get; set; }
    public string Provider { get; set; } = string.Empty;
    public string Status { get; set; } = "Running";
    public int PaymentsChecked { get; set; }
    public int PaymentsUpdated { get; set; }
    public int MismatchesFound { get; set; }
    public string? Summary { get; set; }
    public DateTimeOffset StartedAtUtc { get; set; }
    public DateTimeOffset? CompletedAtUtc { get; set; }
}
