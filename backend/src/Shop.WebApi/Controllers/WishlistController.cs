using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shop.Application.Abstractions;

namespace Shop.WebApi.Controllers;

[ApiController]
[Authorize(Roles = "Customer")]
[Route("api/v1/wishlist")]
public sealed class WishlistController(IWishlistService wishlistService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<WishlistProductDto>>> Get(
        CancellationToken cancellationToken)
    {
        var customerId = GetCustomerId();
        if (customerId is null)
        {
            return Unauthorized();
        }

        return Ok(await wishlistService.GetAsync(customerId.Value, cancellationToken));
    }

    [HttpPost("items")]
    public async Task<ActionResult<IReadOnlyList<WishlistProductDto>>> Add(
        [FromBody] WishlistItemRequest request,
        CancellationToken cancellationToken)
    {
        var customerId = GetCustomerId();
        if (customerId is null)
        {
            return Unauthorized();
        }

        try
        {
            return Ok(await wishlistService.AddAsync(customerId.Value, request.ProductId, cancellationToken));
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(exception.Message);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(exception.Message);
        }
    }

    [HttpPost("merge")]
    public async Task<ActionResult<WishlistMergeResult>> Merge(
        [FromBody] WishlistMergeRequest request,
        CancellationToken cancellationToken)
    {
        var customerId = GetCustomerId();
        if (customerId is null)
        {
            return Unauthorized();
        }

        if (request.ProductIds is null)
        {
            return BadRequest("A list of guest wishlist product ids is required.");
        }

        if (request.ProductIds.Count > 500)
        {
            return BadRequest("At most 500 guest wishlist items can be merged at once.");
        }

        return Ok(await wishlistService.MergeAsync(customerId.Value, request.ProductIds, cancellationToken));
    }

    [HttpDelete("items/{productId:guid}")]
    public async Task<IActionResult> Remove(Guid productId, CancellationToken cancellationToken)
    {
        var customerId = GetCustomerId();
        if (customerId is null)
        {
            return Unauthorized();
        }

        return await wishlistService.RemoveAsync(customerId.Value, productId, cancellationToken)
            ? NoContent()
            : NotFound();
    }

    private Guid? GetCustomerId()
    {
        return Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var customerId)
            ? customerId
            : null;
    }
}

public sealed record WishlistItemRequest(Guid ProductId);
public sealed record WishlistMergeRequest(IReadOnlyList<Guid>? ProductIds);
