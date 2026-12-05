using Microsoft.AspNetCore.Mvc;
using Shop.Application.Abstractions;
using Shop.Application.Features.Catalog.Queries;
using Shop.Domain.Entities;
using Shop.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Shop.WebApi.Controllers;

[ApiController]
[Route("api/v1/[controller]")]
public class CatalogController : ControllerBase
{
    private readonly IProductRepository _productRepository;
    private readonly CommerceDbContext _dbContext;
    private readonly IWebHostEnvironment _environment;
    private readonly IConfiguration _configuration;

    public CatalogController(
        IProductRepository productRepository,
        CommerceDbContext dbContext,
        IWebHostEnvironment environment,
        IConfiguration configuration)
    {
        _productRepository = productRepository;
        _dbContext = dbContext;
        _environment = environment;
        _configuration = configuration;
    }

    [HttpGet("images/{imageId:guid}")]
    public async Task<IActionResult> GetImage(Guid imageId, CancellationToken cancellationToken)
    {
        if (!_environment.IsDevelopment())
        {
            return Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Local product image storage is available only in Development.");
        }

        var image = await _dbContext.ProductImages.AsNoTracking()
            .FirstOrDefaultAsync(current => current.Id == imageId, cancellationToken);
        if (image is null)
        {
            return NotFound();
        }

        var path = GetLocalImagePath(image.FileName);
        if (!System.IO.File.Exists(path))
        {
            return NotFound();
        }

        return PhysicalFile(path, image.ContentType, enableRangeProcessing: true);
    }

    private string GetLocalImagePath(string fileName)
    {
        var configuredPath = _configuration["ProductImages:LocalPath"];
        var root = string.IsNullOrWhiteSpace(configuredPath)
            ? Path.Combine(_environment.ContentRootPath, "App_Data", "product-images")
            : Path.IsPathRooted(configuredPath)
                ? configuredPath
                : Path.Combine(_environment.ContentRootPath, configuredPath);
        return Path.Combine(root, Path.GetFileName(fileName));
    }

    [HttpGet("featured")]
    public async Task<ActionResult<IReadOnlyList<Product>>> GetFeatured()
    {
        var handler = new GetFeaturedProductsQueryHandler(_productRepository);
        var products = await handler.HandleAsync();
        return Ok(products);
    }

    [HttpGet("brands")]
    public async Task<ActionResult<IReadOnlyList<string>>> GetBrands(CancellationToken cancellationToken)
    {
        return Ok(await _productRepository.GetBrandsAsync(cancellationToken));
    }

    [HttpGet("{idOrSlug}")]
    public async Task<ActionResult<Product>> GetByIdOrSlug(string idOrSlug)
    {
        Product? product = null;

        if (Guid.TryParse(idOrSlug, out var productId))
        {
            product = await _productRepository.GetByIdAsync(productId);
        }
        else
        {
            product = await _productRepository.GetBySlugAsync(idOrSlug);
        }

        if (product is null)
        {
            return NotFound();
        }

        return Ok(product);
    }

    [HttpGet("search")]
    public async Task<ActionResult<IReadOnlyList<Product>>> Search(
        [FromQuery] string? q,
        [FromQuery] string? sortBy,
        [FromQuery] decimal? minPrice,
        [FromQuery] decimal? maxPrice,
        [FromQuery] string? brand,
        [FromQuery] decimal? minDiscount,
        [FromQuery] int? minRating,
        [FromQuery] Guid? categoryId,
        [FromQuery] bool inStockOnly,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10)
    {
        if (page < 1 || page > 1_000_000 || pageSize is < 1 or > 100 ||
            minPrice < 0 || maxPrice < 0 || minPrice > maxPrice ||
            minDiscount is < 0 or > 100 || minRating is < 1 or > 5)
        {
            return BadRequest("Invalid catalog filters or pagination values.");
        }

        var products = await _productRepository.SearchAsync(
            q ?? string.Empty,
            (page - 1) * pageSize,
            pageSize,
            sortBy,
            minPrice,
            maxPrice,
            brand,
            minDiscount,
            minRating,
            categoryId,
            inStockOnly);

        return Ok(products);
    }
}
