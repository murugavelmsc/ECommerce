namespace Shop.Domain.Entities;

public class SupportTicket
{
    public Guid Id { get; set; }
    public string TicketNumber { get; set; } = string.Empty;
    public Guid CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public Guid? OrderId { get; set; }
    public Order? Order { get; set; }
    public Guid? AssignedToId { get; set; }
    public string Subject { get; set; } = string.Empty;
    public string Status { get; set; } = "Open";
    public string Priority { get; set; } = "Normal";
    public DateTimeOffset? EscalatedAtUtc { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
    public List<SupportMessage> Messages { get; set; } = [];
    public List<SupportStatusHistory> StatusHistory { get; set; } = [];
}
