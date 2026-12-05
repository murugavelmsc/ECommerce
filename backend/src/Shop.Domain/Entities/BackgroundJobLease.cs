namespace Shop.Domain.Entities;

public class BackgroundJobLease
{
    public string JobName { get; set; } = string.Empty;
    public string OwnerId { get; set; } = string.Empty;
    public DateTimeOffset LockedUntilUtc { get; set; }
}
