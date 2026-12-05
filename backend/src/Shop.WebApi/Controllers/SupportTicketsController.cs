using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shop.Application.Abstractions;

namespace Shop.WebApi.Controllers;

[ApiController]
[Authorize(Roles = "Customer")]
[Route("api/v1/support/tickets")]
public sealed class SupportTicketsController(ISupportService supportService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<SupportTicketDto>>> GetMine(CancellationToken cancellationToken)
    {
        if (!TryGetActorId(out var customerId))
        {
            return Unauthorized();
        }

        return Ok(await supportService.GetCustomerTicketsAsync(customerId, cancellationToken));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<SupportTicketDto>> Get(Guid id, CancellationToken cancellationToken)
    {
        if (!TryGetActorId(out var customerId))
        {
            return Unauthorized();
        }

        var ticket = await supportService.GetCustomerTicketAsync(id, customerId, cancellationToken);
        return ticket is null ? NotFound() : Ok(ticket);
    }

    [HttpPost]
    public async Task<ActionResult<SupportTicketDto>> Create(
        [FromBody] CreateSupportTicketRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetActorId(out var customerId))
        {
            return Unauthorized();
        }

        try
        {
            var ticket = await supportService.CreateAsync(customerId, request, cancellationToken);
            return CreatedAtAction(nameof(Get), new { id = ticket.Id }, ticket);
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

    [HttpPost("{id:guid}/messages")]
    public async Task<ActionResult<SupportTicketDto>> AddMessage(
        Guid id,
        [FromBody] CreateSupportMessageRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetActorId(out var customerId))
        {
            return Unauthorized();
        }

        try
        {
            return Ok(await supportService.AddCustomerMessageAsync(id, customerId, request.Body, cancellationToken));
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

    private bool TryGetActorId(out Guid actorId) =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out actorId);
}

[ApiController]
[Authorize(Roles = "Admin,Support")]
[Route("api/v1/admin/support")]
public sealed class AdminSupportController(
    ISupportService supportService,
    IAuditLogService auditLogService) : ControllerBase
{
    [HttpGet("tickets")]
    public async Task<ActionResult<IReadOnlyList<SupportTicketDto>>> SearchTickets(
        [FromQuery] string? query,
        [FromQuery] string? status,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return Ok(await supportService.SearchTicketsAsync(query, status, page, pageSize, cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(exception.Message);
        }
    }

    [HttpGet("tickets/{id:guid}")]
    public async Task<ActionResult<SupportTicketDto>> GetTicket(Guid id, CancellationToken cancellationToken)
    {
        var ticket = await supportService.GetStaffTicketAsync(id, cancellationToken);
        return ticket is null ? NotFound() : Ok(ticket);
    }

    [HttpGet("orders")]
    public async Task<ActionResult<IReadOnlyList<SupportOrderSearchDto>>> SearchOrders(
        [FromQuery] string query,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return Ok(await supportService.SearchOrdersAsync(query, page, pageSize, cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(exception.Message);
        }
    }

    [HttpPatch("tickets/{id:guid}")]
    public async Task<ActionResult<SupportTicketDto>> Update(
        Guid id,
        [FromBody] UpdateSupportTicketRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetActorId(out var actorId))
        {
            return Unauthorized();
        }

        try
        {
            var ticket = await supportService.UpdateTicketAsync(
                id, actorId, request.AssignedToId, request.Status, request.Priority, request.Escalate, cancellationToken);
            await WriteAuditAsync(
                actorId,
                "SupportTicketUpdated",
                id,
                $"Status={ticket.Status}; Priority={ticket.Priority}; AssignedToId={ticket.AssignedToId}; Escalated={ticket.EscalatedAtUtc is not null}.",
                cancellationToken);
            return Ok(ticket);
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

    [HttpPost("tickets/{id:guid}/messages")]
    public async Task<ActionResult<SupportTicketDto>> AddStaffMessage(
        Guid id,
        [FromBody] AddStaffSupportMessageRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetActorId(out var actorId))
        {
            return Unauthorized();
        }

        try
        {
            var role = User.FindFirstValue(ClaimTypes.Role) ?? string.Empty;
            var ticket = await supportService.AddStaffMessageAsync(
                id, actorId, role, request.Body, request.IsInternal, cancellationToken);
            await WriteAuditAsync(
                actorId,
                request.IsInternal ? "SupportInternalNoteAdded" : "SupportReplySent",
                id,
                request.IsInternal ? "Support agent added an internal note." : "Support agent sent a customer-visible reply.",
                cancellationToken);
            return Ok(ticket);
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

    private bool TryGetActorId(out Guid actorId) =>
        Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out actorId);

    private Task WriteAuditAsync(
        Guid actorId,
        string action,
        Guid ticketId,
        string details,
        CancellationToken cancellationToken) =>
        auditLogService.WriteAsync(new AuditLogEntry(
            actorId,
            User.FindFirstValue(ClaimTypes.Email) ?? string.Empty,
            User.FindFirstValue(ClaimTypes.Role) ?? "Support",
            action,
            "SupportTicket",
            ticketId.ToString(),
            details,
            HttpContext.Connection.RemoteIpAddress?.ToString()), cancellationToken);
}

/// <summary>Assignment and lifecycle fields updated by authorized support staff.</summary>
public sealed record UpdateSupportTicketRequest(
    Guid? AssignedToId,
    string? Status,
    string? Priority,
    bool Escalate);

/// <summary>Message posted by authorized support staff.</summary>
public sealed record AddStaffSupportMessageRequest(string Body, bool IsInternal);
