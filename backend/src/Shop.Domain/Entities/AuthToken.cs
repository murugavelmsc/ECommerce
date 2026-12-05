using System.Text.Json.Serialization;

namespace Shop.Domain.Entities;

public class AuthToken
{
    public string TokenHash { get; set; } = string.Empty;
    public Guid CustomerId { get; set; }
    [JsonIgnore]
    public Customer? Customer { get; set; }
    public DateTimeOffset ExpiresAtUtc { get; set; }
}
