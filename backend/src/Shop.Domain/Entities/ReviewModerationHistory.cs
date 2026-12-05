namespace Shop.Domain.Entities;

public class ReviewModerationHistory
{
    public Guid Id { get; set; }
    public Guid ReviewId { get; set; }
    public ProductReview? Review { get; set; }
    public Guid? ActorCustomerId { get; set; }
    public bool IsVisible { get; set; }
    public string Reason { get; set; } = string.Empty;
    public DateTimeOffset OccurredAtUtc { get; set; }
}
