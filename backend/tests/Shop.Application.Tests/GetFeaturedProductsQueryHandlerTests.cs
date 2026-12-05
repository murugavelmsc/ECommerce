using Shop.Application.Abstractions;
using Shop.Application.Features.Catalog.Queries;
using Shop.Domain.Entities;
using Xunit;

namespace Shop.Application.Tests;

public class GetFeaturedProductsQueryHandlerTests
{
    [Fact]
    public async Task HandleAsync_ReturnsFeaturedProductsAndForwardsCancellation()
    {
        var products = new List<Product> { new() { Name = "Featured item" } };
        using var cancellationSource = new CancellationTokenSource();
        var repository = new StubProductRepository(products);
        var handler = new GetFeaturedProductsQueryHandler(repository);

        var result = await handler.HandleAsync(cancellationSource.Token);

        Assert.Same(products, result);
        Assert.Equal(cancellationSource.Token, repository.ReceivedCancellationToken);
    }

    private sealed class StubProductRepository(IReadOnlyList<Product> featuredProducts) : IProductRepository
    {
        public CancellationToken ReceivedCancellationToken { get; private set; }

        public Task<IReadOnlyList<Product>> GetFeaturedProductsAsync(CancellationToken cancellationToken = default)
        {
            ReceivedCancellationToken = cancellationToken;
            return Task.FromResult(featuredProducts);
        }

        public Task<IReadOnlyList<Product>> GetAllAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<Product>> GetAllForAdministrationAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Product?> GetByIdAsync(Guid productId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Product?> GetBySlugAsync(string slug, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<Product>> SearchAsync(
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
            CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<IReadOnlyList<string>> GetBrandsAsync(CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Product> AddAsync(Product product, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<Product> UpdateAsync(Product product, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public Task<bool> DeleteAsync(Guid productId, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();
    }
}
