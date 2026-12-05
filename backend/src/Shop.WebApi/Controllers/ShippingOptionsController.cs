using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shop.Infrastructure.Persistence;

namespace Shop.WebApi.Controllers;

public sealed record ShippingOptionDto(
    Guid Id,
    string CountryCode,
    string Currency,
    string Name,
    decimal Fee,
    int EstimatedDeliveryDays);

[ApiController]
[AllowAnonymous]
[Route("api/v1/shipping/options")]
public sealed class ShippingOptionsController(CommerceDbContext dbContext) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ShippingOptionDto>>> GetOptions(
        [FromQuery] string countryCode,
        [FromQuery] string currency,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(countryCode) ||
            countryCode.Trim().Length != 2 ||
            !countryCode.Trim().All(char.IsAsciiLetter) ||
            string.IsNullOrWhiteSpace(currency) ||
            currency.Trim().Length != 3 ||
            !currency.Trim().All(char.IsAsciiLetter))
        {
            return BadRequest("A two-letter country code and three-letter currency are required.");
        }

        var normalizedCountryCode = countryCode.Trim().ToUpperInvariant();
        var normalizedCurrency = currency.Trim().ToUpperInvariant();
        var options = await dbContext.ShippingOptions.AsNoTracking()
            .Where(option => option.CountryCode == normalizedCountryCode &&
                             option.Currency == normalizedCurrency &&
                             option.IsActive &&
                             dbContext.TaxRules.Any(rule =>
                                 rule.CountryCode == normalizedCountryCode &&
                                 rule.Currency == normalizedCurrency &&
                                 rule.IsActive))
            .OrderBy(option => option.Fee)
            .ThenBy(option => option.Name)
            .Select(option => new ShippingOptionDto(
                option.Id,
                option.CountryCode,
                option.Currency,
                option.Name,
                option.Fee,
                option.EstimatedDeliveryDays))
            .ToListAsync(cancellationToken);
        return Ok(options);
    }
}
