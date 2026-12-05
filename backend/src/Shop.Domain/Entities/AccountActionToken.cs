namespace Shop.Domain.Entities;

public class AccountActionToken
{
    public string TokenHash { get; set; } = string.Empty;
    public Guid CustomerId { get; set; }
    public string Purpose { get; set; } = string.Empty;
    public string? TargetEmail { get; set; }
    public DateTimeOffset ExpiresAtUtc { get; set; }
    public DateTimeOffset? ConsumedAtUtc { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; }
}
