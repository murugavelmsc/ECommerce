using Shop.Application.Abstractions;
using Shop.Domain.Entities;

namespace Shop.Application.Features.Catalog.Queries;

public record GetFeaturedProductsQuery();

public class GetFeaturedProductsQueryHandler
{
    private readonly IProductRepository _productRepository;

    public GetFeaturedProductsQueryHandler(IProductRepository productRepository)
    {
        _productRepository = productRepository;
    }

    public async Task<IReadOnlyList<Product>> HandleAsync(CancellationToken cancellationToken = default)
    {
        return await _productRepository.GetFeaturedProductsAsync(cancellationToken)
            .ConfigureAwait(false);
    }
}
