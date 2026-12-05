using Microsoft.AspNetCore.Mvc;
using Shop.Application.Abstractions;
using Shop.Domain.Entities;

namespace Shop.WebApi.Controllers;

[ApiController]
[Route("api/v1/categories")]
public class CategoriesController(ICategoryRepository categoryRepository) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<Category>>> GetAll(CancellationToken cancellationToken)
    {
        return Ok(await categoryRepository.GetAllAsync(cancellationToken));
    }

    [HttpGet("{slug}")]
    public async Task<ActionResult<Category>> GetBySlug(string slug, CancellationToken cancellationToken)
    {
        var category = await categoryRepository.GetBySlugAsync(slug, cancellationToken);
        return category is null ? NotFound() : Ok(category);
    }

    [HttpGet("{slug}/products")]
    public async Task<ActionResult<IReadOnlyList<Product>>> GetProducts(
        string slug,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 12,
        CancellationToken cancellationToken = default)
    {
        if (page < 1 || pageSize is < 1 or > 100 || (long)(page - 1) * pageSize > int.MaxValue)
        {
            return BadRequest("Page must be positive and pageSize must be between 1 and 100.");
        }

        var category = await categoryRepository.GetBySlugAsync(slug, cancellationToken);
        if (category is null)
        {
            return NotFound();
        }

        var products = await categoryRepository.GetProductsAsync(
            slug,
            (page - 1) * pageSize,
            pageSize,
            cancellationToken);
        return Ok(products);
    }
}
