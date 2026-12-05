namespace Shop.Domain.Entities;

public class ReturnRequest
{
    public Guid Id { get; set; }
    public Guid OrderId { get; set; }
    public Order? Order { get; set; }
    public Guid CustomerId { get; set; }
    public string Reason { get; set; } = string.Empty;
    public string? EvidenceUrl { get; set; }
    public string Status { get; set; } = "Submitted";
    public string? DecisionNote { get; set; }
    public string? InspectionNote { get; set; }
    public Guid? ReviewedByCustomerId { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
    public DateTimeOffset? ReceivedAtUtc { get; set; }
    public DateTimeOffset? RestockedAtUtc { get; set; }
    public DateTimeOffset? RefundedAtUtc { get; set; }
    public List<ReturnItem> Items { get; set; } = [];
    public List<ReturnStatusHistory> StatusHistory { get; set; } = [];
}
