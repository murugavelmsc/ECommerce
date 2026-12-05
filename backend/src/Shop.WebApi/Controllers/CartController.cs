using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shop.Application.Abstractions;

namespace Shop.WebApi.Controllers;

[ApiController]
[Route("api/v1/[controller]")]
public class CartController : ControllerBase
{
    private readonly ICartService _cartService;

    public CartController(ICartService cartService)
    {
        _cartService = cartService;
    }

    [HttpGet]
    public async Task<ActionResult<CartSummaryDto>> Get([FromQuery] Guid customerId)
    {
        customerId = GetAuthenticatedCustomerId() ?? customerId;
        if (customerId == Guid.Empty)
        {
            return BadRequest("Customer id is required.");
        }

        var cart = await _cartService.GetCartAsync(customerId);
        return Ok(cart);
    }

    [HttpPost("items")]
    public async Task<ActionResult<CartSummaryDto>> AddItem([FromBody] CartItemRequest request)
    {
        var authenticatedCustomerId = GetAuthenticatedCustomerId();
        if (authenticatedCustomerId is not null)
        {
            request = request with { CustomerId = authenticatedCustomerId.Value.ToString() };
        }

        try
        {
            var cart = await _cartService.AddItemAsync(request);
            return Ok(cart);
        }
        catch (InvalidOperationException exception)
        {
            return BadRequest(exception.Message);
        }
    }

    [HttpPut("items/{itemId:guid}")]
    public async Task<ActionResult<CartSummaryDto>> UpdateItem(Guid itemId, [FromQuery] int quantity)
    {
        try
        {
            var cart = await _cartService.UpdateItemAsync(itemId, quantity, GetAuthenticatedCustomerId());
            return Ok(cart);
        }
        catch (InvalidOperationException exception) when (exception.Message == "Cart item not found.")
        {
            return NotFound();
        }
        catch (InvalidOperationException exception)
        {
            return BadRequest(exception.Message);
        }
    }

    [HttpDelete("items/{itemId:guid}")]
    public async Task<ActionResult<CartSummaryDto>> RemoveItem(Guid itemId)
    {
        try
        {
            var cart = await _cartService.RemoveItemAsync(itemId, GetAuthenticatedCustomerId());
            return Ok(cart);
        }
        catch (InvalidOperationException)
        {
            return NotFound();
        }
    }

    [HttpDelete]
    public async Task<ActionResult> Clear([FromQuery] Guid customerId, CancellationToken cancellationToken)
    {
        customerId = GetAuthenticatedCustomerId() ?? customerId;
        if (customerId == Guid.Empty)
        {
            return BadRequest("Customer id is required.");
        }

        await _cartService.ClearCartAsync(customerId, cancellationToken);
        return NoContent();
    }

    [Authorize]
    [HttpPost("merge")]
    public async Task<ActionResult<CartSummaryDto>> Merge(
        [FromBody] MergeCartRequest request,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var customerId))
        {
            return Unauthorized();
        }

        if (request.GuestCustomerId == Guid.Empty)
        {
            return BadRequest("Guest cart customer id is required.");
        }

        try
        {
            var cart = await _cartService.MergeCartAsync(customerId, request.GuestCustomerId, cancellationToken);
            return Ok(cart);
        }
        catch (InvalidOperationException exception)
        {
            return BadRequest(exception.Message);
        }
    }

    private Guid? GetAuthenticatedCustomerId()
    {
        return Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var customerId)
            ? customerId
            : null;
    }
}
