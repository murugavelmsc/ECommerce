namespace Shop.Domain.Entities;

public class ContentPage
{
    public Guid Id { get; set; }
    public string Slug { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Summary { get; set; } = string.Empty;
    public string BlocksJson { get; set; } = "[]";
    public string Status { get; set; } = "Draft";
    public int CurrentVersion { get; set; } = 1;
    public DateTimeOffset? ScheduledAtUtc { get; set; }
    public DateTimeOffset? PublishedAtUtc { get; set; }
    public Guid CreatedById { get; set; }
    public Guid UpdatedById { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
    public DateTimeOffset UpdatedAtUtc { get; set; }
    public List<ContentPublicationHistory> History { get; set; } = [];
}
