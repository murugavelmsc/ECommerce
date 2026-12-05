using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shop.Application.Abstractions;
using Shop.Infrastructure.Payments;
using Shop.WebApi.Security;

namespace Shop.WebApi.Controllers;

public sealed record RazorpayCallbackRequest(
    string RazorpayPaymentLinkId,
    string RazorpayPaymentLinkReferenceId,
    string RazorpayPaymentLinkStatus,
    string RazorpayPaymentId,
    string RazorpaySignature);

[ApiController]
[Route("api/v1")]
public sealed class PaymentsController(IPaymentService paymentService, GuestCartIdentity guestCartIdentity) : ControllerBase
{
    [HttpPost("payments")]
    public async Task<ActionResult<PaymentDto>> Initiate(
        [FromBody] InitiatePaymentRequest request,
        CancellationToken cancellationToken)
    {
        var authenticatedCustomerId = GetAuthenticatedCustomerId();
        if (authenticatedCustomerId is null && !guestCartIdentity.HasTrustedOrigin(HttpContext)) return Forbid();
        var customerId = authenticatedCustomerId ?? guestCartIdentity.GetCustomerId(HttpContext);
        if (customerId is null || customerId == Guid.Empty)
        {
            return BadRequest("Customer id is required.");
        }

        try
        {
            var payment = await paymentService.InitiateAsync(
                request.OrderId,
                customerId.Value,
                cancellationToken);
            return Ok(payment);
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (PaymentProviderException exception)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, exception.Message);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(exception.Message);
        }
    }

    [Authorize]
    [HttpGet("payments/{id:guid}")]
    public async Task<ActionResult<PaymentDto>> GetPayment(Guid id, CancellationToken cancellationToken)
    {
        if (User.IsInRole("Admin"))
        {
            var adminPayment = await paymentService.GetAsync(id, null, cancellationToken);
            return adminPayment is null ? NotFound() : Ok(adminPayment);
        }

        var customerId = GetAuthenticatedCustomerId();
        if (!customerId.HasValue)
        {
            return Unauthorized();
        }

        var payment = await paymentService.GetAsync(id, customerId, cancellationToken);
        return payment is null ? NotFound() : Ok(payment);
    }

    [AllowAnonymous]
    [HttpPost("payments/razorpay/confirm")]
    public async Task<ActionResult<PaymentDto>> ConfirmRazorpayCallback(
        [FromBody] RazorpayCallbackRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var payment = await paymentService.ConfirmCallbackAsync(
                request.RazorpayPaymentLinkId,
                request.RazorpayPaymentLinkReferenceId,
                request.RazorpayPaymentLinkStatus,
                request.RazorpayPaymentId,
                request.RazorpaySignature,
                cancellationToken);
            return Ok(payment);
        }
        catch (UnauthorizedAccessException exception)
        {
            return Unauthorized(exception.Message);
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (PaymentProviderException exception)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, exception.Message);
        }
        catch (InvalidOperationException exception)
        {
            return BadRequest(exception.Message);
        }
    }

    [AllowAnonymous]
    [HttpPost("payments/webhooks/{provider}")]
    [RequestSizeLimit(65536)]
    public async Task<ActionResult<PaymentWebhookResult>> ReceiveWebhook(
        string provider,
        [FromHeader(Name = "X-Razorpay-Event-Id")] string? eventId,
        [FromHeader(Name = "X-Razorpay-Signature")] string? signature,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(eventId) || string.IsNullOrWhiteSpace(signature))
        {
            return BadRequest("Razorpay event id and signature headers are required.");
        }

        using var reader = new StreamReader(Request.Body);
        var payload = await reader.ReadToEndAsync(cancellationToken);
        try
        {
            var result = await paymentService.ProcessWebhookAsync(
                provider,
                eventId,
                signature,
                payload,
                cancellationToken);
            return Ok(result);
        }
        catch (UnauthorizedAccessException exception)
        {
            return Unauthorized(exception.Message);
        }
        catch (InvalidOperationException exception)
        {
            return BadRequest(exception.Message);
        }
        catch (PaymentProviderException exception)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, exception.Message);
        }
    }

    private Guid? GetAuthenticatedCustomerId() =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var customerId)
            ? customerId
            : null;
}

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/admin/payments")]
public sealed class AdminPaymentsController(
    IPaymentService paymentService,
    IAuditLogService auditLogService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<PaymentDto>>> GetRecentPayments(
        CancellationToken cancellationToken)
    {
        return Ok(await paymentService.GetRecentPaymentsAsync(cancellationToken));
    }

    [HttpPost("{id:guid}/refund")]
    public async Task<ActionResult<RefundOutcome>> Refund(
        Guid id,
        [FromBody] RefundPaymentRequest request,
        CancellationToken cancellationToken)
    {
        var actorId = Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var parsedId)
            ? parsedId
            : Guid.Empty;
        try
        {
            var result = await paymentService.RefundAsync(
                id,
                request.Amount,
                request.Reason,
                actorId == Guid.Empty ? null : actorId,
                cancellationToken);
            await auditLogService.WriteAsync(
                new AuditLogEntry(
                    actorId == Guid.Empty ? null : actorId,
                    User.FindFirstValue(ClaimTypes.Email) ?? string.Empty,
                    User.FindFirstValue(ClaimTypes.Role) ?? "Admin",
                    "PaymentRefundRequested",
                    "Payment",
                    id.ToString(),
                    $"Refund requested for {result.Payment.Currency} {request.Amount:F2}; status {result.Payment.Status}.",
                    HttpContext.Connection.RemoteIpAddress?.ToString()),
                cancellationToken);
            return Ok(result);
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (PaymentProviderException exception)
        {
            await auditLogService.WriteAsync(
                new AuditLogEntry(
                    actorId == Guid.Empty ? null : actorId,
                    User.FindFirstValue(ClaimTypes.Email) ?? string.Empty,
                    User.FindFirstValue(ClaimTypes.Role) ?? "Admin",
                    "PaymentRefundOutcomeUnconfirmed",
                    "Payment",
                    id.ToString(),
                    $"Refund request for {request.Amount:F2} requires provider follow-up: {exception.Message}",
                    HttpContext.Connection.RemoteIpAddress?.ToString()),
                cancellationToken);
            return StatusCode(StatusCodes.Status503ServiceUnavailable, exception.Message);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(exception.Message);
        }
    }

    [HttpPost("reconciliation")]
    public async Task<ActionResult<PaymentReconciliationDto>> Reconcile(
        CancellationToken cancellationToken)
    {
        try
        {
            var result = await paymentService.ReconcileAsync(cancellationToken);
            await auditLogService.WriteAsync(
                new AuditLogEntry(
                    Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId) ? actorId : null,
                    User.FindFirstValue(ClaimTypes.Email) ?? string.Empty,
                    User.FindFirstValue(ClaimTypes.Role) ?? "Admin",
                    "PaymentReconciliationRun",
                    "PaymentReconciliationRun",
                    result.RunId.ToString(),
                    result.Summary ?? result.Status,
                    HttpContext.Connection.RemoteIpAddress?.ToString()),
                cancellationToken);
            return Ok(result);
        }
        catch (PaymentProviderException exception)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, exception.Message);
        }
    }
}
