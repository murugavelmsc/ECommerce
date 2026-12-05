using Microsoft.EntityFrameworkCore;
using Shop.Application.Abstractions;
using Shop.Domain.Entities;

namespace Shop.Infrastructure.Persistence;

public sealed class EntityWishlistService(CommerceDbContext dbContext) : IWishlistService
{
    public async Task<IReadOnlyList<WishlistProductDto>> GetAsync(
        Guid customerId,
        CancellationToken cancellationToken = default)
    {
        var items = await dbContext.WishlistItems.AsNoTracking()
            .Include(item => item.Product)
                .ThenInclude(product => product!.Category)
            .Include(item => item.Product)
                .ThenInclude(product => product!.Variants)
            .Where(item => item.CustomerId == customerId)
            .OrderByDescending(item => item.CreatedAtUtc)
            .ToListAsync(cancellationToken);
        return items
            .Where(item => item.Product is not null)
            .Select(item => Map(item.Product!))
            .ToList();
    }

    public async Task<IReadOnlyList<WishlistProductDto>> AddAsync(
        Guid customerId,
        Guid productId,
        CancellationToken cancellationToken = default)
    {
        if (productId == Guid.Empty)
        {
            throw new ArgumentException("Product id is required.", nameof(productId));
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.Serializable,
            cancellationToken);
        var product = await dbContext.Products
            .Include(current => current.Category)
            .FirstOrDefaultAsync(
                current => current.Id == productId &&
                           current.IsActive &&
                           current.PublicationStatus == "Published" &&
                           current.Category != null &&
                           current.Category.IsActive,
                cancellationToken);
        if (product is null)
        {
            throw new KeyNotFoundException("This product is no longer available.");
        }

        var exists = await dbContext.WishlistItems.AnyAsync(
            item => item.CustomerId == customerId && item.ProductId == productId,
            cancellationToken);
        if (!exists)
        {
            dbContext.WishlistItems.Add(new WishlistItem
            {
                Id = Guid.NewGuid(),
                CustomerId = customerId,
                ProductId = productId,
                CreatedAtUtc = DateTimeOffset.UtcNow
            });
            await dbContext.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        return await GetAsync(customerId, cancellationToken);
    }

    public async Task<bool> RemoveAsync(
        Guid customerId,
        Guid productId,
        CancellationToken cancellationToken = default)
    {
        var item = await dbContext.WishlistItems.FirstOrDefaultAsync(
            current => current.CustomerId == customerId && current.ProductId == productId,
            cancellationToken);
        if (item is null)
        {
            return false;
        }

        dbContext.WishlistItems.Remove(item);
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<WishlistMergeResult> MergeAsync(
        Guid customerId,
        IReadOnlyCollection<Guid> productIds,
        CancellationToken cancellationToken = default)
    {
        var requestedIds = productIds.Where(id => id != Guid.Empty).Distinct().ToList();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.Serializable,
            cancellationToken);
        var availableIds = await dbContext.Products.AsNoTracking()
            .Where(product => requestedIds.Contains(product.Id) &&
                              product.IsActive &&
                              product.PublicationStatus == "Published" &&
                              product.Category != null &&
                              product.Category.IsActive)
            .Select(product => product.Id)
            .ToListAsync(cancellationToken);
        var existingIds = await dbContext.WishlistItems
            .Where(item => item.CustomerId == customerId && availableIds.Contains(item.ProductId))
            .Select(item => item.ProductId)
            .ToListAsync(cancellationToken);
        var newItems = availableIds.Except(existingIds).Select(productId => new WishlistItem
        {
            Id = Guid.NewGuid(),
            CustomerId = customerId,
            ProductId = productId,
            CreatedAtUtc = DateTimeOffset.UtcNow
        });
        dbContext.WishlistItems.AddRange(newItems);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        var unavailableIds = requestedIds.Except(availableIds).ToList();
        return new WishlistMergeResult(await GetAsync(customerId, cancellationToken), unavailableIds);
    }

    private static WishlistProductDto Map(Product product)
    {
        var hasActiveVariants = product.Variants.Any(variant => variant.IsActive);
        var isAvailable = product.IsActive &&
                          product.PublicationStatus == "Published" &&
                          product.Category?.IsActive == true;
        var inStock = hasActiveVariants
            ? product.Variants.Any(variant => variant.IsActive && variant.StockQuantity > 0)
            : product.StockQuantity > 0;

        return new WishlistProductDto(
            product.Id,
            product.Name,
            product.Slug,
            product.Price,
            product.EffectivePrice,
            product.DiscountPercentage,
            product.Currency,
            product.ImageUrl,
            inStock ? "in-stock" : "out-of-stock",
            isAvailable,
            product.AverageRating,
            product.ReviewCount,
            product.Variants
                .Where(variant => variant.IsActive)
                .Select(variant => new WishlistVariantDto(
                    variant.Id,
                    variant.Name,
                    variant.Price,
                    variant.DiscountPercentage,
                    variant.StockQuantity,
                    variant.IsActive))
                .ToList());
    }
}
