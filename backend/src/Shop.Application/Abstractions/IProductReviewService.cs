using Shop.Domain.Entities;

namespace Shop.Application.Abstractions;

public sealed record ProductReviewRequest(int Rating, string Title, string Comment);

public sealed record ProductReviewDto(
    Guid Id,
    Guid ProductId,
    string ProductName,
    Guid CustomerId,
    string CustomerName,
    int Rating,
    string Title,
    string Comment,
    bool VerifiedPurchase,
    bool IsVisible,
    DateTimeOffset CreatedAtUtc);

public sealed record ProductReviewListDto(
    Guid ProductId,
    double AverageRating,
    int TotalReviews,
    IReadOnlyList<ProductReviewDto> Items);

public interface IProductReviewService
{
    Task<ProductReviewListDto> GetProductReviewsAsync(Guid productId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ProductReviewDto>> GetRecentReviewsAsync(int take, CancellationToken cancellationToken = default);
    Task<ProductReviewDto> AddReviewAsync(Guid productId, Guid customerId, ProductReviewRequest request, CancellationToken cancellationToken = default);
    Task<ProductReviewDto?> UpdateReviewAsync(Guid productId, Guid reviewId, Guid customerId, ProductReviewRequest request, CancellationToken cancellationToken = default);
    Task<bool> DeleteReviewAsync(Guid productId, Guid reviewId, Guid customerId, CancellationToken cancellationToken = default);
    Task<ProductReviewDto?> ModerateReviewAsync(Guid reviewId, bool isVisible, string reason, Guid? actorId, CancellationToken cancellationToken = default);
}
