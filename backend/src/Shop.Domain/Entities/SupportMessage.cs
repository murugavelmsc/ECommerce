namespace Shop.Domain.Entities;

public class SupportMessage
{
    public Guid Id { get; set; }
    public Guid SupportTicketId { get; set; }
    public SupportTicket? SupportTicket { get; set; }
    public Guid AuthorId { get; set; }
    public string AuthorRole { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public bool IsInternal { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
}
