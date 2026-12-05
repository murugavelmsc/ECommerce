using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shop.Application.Abstractions;

namespace Shop.WebApi.Controllers;

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/admin/notifications")]
public sealed class AdminNotificationsController(
    INotificationManagementService notificationService,
    IAuditLogService auditLogService) : ControllerBase
{
    [HttpGet("templates")]
    public async Task<ActionResult<IReadOnlyList<NotificationTemplateDto>>> GetTemplates(
        CancellationToken cancellationToken)
    {
        return Ok(await notificationService.GetTemplatesAsync(cancellationToken));
    }

    [HttpPut("templates/{key}")]
    public async Task<ActionResult<NotificationTemplateDto>> UpdateTemplate(
        string key,
        [FromBody] UpdateNotificationTemplateRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var template = await notificationService.UpdateTemplateAsync(key, request, cancellationToken);
            if (template is null)
            {
                return NotFound();
            }

            await WriteAuditAsync(
                "NotificationTemplateUpdated",
                template.Key,
                $"Updated notification template '{template.Key}' and set enabled={template.IsEnabled}.",
                cancellationToken);
            return Ok(template);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(exception.Message);
        }
    }

    [HttpGet("delivery-logs")]
    public async Task<ActionResult<IReadOnlyList<NotificationDeliveryLogDto>>> GetDeliveryLogs(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        [FromQuery] string? status = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            return Ok(await notificationService.GetDeliveryLogsAsync(page, pageSize, status, cancellationToken));
        }
        catch (ArgumentOutOfRangeException exception)
        {
            return BadRequest(exception.Message);
        }
    }

    [HttpPost("jobs/{jobId:guid}/retry")]
    public async Task<IActionResult> Retry(Guid jobId, CancellationToken cancellationToken)
    {
        try
        {
            if (!await notificationService.RetryAsync(jobId, cancellationToken))
            {
                return NotFound();
            }

            await WriteAuditAsync(
                "NotificationRetryRequested",
                jobId.ToString(),
                "Admin requested notification delivery retry.",
                cancellationToken);
            return Accepted();
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(exception.Message);
        }
    }

    private Task WriteAuditAsync(
        string action,
        string entityId,
        string details,
        CancellationToken cancellationToken) =>
        auditLogService.WriteAsync(
            new AuditLogEntry(
                Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var actorId) ? actorId : null,
                User.FindFirstValue(ClaimTypes.Email) ?? string.Empty,
                "Admin",
                action,
                "Notification",
                entityId,
                details,
                HttpContext.Connection.RemoteIpAddress?.ToString()),
            cancellationToken);
}
