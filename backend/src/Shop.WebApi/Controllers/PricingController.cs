using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Shop.Application.Abstractions;
using Shop.WebApi.Security;

namespace Shop.WebApi.Controllers;

[ApiController]
[Route("api/v1")]
public sealed class PricingController(ICheckoutService checkoutService, GuestCartIdentity guestCartIdentity) : ControllerBase
{
    [HttpPost("pricing/quote")]
    [HttpPost("coupons/validate")]
    [HttpPost("checkout/quote")]
    public async Task<ActionResult<PricingQuoteDto>> Quote(
        [FromBody] PricingQuoteRequest request,
        CancellationToken cancellationToken)
    {
        var authenticatedCustomerId = GetAuthenticatedCustomerId();
        if (authenticatedCustomerId is null && !guestCartIdentity.HasTrustedOrigin(HttpContext)) return Forbid();
        var customerId = authenticatedCustomerId ?? guestCartIdentity.GetCustomerId(HttpContext);
        if (customerId is null || customerId == Guid.Empty)
        {
            return BadRequest("Customer id is required for a pricing quote.");
        }

        try
        {
            var quote = await checkoutService.GetPricingQuoteAsync(
                request with { CustomerId = customerId.Value },
                cancellationToken);
            return Ok(quote);
        }
        catch (InvalidOperationException exception)
        {
            return BadRequest(exception.Message);
        }
    }

    [HttpPost("checkout/validate")]
    public async Task<ActionResult<PricingQuoteDto>> ValidateCheckout(
        [FromBody] CheckoutValidationRequest request,
        CancellationToken cancellationToken)
    {
        var authenticatedCustomerId = GetAuthenticatedCustomerId();
        if (authenticatedCustomerId is null && !guestCartIdentity.HasTrustedOrigin(HttpContext)) return Forbid();
        var customerId = authenticatedCustomerId ?? guestCartIdentity.GetCustomerId(HttpContext);
        if (customerId is null || customerId == Guid.Empty)
        {
            return BadRequest("Customer id is required for checkout validation.");
        }

        if (authenticatedCustomerId.HasValue &&
            User.IsInRole("Customer") &&
            !request.AddressId.HasValue)
        {
            return BadRequest("Choose a saved delivery address before validating checkout.");
        }

        if (!authenticatedCustomerId.HasValue &&
            string.IsNullOrWhiteSpace(request.CountryCode))
        {
            return BadRequest("Destination country code is required for guest checkout.");
        }

        try
        {
            var quote = await checkoutService.ValidateCheckoutAsync(
                request with { CustomerId = customerId.Value },
                cancellationToken);
            return Ok(quote);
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
