namespace Shop.Domain.Entities;

public class ContentPublicationHistory
{
    public Guid Id { get; set; }
    public Guid ContentPageId { get; set; }
    public ContentPage? ContentPage { get; set; }
    public int Version { get; set; }
    public string SnapshotJson { get; set; } = string.Empty;
    public Guid ActorId { get; set; }
    public string ChangeReason { get; set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; set; }
}
