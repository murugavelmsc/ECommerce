using System.Text.Json.Serialization;

namespace Shop.Domain.Entities;

public class Category
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public string? Description { get; set; }
    public bool IsActive { get; set; } = true;
    [JsonIgnore]
    public List<Product> Products { get; set; } = new();
}
