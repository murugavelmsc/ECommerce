using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Shop.Application.Abstractions;

namespace Shop.WebApi.Controllers;

[ApiController]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Route("api/v1/[controller]")]
public class CartController : ControllerBase
{
    private const string GuestCartCookieName = "marketmate-guest-cart";
    private static readonly TimeSpan GuestCartLifetime = TimeSpan.FromDays(30);
    private readonly ICartService _cartService;
    private readonly IDataProtector _guestCartProtector;
    private readonly IWebHostEnvironment _environment;
    private readonly HashSet<string> _trustedOrigins;

    public CartController(ICartService cartService, IDataProtectionProvider dataProtectionProvider, IWebHostEnvironment environment, IConfiguration configuration)
    {
        _cartService = cartService;
        _guestCartProtector = dataProtectionProvider.CreateProtector("MarketMate.GuestCart.v1");
        _environment = environment;
        _trustedOrigins = (configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [])
            .Select(origin => Uri.TryCreate(origin, UriKind.Absolute, out var uri) ? uri.GetLeftPart(UriPartial.Authority) : string.Empty)
            .Where(origin => !string.IsNullOrWhiteSpace(origin))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    [HttpGet]
    public async Task<ActionResult<CartSummaryDto>> Get(CancellationToken cancellationToken)
    {
        var customerId = GetAuthenticatedCustomerId() ?? GetGuestCustomerId();
        return customerId is null
            ? Ok(new CartSummaryDto(Guid.Empty, Array.Empty<CartItemDto>(), 0, "USD"))
            : Ok(await _cartService.GetCartAsync(customerId.Value, cancellationToken));
    }

    [HttpPost("items")]
    public async Task<ActionResult<CartSummaryDto>> AddItem([FromBody] CartItemRequest request, CancellationToken cancellationToken)
    {
        var customerId = GetAuthenticatedCustomerId();
        if (customerId is null && !HasTrustedOrigin()) return Forbid();
        if (customerId is null)
        {
            customerId = GetGuestCustomerId();
            if (customerId is null)
            {
                customerId = Guid.NewGuid();
                SetGuestCartCookie(customerId.Value);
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
        if (authenticatedCustomerId is null && !HasTrustedOrigin()) return Forbid();
        var ownerId = authenticatedCustomerId ?? GetGuestCustomerId();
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
        if (authenticatedCustomerId is null && !HasTrustedOrigin()) return Forbid();
        var ownerId = authenticatedCustomerId ?? GetGuestCustomerId();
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
        if (authenticatedCustomerId is null && !HasTrustedOrigin()) return Forbid();
        var customerId = authenticatedCustomerId ?? GetGuestCustomerId();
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
        var guestCustomerId = GetGuestCustomerId();
        if (guestCustomerId is null) return Ok(await _cartService.GetCartAsync(customerId.Value, cancellationToken));

        try
        {
            var cart = await _cartService.MergeCartAsync(customerId.Value, guestCustomerId.Value, cancellationToken);
            Response.Cookies.Delete(GuestCartCookieName, new CookieOptions
            {
                HttpOnly = true,
                Secure = !_environment.IsDevelopment() || Request.IsHttps,
                SameSite = SameSiteMode.Lax,
                Path = "/api/v1/cart"
            });
            return Ok(cart);
        }
        catch (InvalidOperationException exception) { return BadRequest(exception.Message); }
    }

    private bool HasTrustedOrigin()
    {
        var origin = Request.Headers.Origin.ToString();
        return Uri.TryCreate(origin, UriKind.Absolute, out var uri) &&
            _trustedOrigins.Contains(uri.GetLeftPart(UriPartial.Authority));
    }

    private Guid? GetAuthenticatedCustomerId() =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

    private Guid? GetGuestCustomerId()
    {
        if (!Request.Cookies.TryGetValue(GuestCartCookieName, out var value) || string.IsNullOrWhiteSpace(value))
            return null;
        try
        {
            return Guid.TryParse(_guestCartProtector.Unprotect(value), out var id) && id != Guid.Empty ? id : null;
        }
        catch (CryptographicException) { return null; }
    }

    private void SetGuestCartCookie(Guid customerId)
    {
        Response.Cookies.Append(GuestCartCookieName, _guestCartProtector.Protect(customerId.ToString("D")), new CookieOptions
        {
            HttpOnly = true,
            Secure = !_environment.IsDevelopment() || Request.IsHttps,
            SameSite = SameSiteMode.Lax,
            IsEssential = true,
            Path = "/api/v1/cart",
            Expires = DateTimeOffset.UtcNow.Add(GuestCartLifetime),
            MaxAge = GuestCartLifetime
        });
    }
}
