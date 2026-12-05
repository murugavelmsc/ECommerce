using Microsoft.EntityFrameworkCore;
using Shop.Application.Abstractions;
using Shop.Domain.Entities;

namespace Shop.Infrastructure.Persistence;

public sealed class EntityProductRepository(CommerceDbContext dbContext) : IProductRepository
{
    public async Task<IReadOnlyList<Product>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        return await dbContext.Products.AsNoTracking()
            .Include(product => product.Variants)
            .Include(product => product.Images.OrderBy(image => image.SortOrder))
            .Where(product => product.IsActive &&
                product.PublicationStatus == "Published" &&
                product.Category != null &&
                product.Category.IsActive)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Product>> GetAllForAdministrationAsync(
        CancellationToken cancellationToken = default)
    {
        return await dbContext.Products.AsNoTracking()
            .Include(product => product.Variants)
            .Include(product => product.Images.OrderBy(image => image.SortOrder))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Product>> GetFeaturedProductsAsync(CancellationToken cancellationToken = default)
    {
        return await dbContext.Products.AsNoTracking()
            .Include(product => product.Variants)
            .Include(product => product.Images.OrderBy(image => image.SortOrder))
            .Where(product => product.IsActive &&
                product.PublicationStatus == "Published" &&
                product.IsFeatured &&
                product.Category != null &&
                product.Category.IsActive)
            .OrderBy(product => product.Name)
            .ToListAsync(cancellationToken);
    }

    public Task<Product?> GetByIdAsync(Guid productId, CancellationToken cancellationToken = default)
    {
        return dbContext.Products
            .Include(product => product.Variants)
            .Include(product => product.Images.OrderBy(image => image.SortOrder))
            .FirstOrDefaultAsync(
            product => product.Id == productId &&
                product.IsActive &&
                product.PublicationStatus == "Published" &&
                product.Category != null &&
                product.Category.IsActive,
            cancellationToken);
    }

    public Task<Product?> GetBySlugAsync(string slug, CancellationToken cancellationToken = default)
    {
        return dbContext.Products.AsNoTracking()
            .Include(product => product.Variants)
            .Include(product => product.Images.OrderBy(image => image.SortOrder))
            .FirstOrDefaultAsync(
                product => product.Slug == slug &&
                    product.IsActive &&
                product.PublicationStatus == "Published" &&
                    product.Category != null &&
                    product.Category.IsActive,
                cancellationToken);
    }

    public async Task<IReadOnlyList<Product>> SearchAsync(
        string search,
        int skip,
        int take,
        string? sortBy = null,
        decimal? minPrice = null,
        decimal? maxPrice = null,
        string? brand = null,
        decimal? minDiscount = null,
        int? minRating = null,
        Guid? categoryId = null,
        bool inStockOnly = false,
        CancellationToken cancellationToken = default)
    {
        var query = dbContext.Products.AsNoTracking()
            .Include(product => product.Category)
            .Include(product => product.Variants)
            .Include(product => product.Images.OrderBy(image => image.SortOrder))
            .Where(product => product.IsActive && product.PublicationStatus == "Published" && product.Category != null && product.Category.IsActive);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim();
            query = query.Where(product =>
                product.Name.Contains(term) ||
                product.Brand.Contains(term) ||
                product.Description.Contains(term) ||
                product.Category!.Name.Contains(term));
        }

        if (minPrice.HasValue)
        {
            query = query.Where(product =>
                Math.Round(product.Price * (1 - product.DiscountPercentage / 100), 2) >= minPrice.Value);
        }

        if (maxPrice.HasValue)
        {
            query = query.Where(product =>
                Math.Round(product.Price * (1 - product.DiscountPercentage / 100), 2) <= maxPrice.Value);
        }

        if (!string.IsNullOrWhiteSpace(brand))
        {
            query = query.Where(product => product.Brand == brand);
        }

        if (minDiscount.HasValue)
        {
            query = query.Where(product => product.DiscountPercentage >= minDiscount.Value);
        }

        if (minRating.HasValue)
        {
            query = query.Where(product => dbContext.ProductReviews
                .Where(review => review.ProductId == product.Id && review.IsVisible)
                .Average(review => (double?)review.Rating) >= minRating.Value);
        }

        if (categoryId.HasValue)
        {
            query = query.Where(product => product.CategoryId == categoryId.Value);
        }

        if (inStockOnly)
        {
            query = query.Where(product =>
                product.Variants.Any(variant => variant.IsActive && variant.StockQuantity > 0) ||
                (!product.Variants.Any(variant => variant.IsActive) && product.StockQuantity > 0));
        }

        query = sortBy?.Trim() switch
        {
            "price_asc" => query.OrderBy(product => Math.Round(product.Price * (1 - product.DiscountPercentage / 100), 2)),
            "price_desc" => query.OrderByDescending(product => Math.Round(product.Price * (1 - product.DiscountPercentage / 100), 2)),
            "name_asc" => query.OrderBy(product => product.Name),
            "name_desc" => query.OrderByDescending(product => product.Name),
            _ => query.OrderByDescending(product => product.IsFeatured).ThenBy(product => product.Name)
        };

        var products = await query.Skip(skip).Take(take).ToListAsync(cancellationToken);
        if (products.Count == 0)
        {
            return products;
        }

        var productIds = products.Select(product => product.Id).ToList();
        var ratingRows = await dbContext.ProductReviews.AsNoTracking()
            .Where(review => review.IsVisible && productIds.Contains(review.ProductId))
            .GroupBy(review => review.ProductId)
            .Select(group => new
            {
                ProductId = group.Key,
                AverageRating = group.Average(review => (double)review.Rating),
                ReviewCount = group.Count()
            })
            .ToListAsync(cancellationToken);
        var ratings = ratingRows.ToDictionary(row => row.ProductId);
        foreach (var product in products)
        {
            if (ratings.TryGetValue(product.Id, out var rating))
            {
                product.AverageRating = rating.AverageRating;
                product.ReviewCount = rating.ReviewCount;
            }
        }

        return products;
    }

    public async Task<IReadOnlyList<string>> GetBrandsAsync(CancellationToken cancellationToken = default)
    {
        return await dbContext.Products.AsNoTracking()
            .Where(product => product.IsActive && product.PublicationStatus == "Published" && product.Category != null && product.Category.IsActive)
            .Select(product => product.Brand)
            .Where(brand => brand != string.Empty)
            .Distinct()
            .OrderBy(brand => brand)
            .ToListAsync(cancellationToken);
    }

    public async Task<Product> AddAsync(Product product, CancellationToken cancellationToken = default)
    {
        if (product.Id == Guid.Empty)
        {
            product.Id = Guid.NewGuid();
        }

        product.Slug = NormalizeSlug(product.Slug, product.Name);
        product.Brand = string.IsNullOrWhiteSpace(product.Brand) ? "Unbranded" : product.Brand.Trim();
        product.Currency = string.IsNullOrWhiteSpace(product.Currency)
            ? "USD"
            : product.Currency.Trim().ToUpperInvariant();
        product.IsActive = product.PublicationStatus == "Published";
        product.PublishedAtUtc = product.IsActive ? DateTimeOffset.UtcNow : null;
        product.ArchivedAtUtc = product.PublicationStatus == "Archived" ? DateTimeOffset.UtcNow : null;
        NormalizeVariants(product);
        if (product.Variants.Count > 0)
        {
            product.StockQuantity = product.Variants.Where(variant => variant.IsActive).Sum(variant => variant.StockQuantity);
        }
        dbContext.Products.Add(product);
        await dbContext.SaveChangesAsync(cancellationToken);
        return product;
    }

    public async Task<Product> UpdateAsync(Product product, CancellationToken cancellationToken = default)
    {
        var existing = await dbContext.Products
            .Include(current => current.Variants)
            .FirstOrDefaultAsync(current => current.Id == product.Id, cancellationToken);
        if (existing is null)
        {
            throw new InvalidOperationException("Product not found.");
        }

        existing.Name = product.Name;
        existing.Brand = string.IsNullOrWhiteSpace(product.Brand) ? "Unbranded" : product.Brand.Trim();
        existing.Slug = NormalizeSlug(product.Slug, product.Name);
        existing.Sku = product.Sku;
        existing.Description = product.Description;
        existing.Price = product.Price;
        existing.DiscountPercentage = product.DiscountPercentage;
        existing.CardOffer = product.CardOffer;
        existing.Currency = product.Currency.Trim().ToUpperInvariant();
        existing.ImageUrl = product.ImageUrl;
        existing.IsFeatured = product.IsFeatured;
        existing.PublicationStatus = product.PublicationStatus;
        existing.IsActive = product.PublicationStatus == "Published";
        existing.SeoTitle = product.SeoTitle;
        existing.SeoDescription = product.SeoDescription;
        existing.PublishedAtUtc = product.PublicationStatus == "Published"
            ? existing.PublishedAtUtc ?? DateTimeOffset.UtcNow
            : null;
        existing.ArchivedAtUtc = product.PublicationStatus == "Archived"
            ? existing.ArchivedAtUtc ?? DateTimeOffset.UtcNow
            : null;
        existing.CategoryId = product.CategoryId;
        existing.StockQuantity = product.StockQuantity;
        var incomingIds = product.Variants
            .Where(variant => variant.Id != Guid.Empty)
            .Select(variant => variant.Id)
            .ToHashSet();
        foreach (var currentVariant in existing.Variants.Where(variant => !incomingIds.Contains(variant.Id)))
        {
            currentVariant.IsActive = false;
        }

        foreach (var incomingVariant in product.Variants)
        {
            var currentVariant = existing.Variants.FirstOrDefault(variant => variant.Id == incomingVariant.Id);
            if (currentVariant is null)
            {
                incomingVariant.Id = Guid.NewGuid();
                incomingVariant.ProductId = existing.Id;
                incomingVariant.Sku = incomingVariant.Sku.Trim();
                incomingVariant.Name = incomingVariant.Name.Trim();
                existing.Variants.Add(incomingVariant);
                continue;
            }

            currentVariant.Name = incomingVariant.Name.Trim();
            currentVariant.Sku = incomingVariant.Sku.Trim();
            currentVariant.Price = incomingVariant.Price;
            currentVariant.DiscountPercentage = incomingVariant.DiscountPercentage;
            currentVariant.StockQuantity = incomingVariant.StockQuantity;
            currentVariant.IsActive = incomingVariant.IsActive;
        }

        existing.StockQuantity = existing.Variants
            .Where(variant => variant.IsActive)
            .Sum(variant => variant.StockQuantity);
        await dbContext.SaveChangesAsync(cancellationToken);
        return existing;
    }

    public async Task<bool> DeleteAsync(Guid productId, CancellationToken cancellationToken = default)
    {
        var product = await dbContext.Products.FirstOrDefaultAsync(
            current => current.Id == productId && current.PublicationStatus != "Archived",
            cancellationToken);
        if (product is null)
        {
            return false;
        }

        product.IsActive = false;
        product.PublicationStatus = "Archived";
        product.ArchivedAtUtc = DateTimeOffset.UtcNow;
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    private static string NormalizeSlug(string slug, string name)
    {
        var value = string.IsNullOrWhiteSpace(slug) ? name : slug;
        return string.Join('-', value.Trim().ToLowerInvariant()
            .Split([' ', '-'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }

    private static void NormalizeVariants(Product product)
    {
        foreach (var variant in product.Variants)
        {
            variant.Id = variant.Id == Guid.Empty ? Guid.NewGuid() : variant.Id;
            variant.ProductId = product.Id;
            variant.Name = variant.Name.Trim();
            variant.Sku = variant.Sku.Trim();
        }
    }
}
