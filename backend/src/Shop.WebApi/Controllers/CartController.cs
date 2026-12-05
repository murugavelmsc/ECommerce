using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shop.Application.Abstractions;
using Shop.WebApi.Security;

namespace Shop.WebApi.Controllers;

[ApiController]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/v1/[controller]")]
public class CartController : ControllerBase
{
    private readonly ICartService _cartService;
    private readonly GuestCartIdentity _guestCartIdentity;

    public CartController(ICartService cartService, GuestCartIdentity guestCartIdentity)
    {
        _cartService = cartService;
        _guestCartIdentity = guestCartIdentity;
    }

    [HttpGet]
    public async Task<ActionResult<CartSummaryDto>> Get(CancellationToken cancellationToken)
    {
        var customerId = GetAuthenticatedCustomerId() ?? _guestCartIdentity.GetCustomerId(HttpContext);
        return customerId is null
            ? Ok(new CartSummaryDto(Guid.Empty, Array.Empty<CartItemDto>(), 0, "USD"))
            : Ok(await _cartService.GetCartAsync(customerId.Value, cancellationToken));
    }

    [HttpPost("items")]
    public async Task<ActionResult<CartSummaryDto>> AddItem([FromBody] CartItemRequest request, CancellationToken cancellationToken)
    {
        var customerId = GetAuthenticatedCustomerId();
        if (customerId is null && !_guestCartIdentity.HasTrustedOrigin(HttpContext)) return Forbid();
        if (customerId is null)
        {
            customerId = _guestCartIdentity.GetCustomerId(HttpContext);
            if (customerId is null)
            {
                customerId = Guid.NewGuid();
                _guestCartIdentity.SetCookie(HttpContext, customerId.Value);
            }
        }

        try
        {
            request = request with { CustomerId = customerId.Value.ToString("D") };
            return Ok(await _cartService.AddItemAsync(request, cancellationToken));
        }
        catch (InvalidOperationException exception)
        {
            return BadRequest(exception.Message);
        }
    }

    [HttpPut("items/{itemId:guid}")]
    public async Task<ActionResult<CartSummaryDto>> UpdateItem(Guid itemId, [FromQuery] int quantity, CancellationToken cancellationToken)
    {
        var authenticatedCustomerId = GetAuthenticatedCustomerId();
        if (authenticatedCustomerId is null && !_guestCartIdentity.HasTrustedOrigin(HttpContext)) return Forbid();
        var ownerId = authenticatedCustomerId ?? _guestCartIdentity.GetCustomerId(HttpContext);
        if (ownerId is null) return NotFound();
        try
        {
            return Ok(await _cartService.UpdateItemAsync(itemId, quantity, ownerId, cancellationToken));
        }
        catch (InvalidOperationException exception) when (exception.Message == "Cart item not found.") { return NotFound(); }
        catch (InvalidOperationException exception) { return BadRequest(exception.Message); }
    }

    [HttpDelete("items/{itemId:guid}")]
    public async Task<ActionResult<CartSummaryDto>> RemoveItem(Guid itemId, CancellationToken cancellationToken)
    {
        var authenticatedCustomerId = GetAuthenticatedCustomerId();
        if (authenticatedCustomerId is null && !_guestCartIdentity.HasTrustedOrigin(HttpContext)) return Forbid();
        var ownerId = authenticatedCustomerId ?? _guestCartIdentity.GetCustomerId(HttpContext);
        if (ownerId is null) return NotFound();
        try
        {
            return Ok(await _cartService.RemoveItemAsync(itemId, ownerId, cancellationToken));
        }
        catch (InvalidOperationException) { return NotFound(); }
    }

    [HttpDelete]
    public async Task<ActionResult<CartSummaryDto>> Clear(CancellationToken cancellationToken)
    {
        var authenticatedCustomerId = GetAuthenticatedCustomerId();
        if (authenticatedCustomerId is null && !_guestCartIdentity.HasTrustedOrigin(HttpContext)) return Forbid();
        var customerId = authenticatedCustomerId ?? _guestCartIdentity.GetCustomerId(HttpContext);
        if (customerId is null) return Ok(new CartSummaryDto(Guid.Empty, Array.Empty<CartItemDto>(), 0, "USD"));
        await _cartService.ClearCartAsync(customerId.Value, cancellationToken);
        return Ok(await _cartService.GetCartAsync(customerId.Value, cancellationToken));
    }

    [Authorize]
    [HttpPost("merge")]
    public async Task<ActionResult<CartSummaryDto>> Merge(CancellationToken cancellationToken)
    {
        var customerId = GetAuthenticatedCustomerId();
        if (customerId is null) return Unauthorized();
        var guestCustomerId = _guestCartIdentity.GetCustomerId(HttpContext);
        if (guestCustomerId is null) return Ok(await _cartService.GetCartAsync(customerId.Value, cancellationToken));

        try
        {
            var cart = await _cartService.MergeCartAsync(customerId.Value, guestCustomerId.Value, cancellationToken);
            _guestCartIdentity.ClearCookie(HttpContext);
            return Ok(cart);
        }
        catch (InvalidOperationException exception) { return BadRequest(exception.Message); }
    }

    private Guid? GetAuthenticatedCustomerId() =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
}
