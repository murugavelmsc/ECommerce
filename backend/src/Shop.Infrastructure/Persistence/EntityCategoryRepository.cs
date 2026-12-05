using Microsoft.EntityFrameworkCore;
using Shop.Application.Abstractions;
using Shop.Domain.Entities;

namespace Shop.Infrastructure.Persistence;

public sealed class EntityCategoryRepository(CommerceDbContext dbContext) : ICategoryRepository
{
    public async Task<IReadOnlyList<Category>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        return await dbContext.Categories.AsNoTracking()
            .Where(category => category.IsActive)
            .OrderBy(category => category.Name)
            .ToListAsync(cancellationToken);
    }

    public Task<Category?> GetBySlugAsync(string slug, CancellationToken cancellationToken = default)
    {
        return dbContext.Categories.AsNoTracking()
            .FirstOrDefaultAsync(category => category.Slug == slug && category.IsActive, cancellationToken);
    }

    public async Task<IReadOnlyList<Product>> GetProductsAsync(
        string slug,
        int skip,
        int take,
        CancellationToken cancellationToken = default)
    {
        return await dbContext.Products.AsNoTracking()
            .Include(product => product.Variants)
            .Include(product => product.Images.OrderBy(image => image.SortOrder))
            .Where(product => product.IsActive &&
                product.PublicationStatus == "Published" &&
                product.Category != null &&
                product.Category.IsActive &&
                product.Category.Slug == slug)
            .OrderByDescending(product => product.IsFeatured)
            .ThenBy(product => product.Name)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public async Task<Category> AddAsync(Category category, CancellationToken cancellationToken = default)
    {
        category.Id = category.Id == Guid.Empty ? Guid.NewGuid() : category.Id;
        category.Name = category.Name.Trim();
        category.Slug = NormalizeSlug(category.Slug, category.Name);
        category.IsActive = true;
        dbContext.Categories.Add(category);
        await dbContext.SaveChangesAsync(cancellationToken);
        return category;
    }

    public async Task<Category?> UpdateAsync(Category category, CancellationToken cancellationToken = default)
    {
        var existing = await dbContext.Categories.FirstOrDefaultAsync(
            current => current.Id == category.Id && current.IsActive,
            cancellationToken);
        if (existing is null)
        {
            return null;
        }

        existing.Name = category.Name.Trim();
        existing.Slug = NormalizeSlug(category.Slug, category.Name);
        existing.Description = category.Description?.Trim();
        existing.IsActive = category.IsActive;
        await dbContext.SaveChangesAsync(cancellationToken);
        return existing;
    }

    public async Task<bool> DeleteAsync(Guid categoryId, CancellationToken cancellationToken = default)
    {
        var category = await dbContext.Categories.FirstOrDefaultAsync(
            current => current.Id == categoryId && current.IsActive,
            cancellationToken);
        if (category is null)
        {
            return false;
        }

        var hasActiveProducts = await dbContext.Products.AnyAsync(
            product => product.CategoryId == categoryId && product.IsActive,
            cancellationToken);
        if (hasActiveProducts)
        {
            return false;
        }

        category.IsActive = false;
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    private static string NormalizeSlug(string slug, string name)
    {
        var value = string.IsNullOrWhiteSpace(slug) ? name : slug;
        return string.Join('-', value.Trim().ToLowerInvariant()
            .Split([' ', '-'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
    }
}
