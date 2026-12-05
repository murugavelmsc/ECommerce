using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Shop.Application.Abstractions;
using Shop.WebApi.Security;

namespace Shop.WebApi.Controllers;

[ApiController]
[Route("api/v1")]
public class OrdersController : ControllerBase
{
    private readonly ICheckoutService _checkoutService;
    private readonly IAuditLogService _auditLogService;
    private readonly IConfiguration _configuration;
    private readonly GuestCartIdentity _guestCartIdentity;

    public OrdersController(
        ICheckoutService checkoutService,
        IAuditLogService auditLogService,
        IConfiguration configuration,
        GuestCartIdentity guestCartIdentity)
    {
        _checkoutService = checkoutService;
        _auditLogService = auditLogService;
        _configuration = configuration;
        _guestCartIdentity = guestCartIdentity;
    }

    [HttpPost("orders")]
    public async Task<ActionResult<OrderSummaryDto>> CreateOrder(
        [FromBody] CheckoutRequest request,
        [FromHeader(Name = "Idempotency-Key")] string? idempotencyKey,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.PaymentMethod))
        {
            return BadRequest("A payment method is required.");
        }

        var paymentMethod = request.PaymentMethod.Trim().ToLowerInvariant() switch
        {
            "upi" => "UPI",
            "card" => "Card",
            "netbanking" => "NetBanking",
            "online" or "razorpay" => "Razorpay",
            "cashondelivery" or "cash-on-delivery" => "CashOnDelivery",
            _ => null
        };
        if (paymentMethod is null)
        {
            return BadRequest("Payment method must be Online or CashOnDelivery.");
        }

        if (paymentMethod != "CashOnDelivery" &&
            (string.IsNullOrWhiteSpace(_configuration["Payments:Razorpay:KeyId"]) ||
             string.IsNullOrWhiteSpace(_configuration["Payments:Razorpay:KeySecret"]) ||
             string.IsNullOrWhiteSpace(_configuration["Payments:Razorpay:WebhookSecret"])))
        {
            return StatusCode(
                StatusCodes.Status503ServiceUnavailable,
                "Online payments are not configured. Choose cash on delivery or contact the store.");
        }

        var customerId = GetAuthenticatedCustomerId();
        var isGuestCheckout = customerId is null;
        if (customerId is null)
        {
            if (!_guestCartIdentity.HasTrustedOrigin(HttpContext)) return Forbid();
            customerId = _guestCartIdentity.GetCustomerId(HttpContext);
            if (customerId is null) return Forbid();
        }

        if (customerId.HasValue && User.IsInRole("Customer") && !request.AddressId.HasValue)
        {
            return BadRequest("Choose a saved delivery address before placing an account order.");
        }
        if (isGuestCheckout && string.IsNullOrWhiteSpace(request.CountryCode))
        {
            return BadRequest("Destination country code is required for guest checkout.");
        }

        var checkoutRequest = request with
        {
            CustomerId = customerId!.Value,
            PaymentProvider = paymentMethod == "CashOnDelivery" ? "Pay on delivery" : "Razorpay",
            PaymentMethod = paymentMethod,
            IdempotencyKey = idempotencyKey
        };
        try
        {
            var order = await _checkoutService.PlaceOrderAsync(checkoutRequest, cancellationToken);
            if (!order.WasIdempotentReplay)
            {
                await _auditLogService.WriteAsync(
                new AuditLogEntry(
                    customerId,
                    order.Email,
                    isGuestCheckout ? "Guest" : User.FindFirstValue(ClaimTypes.Role) ?? "Customer",
                    "OrderPlaced",
                    "Order",
                    order.OrderId.ToString(),
                    $"Placed order {order.OrderNumber} for {order.Currency} {order.TotalAmount:F2}.",
                    HttpContext.Connection.RemoteIpAddress?.ToString()),
                cancellationToken);
            }

            return isGuestCheckout
                ? Ok(order)
                : CreatedAtAction(nameof(GetOrder), new { id = order.OrderId }, order);
        }
        catch (IdempotencyKeyConflictException exception)
        {
            return Conflict(exception.Message);
        }
        catch (InvalidOperationException exception)
        {
            return BadRequest(exception.Message);
        }
    }

    [Authorize]
    [HttpGet("orders")]
    public async Task<ActionResult<IReadOnlyList<OrderSummaryDto>>> GetOrders(
        CancellationToken cancellationToken)
    {
        var customerId = GetAuthenticatedCustomerId();
        if (customerId is null)
        {
            return Unauthorized();
        }

        var orders = await _checkoutService.GetOrdersAsync(customerId.Value, cancellationToken);
        return Ok(orders);
    }

    [Authorize]
    [HttpGet("orders/{id:guid}")]
    public async Task<ActionResult<OrderSummaryDto>> GetOrder(Guid id, CancellationToken cancellationToken)
    {
        var customerId = GetAuthenticatedCustomerId();
        var isAdmin = User.IsInRole("Admin");
        if (!isAdmin && customerId is null)
        {
            return Unauthorized();
        }

        var order = isAdmin
            ? await _checkoutService.GetOrderAsync(id, cancellationToken)
            : await _checkoutService.GetOrderAsync(id, customerId!.Value, cancellationToken);
        return order is null ? NotFound() : Ok(order);
    }

    [Authorize]
    [HttpGet("orders/{id:guid}/shipments")]
    public async Task<ActionResult<IReadOnlyList<OrderShipmentDto>>> GetOrderShipments(
        Guid id,
        CancellationToken cancellationToken)
    {
        var customerId = GetAuthenticatedCustomerId();
        if (!User.IsInRole("Admin") && customerId is null)
        {
            return Unauthorized();
        }

        var order = User.IsInRole("Admin")
            ? await _checkoutService.GetOrderAsync(id, cancellationToken)
            : await _checkoutService.GetOrderAsync(id, customerId!.Value, cancellationToken);
        return order is null ? NotFound() : Ok(order.Shipments);
    }

    [Authorize]
    [HttpPost("orders/{id:guid}/cancel")]
    public async Task<ActionResult<OrderSummaryDto>> CancelOrder(Guid id, CancellationToken cancellationToken)
    {
        var customerId = GetAuthenticatedCustomerId();
        if (customerId is null)
        {
            return Unauthorized();
        }

        try
        {
            var order = await _checkoutService.CancelOrderAsync(id, customerId.Value, cancellationToken);
            await _auditLogService.WriteAsync(
                new AuditLogEntry(
                    customerId,
                    User.FindFirstValue(ClaimTypes.Email) ?? string.Empty,
                    User.FindFirstValue(ClaimTypes.Role) ?? "Customer",
                    "OrderCancelled",
                    "Order",
                    id.ToString(),
                    $"Cancelled order {order.OrderNumber}.",
                    HttpContext.Connection.RemoteIpAddress?.ToString()),
                cancellationToken);
            return Ok(order);
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(exception.Message);
        }
    }

    private Guid? GetAuthenticatedCustomerId()
    {
        return Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var customerId)
            ? customerId
            : null;
    }

}
