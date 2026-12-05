using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shop.Application.Abstractions;
using Shop.Infrastructure.Payments;

namespace Shop.WebApi.Controllers;

[ApiController]
[Authorize(Roles = "Customer")]
[Route("api/v1/returns")]
public sealed class ReturnsController(IReturnService returnService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ReturnRequestDto>>> GetMine(CancellationToken cancellationToken)
    {
        if (!TryGetCustomerId(out var customerId))
        {
            return Unauthorized();
        }

        return Ok(await returnService.GetCustomerRequestsAsync(customerId, cancellationToken));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ReturnRequestDto>> Get(Guid id, CancellationToken cancellationToken)
    {
        if (!TryGetCustomerId(out var customerId))
        {
            return Unauthorized();
        }

        var request = await returnService.GetAsync(id, customerId, cancellationToken);
        return request is null ? NotFound() : Ok(request);
    }

    [HttpPost]
    public async Task<ActionResult<ReturnRequestDto>> Create(
        [FromBody] CreateReturnRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetCustomerId(out var customerId))
        {
            return Unauthorized();
        }

        try
        {
            var created = await returnService.CreateAsync(customerId, request, cancellationToken);
            return CreatedAtAction(nameof(Get), new { id = created.Id }, created);
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (ArgumentException exception)
        {
            return BadRequest(exception.Message);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(exception.Message);
        }
    }

    private bool TryGetCustomerId(out Guid customerId) =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out customerId);
}

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/admin/returns")]
public sealed class AdminReturnsController(
    IReturnService returnService,
    IAuditLogService auditLogService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ReturnRequestDto>>> Get(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return Ok(await returnService.GetAdminRequestsAsync(page, pageSize, cancellationToken));
        }
        catch (ArgumentOutOfRangeException exception)
        {
            return BadRequest(exception.Message);
        }
    }

    [HttpPatch("{id:guid}/decision")]
    public async Task<ActionResult<ReturnRequestDto>> Decide(
        Guid id,
        [FromBody] ReturnDecisionRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetActorId(out var actorId))
        {
            return Unauthorized();
        }

        try
        {
            var result = await returnService.ReviewAsync(
                id,
                request.Approve,
                request.Note,
                actorId,
                cancellationToken);
            await WriteAuditAsync(
                actorId,
                request.Approve ? "ReturnApproved" : "ReturnRejected",
                id,
                request.Note,
                cancellationToken);
            return Ok(result);
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (ArgumentException exception)
        {
            return BadRequest(exception.Message);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(exception.Message);
        }
    }

    [HttpPost("{id:guid}/inspection")]
    public async Task<ActionResult<ReturnRequestDto>> Inspect(
        Guid id,
        [FromBody] ReturnInspectionRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetActorId(out var actorId))
        {
            return Unauthorized();
        }

        try
        {
            var result = await returnService.InspectAsync(id, request, actorId, cancellationToken);
            await WriteAuditAsync(actorId, "ReturnInspected", id, request.Note, cancellationToken);
            return Ok(result);
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (ArgumentException exception)
        {
            return BadRequest(exception.Message);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(exception.Message);
        }
    }

    [HttpPost("{id:guid}/refund")]
    public async Task<ActionResult<ReturnRequestDto>> Refund(Guid id, CancellationToken cancellationToken)
    {
        if (!TryGetActorId(out var actorId))
        {
            return Unauthorized();
        }

        try
        {
            var result = await returnService.RefundAsync(id, actorId, cancellationToken);
            await WriteAuditAsync(actorId, "ReturnRefundInitiated", id, result.Status, cancellationToken);
            return Ok(result);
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

    private bool TryGetActorId(out Guid actorId) =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out actorId);

    private Task WriteAuditAsync(
        Guid actorId,
        string action,
        Guid requestId,
        string details,
        CancellationToken cancellationToken) =>
        auditLogService.WriteAsync(
            new AuditLogEntry(
                actorId,
                User.FindFirstValue(ClaimTypes.Email) ?? string.Empty,
                "Admin",
                action,
                "ReturnRequest",
                requestId.ToString(),
                details,
                HttpContext.Connection.RemoteIpAddress?.ToString()),
            cancellationToken);
}

public sealed record ReturnDecisionRequest(bool Approve, string Note);
