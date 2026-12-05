namespace Shop.Application.Abstractions;

public sealed record WishlistProductDto(
    Guid ProductId,
    string Name,
    string Slug,
    decimal Price,
    decimal EffectivePrice,
    decimal DiscountPercentage,
    string Currency,
    string ImageUrl,
    string StockStatus,
    bool IsAvailable,
    double AverageRating,
    int ReviewCount,
    IReadOnlyList<WishlistVariantDto> Variants);

public sealed record WishlistVariantDto(
    Guid Id,
    string Name,
    decimal? Price,
    decimal? DiscountPercentage,
    int StockQuantity,
    bool IsActive);

public sealed record WishlistMergeResult(
    IReadOnlyList<WishlistProductDto> Items,
    IReadOnlyList<Guid> UnavailableProductIds);

public interface IWishlistService
{
    Task<IReadOnlyList<WishlistProductDto>> GetAsync(
        Guid customerId,
        CancellationToken cancellationToken = default);
    Task<IReadOnlyList<WishlistProductDto>> AddAsync(
        Guid customerId,
        Guid productId,
        CancellationToken cancellationToken = default);
    Task<bool> RemoveAsync(
        Guid customerId,
        Guid productId,
        CancellationToken cancellationToken = default);
    Task<WishlistMergeResult> MergeAsync(
        Guid customerId,
        IReadOnlyCollection<Guid> productIds,
        CancellationToken cancellationToken = default);
}
