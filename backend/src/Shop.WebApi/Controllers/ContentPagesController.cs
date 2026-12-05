using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Shop.Application.Abstractions;

namespace Shop.WebApi.Controllers;

[ApiController]
[Route("api/v1/content/pages")]
public sealed class ContentPagesController(IContentManagementService contentService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ContentPageDto>>> GetPublished(CancellationToken cancellationToken)
    {
        return Ok(await contentService.GetPublicPagesAsync(cancellationToken));
    }

    [HttpGet("{slug}")]
    public async Task<ActionResult<ContentPageDto>> GetPublished(string slug, CancellationToken cancellationToken)
    {
        var page = await contentService.GetPublicPageAsync(slug, cancellationToken);
        return page is null ? NotFound() : Ok(page);
    }
}

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/admin/content/pages")]
public sealed class AdminContentPagesController(
    IContentManagementService contentService,
    IAuditLogService auditLogService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ContentPageDto>>> Get(CancellationToken cancellationToken)
    {
        return Ok(await contentService.GetAdminPagesAsync(cancellationToken));
    }

    [HttpGet("{id:guid}")]
    public async Task<ActionResult<ContentPageDto>> Get(Guid id, CancellationToken cancellationToken)
    {
        var page = await contentService.GetAdminPageAsync(id, cancellationToken);
        return page is null ? NotFound() : Ok(page);
    }

    [HttpGet("{id:guid}/history")]
    public async Task<ActionResult<IReadOnlyList<ContentPageVersionDto>>> History(Guid id, CancellationToken cancellationToken)
    {
        return Ok(await contentService.GetHistoryAsync(id, cancellationToken));
    }

    [HttpPost]
    public async Task<ActionResult<ContentPageDto>> Create(
        [FromBody] SaveContentPageRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetActorId(out var actorId))
        {
            return Unauthorized();
        }

        try
        {
            var page = await contentService.CreateAsync(request, actorId, cancellationToken);
            await WriteAuditAsync(actorId, "ContentPageCreated", page.Id, request.ChangeReason, cancellationToken);
            return CreatedAtAction(nameof(Get), new { id = page.Id }, page);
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

    [HttpPut("{id:guid}")]
    public async Task<ActionResult<ContentPageDto>> Update(
        Guid id,
        [FromBody] SaveContentPageRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetActorId(out var actorId))
        {
            return Unauthorized();
        }

        try
        {
            var page = await contentService.UpdateAsync(id, request, actorId, cancellationToken);
            if (page is null)
            {
                return NotFound();
            }

            await WriteAuditAsync(actorId, "ContentPageUpdated", page.Id, request.ChangeReason, cancellationToken);
            return Ok(page);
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

    [HttpPost("{id:guid}/rollback/{version:int}")]
    public async Task<ActionResult<ContentPageDto>> Rollback(
        Guid id,
        int version,
        [FromBody] ContentRollbackRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetActorId(out var actorId))
        {
            return Unauthorized();
        }

        try
        {
            var page = await contentService.RollbackAsync(id, version, actorId, request.Reason, cancellationToken);
            if (page is null)
            {
                return NotFound();
            }

            await WriteAuditAsync(actorId, "ContentPageRolledBack", page.Id, request.Reason, cancellationToken);
            return Ok(page);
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
        Guid.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out actorId);

    private Task WriteAuditAsync(Guid actorId, string action, Guid pageId, string reason, CancellationToken cancellationToken) =>
        auditLogService.WriteAsync(new AuditLogEntry(
            actorId,
            User.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value ?? string.Empty,
            "Admin",
            action,
            "ContentPage",
            pageId.ToString(),
            reason,
            HttpContext.Connection.RemoteIpAddress?.ToString()), cancellationToken);
}

/// <summary>Reason required when reverting a content page to a prior version.</summary>
public sealed record ContentRollbackRequest(string Reason);
