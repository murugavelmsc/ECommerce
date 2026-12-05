using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Shop.Application.Abstractions;
using Shop.Domain.Entities;
using Shop.Infrastructure.Persistence;

namespace Shop.WebApi.Controllers;

public sealed record PromotionRequest(
    string Code,
    string DiscountType,
    decimal DiscountValue,
    decimal MinimumSubtotal,
    string Currency,
    int? MaximumRedemptions,
    int MaximumRedemptionsPerCustomer,
    DateTimeOffset StartsAtUtc,
    DateTimeOffset? EndsAtUtc,
    bool IsActive);

public sealed record TaxRuleRequest(
    string CountryCode,
    string Currency,
    decimal TaxRatePercentage,
    decimal ShippingFee,
    bool IsActive,
    int EstimatedDeliveryDays = 5);

public sealed record ShippingOptionRequest(
    string CountryCode,
    string Currency,
    string Name,
    decimal Fee,
    int EstimatedDeliveryDays,
    bool IsActive);

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/admin")]
public sealed class AdminPricingController(
    CommerceDbContext dbContext,
    IAuditLogService auditLogService) : ControllerBase
{
    [HttpGet("promotions")]
    public async Task<ActionResult<IReadOnlyList<Promotion>>> GetPromotions(CancellationToken cancellationToken)
    {
        return Ok(await dbContext.Promotions.AsNoTracking()
            .OrderBy(promotion => promotion.Code)
            .ToListAsync(cancellationToken));
    }

    [HttpPost("promotions")]
    public async Task<ActionResult<Promotion>> CreatePromotion(
        [FromBody] PromotionRequest request,
        CancellationToken cancellationToken)
    {
        if (!IsValidPromotion(request, out var error))
        {
            return BadRequest(error);
        }

        var normalizedCode = NormalizeCode(request.Code);
        if (await dbContext.Promotions.AnyAsync(
                promotion => promotion.NormalizedCode == normalizedCode,
                cancellationToken))
        {
            return Conflict("A promotion already uses this coupon code.");
        }

        var promotion = MapPromotion(new Promotion { Id = Guid.NewGuid() }, request, normalizedCode);
        dbContext.Promotions.Add(promotion);
        await dbContext.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync("PromotionCreated", "Promotion", promotion.Id, $"Created coupon {promotion.Code}.", cancellationToken);
        return Created($"/api/v1/admin/promotions/{promotion.Id}", promotion);
    }

    [HttpPut("promotions/{id:guid}")]
    public async Task<ActionResult<Promotion>> UpdatePromotion(
        Guid id,
        [FromBody] PromotionRequest request,
        CancellationToken cancellationToken)
    {
        if (!IsValidPromotion(request, out var error))
        {
            return BadRequest(error);
        }

        var promotion = await dbContext.Promotions.FirstOrDefaultAsync(
            current => current.Id == id,
            cancellationToken);
        if (promotion is null)
        {
            return NotFound();
        }

        var normalizedCode = NormalizeCode(request.Code);
        if (await dbContext.Promotions.AnyAsync(
                current => current.NormalizedCode == normalizedCode && current.Id != id,
                cancellationToken))
        {
            return Conflict("A promotion already uses this coupon code.");
        }

        MapPromotion(promotion, request, normalizedCode);
        await dbContext.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync("PromotionUpdated", "Promotion", id, $"Updated coupon {promotion.Code}.", cancellationToken);
        return Ok(promotion);
    }

    [HttpDelete("promotions/{id:guid}")]
    public async Task<IActionResult> DeactivatePromotion(Guid id, CancellationToken cancellationToken)
    {
        var promotion = await dbContext.Promotions.FirstOrDefaultAsync(
            current => current.Id == id,
            cancellationToken);
        if (promotion is null)
        {
            return NotFound();
        }

        promotion.IsActive = false;
        await dbContext.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync("PromotionDeactivated", "Promotion", id, $"Deactivated coupon {promotion.Code}.", cancellationToken);
        return NoContent();
    }

    [HttpGet("tax-rules")]
    public async Task<ActionResult<IReadOnlyList<TaxRule>>> GetTaxRules(CancellationToken cancellationToken)
    {
        return Ok(await dbContext.TaxRules.AsNoTracking()
            .OrderBy(rule => rule.CountryCode)
            .ThenBy(rule => rule.Currency)
            .ToListAsync(cancellationToken));
    }

    [HttpPost("tax-rules")]
    public async Task<ActionResult<TaxRule>> CreateTaxRule(
        [FromBody] TaxRuleRequest request,
        CancellationToken cancellationToken)
    {
        if (!IsValidTaxRule(request, out var error))
        {
            return BadRequest(error);
        }

        var countryCode = request.CountryCode.Trim().ToUpperInvariant();
        var currency = request.Currency.Trim().ToUpperInvariant();
        if (await dbContext.TaxRules.AnyAsync(
                rule => rule.CountryCode == countryCode && rule.Currency == currency,
                cancellationToken))
        {
            return Conflict("A tax and shipping rule already exists for this country and currency.");
        }

        var rule = MapTaxRule(new TaxRule { Id = Guid.NewGuid() }, request, countryCode, currency);
        dbContext.TaxRules.Add(rule);
        dbContext.ShippingOptions.Add(new ShippingOption
        {
            Id = Guid.NewGuid(),
            CountryCode = countryCode,
            Currency = currency,
            Name = "Standard",
            Fee = request.ShippingFee,
            EstimatedDeliveryDays = request.EstimatedDeliveryDays,
            IsActive = request.IsActive
        });
        await dbContext.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync(
            "TaxRuleCreated",
            "TaxRule",
            rule.Id,
            $"Configured {countryCode}/{currency}: {rule.TaxRatePercentage}% tax and {rule.ShippingFee:F2} shipping.",
            cancellationToken);
        return Created($"/api/v1/admin/tax-rules/{rule.Id}", rule);
    }

    [HttpPut("tax-rules/{id:guid}")]
    public async Task<ActionResult<TaxRule>> UpdateTaxRule(
        Guid id,
        [FromBody] TaxRuleRequest request,
        CancellationToken cancellationToken)
    {
        if (!IsValidTaxRule(request, out var error))
        {
            return BadRequest(error);
        }

        var rule = await dbContext.TaxRules.FirstOrDefaultAsync(current => current.Id == id, cancellationToken);
        if (rule is null)
        {
            return NotFound();
        }

        var countryCode = request.CountryCode.Trim().ToUpperInvariant();
        var currency = request.Currency.Trim().ToUpperInvariant();
        if (await dbContext.TaxRules.AnyAsync(
                current => current.Id != id &&
                           current.CountryCode == countryCode &&
                           current.Currency == currency,
                cancellationToken))
        {
            return Conflict("A tax and shipping rule already exists for this country and currency.");
        }

        var standardShipping = await dbContext.ShippingOptions.FirstOrDefaultAsync(
            option => option.CountryCode == rule.CountryCode &&
                      option.Currency == rule.Currency &&
                      option.Name == "Standard",
            cancellationToken);
        if (standardShipping is not null)
        {
            standardShipping.CountryCode = countryCode;
            standardShipping.Currency = currency;
            standardShipping.Fee = request.ShippingFee;
            standardShipping.EstimatedDeliveryDays = request.EstimatedDeliveryDays;
            standardShipping.IsActive = request.IsActive;
        }

        MapTaxRule(rule, request, countryCode, currency);
        await dbContext.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync("TaxRuleUpdated", "TaxRule", id, $"Updated {countryCode}/{currency} tax and shipping.", cancellationToken);
        return Ok(rule);
    }

    [HttpDelete("tax-rules/{id:guid}")]
    public async Task<IActionResult> DeactivateTaxRule(Guid id, CancellationToken cancellationToken)
    {
        var rule = await dbContext.TaxRules.FirstOrDefaultAsync(current => current.Id == id, cancellationToken);
        if (rule is null)
        {
            return NotFound();
        }

        rule.IsActive = false;
        await dbContext.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync("TaxRuleDeactivated", "TaxRule", id, $"Deactivated {rule.CountryCode}/{rule.Currency} tax and shipping.", cancellationToken);
        return NoContent();
    }

    [HttpGet("shipping-options")]
    public async Task<ActionResult<IReadOnlyList<ShippingOption>>> GetShippingOptions(CancellationToken cancellationToken)
    {
        return Ok(await dbContext.ShippingOptions.AsNoTracking()
            .OrderBy(option => option.CountryCode)
            .ThenBy(option => option.Currency)
            .ThenBy(option => option.Fee)
            .ToListAsync(cancellationToken));
    }

    [HttpPost("shipping-options")]
    public async Task<ActionResult<ShippingOption>> CreateShippingOption(
        [FromBody] ShippingOptionRequest request,
        CancellationToken cancellationToken)
    {
        if (!IsValidShippingOption(request, out var error))
        {
            return BadRequest(error);
        }

        var countryCode = request.CountryCode.Trim().ToUpperInvariant();
        var currency = request.Currency.Trim().ToUpperInvariant();
        var name = request.Name.Trim();
        if (!await dbContext.TaxRules.AnyAsync(
                rule => rule.CountryCode == countryCode && rule.Currency == currency,
                cancellationToken))
        {
            return BadRequest("Configure a tax rule for this country and currency before adding a shipping option.");
        }

        if (await dbContext.ShippingOptions.AnyAsync(
                option => option.CountryCode == countryCode &&
                          option.Currency == currency &&
                          option.Name == name,
                cancellationToken))
        {
            return Conflict("A shipping option with this name already exists for the destination.");
        }

        var option = MapShippingOption(new ShippingOption { Id = Guid.NewGuid() }, request, countryCode, currency);
        dbContext.ShippingOptions.Add(option);
        await dbContext.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync(
            "ShippingOptionCreated",
            "ShippingOption",
            option.Id,
            $"Added {option.Name} for {countryCode}/{currency} at {option.Fee:F2}.",
            cancellationToken);
        return Created($"/api/v1/admin/shipping-options/{option.Id}", option);
    }

    [HttpPut("shipping-options/{id:guid}")]
    public async Task<ActionResult<ShippingOption>> UpdateShippingOption(
        Guid id,
        [FromBody] ShippingOptionRequest request,
        CancellationToken cancellationToken)
    {
        if (!IsValidShippingOption(request, out var error))
        {
            return BadRequest(error);
        }

        var option = await dbContext.ShippingOptions.FirstOrDefaultAsync(
            current => current.Id == id,
            cancellationToken);
        if (option is null)
        {
            return NotFound();
        }

        var countryCode = request.CountryCode.Trim().ToUpperInvariant();
        var currency = request.Currency.Trim().ToUpperInvariant();
        var name = request.Name.Trim();
        if (!await dbContext.TaxRules.AnyAsync(
                rule => rule.CountryCode == countryCode && rule.Currency == currency,
                cancellationToken))
        {
            return BadRequest("Configure a tax rule for this country and currency before adding a shipping option.");
        }

        if (await dbContext.ShippingOptions.AnyAsync(
                current => current.Id != id &&
                           current.CountryCode == countryCode &&
                           current.Currency == currency &&
                           current.Name == name,
                cancellationToken))
        {
            return Conflict("A shipping option with this name already exists for the destination.");
        }

        MapShippingOption(option, request, countryCode, currency);
        await dbContext.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync(
            "ShippingOptionUpdated",
            "ShippingOption",
            id,
            $"Updated {option.Name} for {countryCode}/{currency}.",
            cancellationToken);
        return Ok(option);
    }

    [HttpDelete("shipping-options/{id:guid}")]
    public async Task<IActionResult> DeactivateShippingOption(Guid id, CancellationToken cancellationToken)
    {
        var option = await dbContext.ShippingOptions.FirstOrDefaultAsync(
            current => current.Id == id,
            cancellationToken);
        if (option is null)
        {
            return NotFound();
        }

        option.IsActive = false;
        await dbContext.SaveChangesAsync(cancellationToken);
        await WriteAuditAsync(
            "ShippingOptionDeactivated",
            "ShippingOption",
            id,
            $"Deactivated {option.Name} for {option.CountryCode}/{option.Currency}.",
            cancellationToken);
        return NoContent();
    }

    private static bool IsValidPromotion(PromotionRequest request, out string error)
    {
        if (string.IsNullOrWhiteSpace(request.Code) ||
            request.Code.Trim().Length > 40 ||
            request.Code.Any(character => !char.IsAsciiLetterOrDigit(character) && character is not '-' and not '_'))
        {
            error = "Coupon code must contain 1–40 letters, numbers, hyphens, or underscores.";
            return false;
        }

        if (request.DiscountType is not ("Percentage" or "FixedAmount") ||
            request.DiscountValue <= 0 ||
            decimal.Round(request.DiscountValue, 2) != request.DiscountValue ||
            request.DiscountType == "Percentage" && request.DiscountValue > 100 ||
            request.MinimumSubtotal < 0 ||
            decimal.Round(request.MinimumSubtotal, 2) != request.MinimumSubtotal ||
            string.IsNullOrWhiteSpace(request.Currency) ||
            request.Currency.Trim().Length != 3 ||
            !request.Currency.Trim().All(char.IsAsciiLetter) ||
            request.MaximumRedemptions is <= 0 ||
            request.MaximumRedemptionsPerCustomer is < 1 or > 100 ||
            request.EndsAtUtc.HasValue && request.EndsAtUtc <= request.StartsAtUtc)
        {
            error = "Promotion discount, currency, date range, or redemption limits are invalid.";
            return false;
        }

        error = string.Empty;
        return true;
    }

    private static bool IsValidTaxRule(TaxRuleRequest request, out string error)
    {
        if (string.IsNullOrWhiteSpace(request.CountryCode) ||
            string.IsNullOrWhiteSpace(request.Currency) ||
            request.CountryCode.Trim().Length != 2 ||
            !request.CountryCode.Trim().All(char.IsAsciiLetter) ||
            request.Currency.Trim().Length != 3 ||
            !request.Currency.Trim().All(char.IsAsciiLetter) ||
            request.TaxRatePercentage is < 0 or > 100 ||
            decimal.Round(request.TaxRatePercentage, 2) != request.TaxRatePercentage ||
            request.ShippingFee < 0 ||
            decimal.Round(request.ShippingFee, 2) != request.ShippingFee ||
            request.EstimatedDeliveryDays is < 1 or > 365)
        {
            error = "Tax rules require a 2-letter country, 3-letter currency, 0–100% tax rate, non-negative Standard fee, and delivery estimate from 1 to 365 days.";
            return false;
        }

        error = string.Empty;
        return true;
    }

    private static bool IsValidShippingOption(ShippingOptionRequest request, out string error)
    {
        if (string.IsNullOrWhiteSpace(request.CountryCode) ||
            request.CountryCode.Trim().Length != 2 ||
            !request.CountryCode.Trim().All(char.IsAsciiLetter) ||
            string.IsNullOrWhiteSpace(request.Currency) ||
            request.Currency.Trim().Length != 3 ||
            !request.Currency.Trim().All(char.IsAsciiLetter) ||
            string.IsNullOrWhiteSpace(request.Name) ||
            request.Name.Trim().Length > 80 ||
            request.Fee < 0 ||
            decimal.Round(request.Fee, 2) != request.Fee ||
            request.EstimatedDeliveryDays is < 1 or > 365)
        {
            error = "Shipping options require a 2-letter country, 3-letter currency, name up to 80 characters, non-negative fee, and delivery estimate from 1 to 365 days.";
            return false;
        }

        error = string.Empty;
        return true;
    }

    private static string NormalizeCode(string code) => code.Trim().ToUpperInvariant();

    private static Promotion MapPromotion(Promotion promotion, PromotionRequest request, string normalizedCode)
    {
        promotion.Code = request.Code.Trim().ToUpperInvariant();
        promotion.NormalizedCode = normalizedCode;
        promotion.DiscountType = request.DiscountType;
        promotion.DiscountValue = request.DiscountValue;
        promotion.MinimumSubtotal = request.MinimumSubtotal;
        promotion.Currency = request.Currency.Trim().ToUpperInvariant();
        promotion.MaximumRedemptions = request.MaximumRedemptions;
        promotion.MaximumRedemptionsPerCustomer = request.MaximumRedemptionsPerCustomer;
        promotion.StartsAtUtc = request.StartsAtUtc;
        promotion.EndsAtUtc = request.EndsAtUtc;
        promotion.IsActive = request.IsActive;
        return promotion;
    }

    private static TaxRule MapTaxRule(
        TaxRule rule,
        TaxRuleRequest request,
        string countryCode,
        string currency)
    {
        rule.CountryCode = countryCode;
        rule.Currency = currency;
        rule.TaxRatePercentage = request.TaxRatePercentage;
        rule.ShippingFee = request.ShippingFee;
        rule.IsActive = request.IsActive;
        return rule;
    }

    private static ShippingOption MapShippingOption(
        ShippingOption option,
        ShippingOptionRequest request,
        string countryCode,
        string currency)
    {
        option.CountryCode = countryCode;
        option.Currency = currency;
        option.Name = request.Name.Trim();
        option.Fee = request.Fee;
        option.EstimatedDeliveryDays = request.EstimatedDeliveryDays;
        option.IsActive = request.IsActive;
        return option;
    }

    private Task WriteAuditAsync(
        string action,
        string entityType,
        Guid entityId,
        string details,
        CancellationToken cancellationToken)
    {
        Guid.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var actorId);
        return auditLogService.WriteAsync(
            new AuditLogEntry(
                actorId == Guid.Empty ? null : actorId,
                User.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value ?? string.Empty,
                User.FindFirst(System.Security.Claims.ClaimTypes.Role)?.Value ?? "Admin",
                action,
                entityType,
                entityId.ToString(),
                details,
                HttpContext.Connection.RemoteIpAddress?.ToString()),
            cancellationToken);
    }
}
