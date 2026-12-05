namespace Shop.Domain.Entities;

public class ReturnStatusHistory
{
    public Guid Id { get; set; }
    public Guid ReturnRequestId { get; set; }
    public ReturnRequest? ReturnRequest { get; set; }
    public string Status { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public Guid? ActorCustomerId { get; set; }
    public DateTimeOffset OccurredAtUtc { get; set; }
}
