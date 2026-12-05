using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shop.Application.Abstractions;

namespace Shop.WebApi.Controllers;

/// <summary>Carrier shipment event payload authenticated with the raw-body HMAC signature.</summary>
public sealed record CarrierWebhookRequest
{
    /// <summary>Unique event identifier assigned by the carrier.</summary>
    public required string EventId { get; init; }

    /// <summary>Tracking number associated with the shipment.</summary>
    public required string TrackingNumber { get; init; }

    /// <summary>Carrier status such as processing, shipped, in_transit, or delivered.</summary>
    public required string Status { get; init; }

    /// <summary>Optional event description.</summary>
    public string? Description { get; init; }

    /// <summary>Optional carrier-reported event location.</summary>
    public string? Location { get; init; }

    /// <summary>Carrier timestamp for the event.</summary>
    public DateTimeOffset OccurredAtUtc { get; init; }
}

/// <summary>Reports whether the carrier event was processed or was an idempotent duplicate.</summary>
public sealed record CarrierWebhookResponse(bool Duplicate, bool Processed);

[ApiController]
[AllowAnonymous]
[Route("api/v1/shipping/webhooks/{provider}")]
public sealed class CarrierWebhooksController(
    IConfiguration configuration,
    IShippingService shippingService,
    ILogger<CarrierWebhooksController> logger) : ControllerBase
{
    [HttpPost]
    [RequestSizeLimit(32768)]
    public async Task<ActionResult<CarrierWebhookResponse>> Receive(
        string provider,
        [FromHeader(Name = "X-Carrier-Signature")] string? signature,
        CancellationToken cancellationToken)
    {
        var normalizedProvider = provider.Trim().ToLowerInvariant();
        if (normalizedProvider.Length is 0 or > 80 ||
            normalizedProvider.Any(character =>
                !char.IsAsciiLetterOrDigit(character) && character is not '-' and not '_'))
        {
            return BadRequest("Carrier provider name is invalid.");
        }

        var secret = configuration[$"Shipping:Providers:{normalizedProvider}:WebhookSecret"];
        if (string.IsNullOrWhiteSpace(secret))
        {
            return StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                "Carrier webhook integration is not configured.");
        }

        if (string.IsNullOrWhiteSpace(signature))
        {
            return Unauthorized();
        }

        using var reader = new StreamReader(
            Request.Body,
            Encoding.UTF8,
            detectEncodingFromByteOrderMarks: false,
            leaveOpen: true);
        var rawBody = await reader.ReadToEndAsync(cancellationToken);
        if (Encoding.UTF8.GetByteCount(rawBody) > 32768)
        {
            return StatusCode(StatusCodes.Status413PayloadTooLarge);
        }

        byte[] suppliedSignature;
        try
        {
            suppliedSignature = Convert.FromHexString(signature.Trim());
        }
        catch (FormatException)
        {
            return Unauthorized();
        }

        var expectedSignature = HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(secret),
            Encoding.UTF8.GetBytes(rawBody));
        if (suppliedSignature.Length != expectedSignature.Length ||
            !CryptographicOperations.FixedTimeEquals(suppliedSignature, expectedSignature))
        {
            logger.LogWarning("Rejected carrier webhook with an invalid signature for provider {Provider}.", normalizedProvider);
            return Unauthorized();
        }

        CarrierWebhookRequest? request;
        try
        {
            request = JsonSerializer.Deserialize<CarrierWebhookRequest>(
                rawBody,
                new JsonSerializerOptions(JsonSerializerDefaults.Web));
        }
        catch (JsonException)
        {
            return BadRequest("Carrier webhook body is not valid JSON.");
        }

        if (request is null ||
            string.IsNullOrWhiteSpace(request.EventId) ||
            request.EventId.Length > 160 ||
            string.IsNullOrWhiteSpace(request.TrackingNumber) ||
            request.TrackingNumber.Length > 120 ||
            request.Description?.Length > 500 ||
            request.Location?.Length > 200 ||
            request.OccurredAtUtc == default ||
            request.OccurredAtUtc > DateTimeOffset.UtcNow.AddMinutes(5))
        {
            return BadRequest("Carrier event fields are missing or outside their allowed limits.");
        }

        var status = NormalizeCarrierStatus(request.Status);
        if (status is null)
        {
            return BadRequest("Carrier status must represent processing, shipped/in-transit, or delivered.");
        }

        try
        {
            var result = await shippingService.ProcessCarrierEventAsync(
                new CarrierShipmentEvent(
                    normalizedProvider,
                    request.EventId.Trim(),
                    request.TrackingNumber.Trim(),
                    status,
                    request.Description,
                    request.Location,
                    request.OccurredAtUtc),
                cancellationToken);
            return Ok(new CarrierWebhookResponse(result.Duplicate, result.Processed));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(exception.Message);
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(exception.Message);
        }
    }

    private static string? NormalizeCarrierStatus(string? status)
    {
        if (string.IsNullOrWhiteSpace(status))
        {
            return null;
        }

        return status.Trim().ToLowerInvariant() switch
        {
            "processing" or "picked_up" or "picked-up" => "Processing",
            "shipped" or "in_transit" or "in-transit" or "out_for_delivery" => "Shipped",
            "delivered" => "Delivered",
            _ => null
        };
    }
}
