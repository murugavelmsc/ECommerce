namespace Shop.Domain.Entities;

public class SupportStatusHistory
{
    public Guid Id { get; set; }
    public Guid SupportTicketId { get; set; }
    public SupportTicket? SupportTicket { get; set; }
    public Guid ActorId { get; set; }
    public string Status { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public bool IsInternal { get; set; }
    public DateTimeOffset OccurredAtUtc { get; set; }
}
