using Microsoft.EntityFrameworkCore;
using Shop.Application.Abstractions;
using Shop.Domain.Entities;

namespace Shop.Infrastructure.Persistence;

public sealed class EntityProductReviewService(CommerceDbContext dbContext) : IProductReviewService
{
    public async Task<ProductReviewListDto> GetProductReviewsAsync(
        Guid productId,
        CancellationToken cancellationToken = default)
    {
        var reviews = dbContext.ProductReviews.AsNoTracking().Include(review => review.Product)
            .Where(review => review.ProductId == productId && review.IsVisible && !review.IsDeleted);
        var summary = await reviews.GroupBy(_ => 1)
            .Select(group => new { Average = group.Average(review => (double)review.Rating), Count = group.Count() })
            .FirstOrDefaultAsync(cancellationToken);
        var reviewEntities = await reviews.OrderByDescending(review => review.CreatedAtUtc)
            .Take(100)
            .ToListAsync(cancellationToken);
        var items = reviewEntities.Select(Map).ToList();
        return new ProductReviewListDto(productId, summary?.Average ?? 0, summary?.Count ?? 0, items);
    }

    public async Task<IReadOnlyList<ProductReviewDto>> GetRecentReviewsAsync(
        int take,
        CancellationToken cancellationToken = default)
    {
        var reviews = await dbContext.ProductReviews.AsNoTracking()
            .Include(review => review.Product)
            .Where(review => !review.IsDeleted)
            .OrderByDescending(review => review.CreatedAtUtc)
            .Take(take)
            .ToListAsync(cancellationToken);
        return reviews.Select(Map).ToList();
    }

    public async Task<ProductReviewDto> AddReviewAsync(
        Guid productId,
        Guid customerId,
        ProductReviewRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request.Rating is < 1 or > 5)
        {
            throw new ArgumentOutOfRangeException(nameof(request), "Rating must be between 1 and 5.");
        }

        if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Trim().Length > 120)
        {
            throw new ArgumentException("Review title is required and must be 120 characters or fewer.", nameof(request));
        }

        if (string.IsNullOrWhiteSpace(request.Comment) || request.Comment.Trim().Length > 2000)
        {
            throw new ArgumentException("Review comment is required and must be 2000 characters or fewer.", nameof(request));
        }

        var product = await dbContext.Products.AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == productId && item.IsActive, cancellationToken)
            ?? throw new KeyNotFoundException("Product not found.");
        var customer = await dbContext.Customers.AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == customerId, cancellationToken)
            ?? throw new KeyNotFoundException("Customer not found.");
        var hasDeliveredOrder = await dbContext.Orders
            .Where(order => order.CustomerId == customerId && order.Status == "Delivered")
            .AnyAsync(order => order.Items.Any(item => item.ProductId == productId), cancellationToken);
        if (!hasDeliveredOrder)
        {
            throw new UnauthorizedAccessException("A delivered purchase is required before reviewing this product.");
        }

        var alreadyReviewed = await dbContext.ProductReviews.AnyAsync(
            review => review.ProductId == productId && review.CustomerId == customerId,
            cancellationToken);
        if (alreadyReviewed)
        {
            throw new InvalidOperationException("You have already reviewed this product.");
        }

        var review = new ProductReview
        {
            Id = Guid.NewGuid(),
            ProductId = productId,
            CustomerId = customerId,
            CustomerName = $"{customer.FirstName} {customer.LastName}".Trim(),
            Rating = request.Rating,
            Title = request.Title.Trim(),
            Comment = request.Comment.Trim(),
            IsVisible = false,
            IsVerifiedPurchase = hasDeliveredOrder,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };
        dbContext.ProductReviews.Add(review);
        await dbContext.SaveChangesAsync(cancellationToken);
        review.Product = product;
        return Map(review);
    }

    public async Task<ProductReviewDto?> UpdateReviewAsync(
        Guid productId,
        Guid reviewId,
        Guid customerId,
        ProductReviewRequest request,
        CancellationToken cancellationToken = default)
    {
        ValidateRequest(request);
        var review = await dbContext.ProductReviews.Include(item => item.Product)
            .FirstOrDefaultAsync(item => item.Id == reviewId && item.ProductId == productId && !item.IsDeleted, cancellationToken);
        if (review is null)
        {
            return null;
        }

        if (review.CustomerId != customerId)
        {
            throw new UnauthorizedAccessException("You can only edit your own review.");
        }

        review.Rating = request.Rating;
        review.Title = request.Title.Trim();
        review.Comment = request.Comment.Trim();
        await dbContext.SaveChangesAsync(cancellationToken);
        return Map(review);
    }

    public async Task<bool> DeleteReviewAsync(
        Guid productId,
        Guid reviewId,
        Guid customerId,
        CancellationToken cancellationToken = default)
    {
        var review = await dbContext.ProductReviews
            .FirstOrDefaultAsync(item => item.Id == reviewId && item.ProductId == productId && !item.IsDeleted, cancellationToken);
        if (review is null)
        {
            return false;
        }

        if (review.CustomerId != customerId)
        {
            throw new UnauthorizedAccessException("You can only delete your own review.");
        }

        review.IsDeleted = true;
        review.IsVisible = false;
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<ProductReviewDto?> ModerateReviewAsync(
        Guid reviewId,
        bool isVisible,
        string reason,
        Guid? actorId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(reason) || reason.Trim().Length > 500)
        {
            throw new ArgumentException("A moderation reason of at most 500 characters is required.", nameof(reason));
        }

        var review = await dbContext.ProductReviews.Include(item => item.Product)
            .FirstOrDefaultAsync(item => item.Id == reviewId && !item.IsDeleted, cancellationToken);
        if (review is null)
        {
            return null;
        }

        review.IsVisible = isVisible;
        dbContext.ReviewModerationHistory.Add(new ReviewModerationHistory
        {
            Id = Guid.NewGuid(),
            ReviewId = review.Id,
            ActorCustomerId = actorId,
            IsVisible = isVisible,
            Reason = reason.Trim(),
            OccurredAtUtc = DateTimeOffset.UtcNow
        });
        await dbContext.SaveChangesAsync(cancellationToken);
        return Map(review);
    }

    private static void ValidateRequest(ProductReviewRequest request)
    {
        if (request.Rating is < 1 or > 5)
        {
            throw new ArgumentOutOfRangeException(nameof(request), "Rating must be between 1 and 5.");
        }

        if (string.IsNullOrWhiteSpace(request.Title) || request.Title.Trim().Length > 120)
        {
            throw new ArgumentException("Review title is required and must be 120 characters or fewer.", nameof(request));
        }

        if (string.IsNullOrWhiteSpace(request.Comment) || request.Comment.Trim().Length > 2000)
        {
            throw new ArgumentException("Review comment is required and must be 2000 characters or fewer.", nameof(request));
        }
    }

    private static ProductReviewDto Map(ProductReview review)
    {
        return new ProductReviewDto(
            review.Id,
            review.ProductId,
            review.Product?.Name ?? string.Empty,
            review.CustomerId,
            review.CustomerName,
            review.Rating,
            review.Title,
            review.Comment,
            review.IsVerifiedPurchase,
            review.IsVisible,
            review.CreatedAtUtc);
    }
}
