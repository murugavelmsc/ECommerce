using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shop.Application.Abstractions;
using Shop.Domain.Entities;

namespace Shop.WebApi.Controllers;

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/admin")]
public sealed class AdminSecurityController(
    ISecurityEventService securityEventService,
    IAuditLogService auditLogService) : ControllerBase
{
    [HttpGet("security-events")]
    public async Task<ActionResult<SecurityEventPage>> GetSecurityEvents(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        [FromQuery] string? eventType = null,
        [FromQuery] DateTimeOffset? fromUtc = null,
        [FromQuery] DateTimeOffset? toUtc = null,
        CancellationToken cancellationToken = default)
    {
        if (!IsValidQuery(page, pageSize, fromUtc, toUtc) || eventType?.Length > 80)
        {
            return BadRequest("Page, page size, and UTC date range are invalid.");
        }

        return Ok(await securityEventService.GetPageAsync(
            page,
            pageSize,
            eventType?.Trim(),
            fromUtc,
            toUtc,
            cancellationToken));
    }

    [HttpGet("security-events/export")]
    public async Task<IActionResult> ExportSecurityEvents(
        [FromQuery] string? eventType = null,
        [FromQuery] DateTimeOffset? fromUtc = null,
        [FromQuery] DateTimeOffset? toUtc = null,
        CancellationToken cancellationToken = default)
    {
        if (!IsValidQuery(1, 1, fromUtc, toUtc) || eventType?.Length > 80)
        {
            return BadRequest("UTC date range is invalid.");
        }

        var items = await securityEventService.GetForExportAsync(
            eventType?.Trim(),
            fromUtc,
            toUtc,
            cancellationToken);
        if (items.Count > 10_000)
        {
            return BadRequest("Security event exports are limited to 10,000 rows; narrow the date range.");
        }

        await RecordExportAsync(
            "SecurityEventsExported",
            items.Count,
            cancellationToken);
        var rows = new List<string>
        {
            "OccurredAtUtc,EventType,ActorId,Outcome,Details,IpAddress,CorrelationId"
        };
        rows.AddRange(items.Select(item => string.Join(",",
            Csv(item.OccurredAtUtc.ToString("O")),
            Csv(item.EventType),
            Csv(item.ActorId?.ToString()),
            Csv(item.Outcome),
            Csv(item.Details),
            Csv(item.IpAddress),
            Csv(item.CorrelationId))));
        return File(
            System.Text.Encoding.UTF8.GetBytes(string.Join("\r\n", rows)),
            "text/csv",
            $"security-events-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}.csv");
    }

    [HttpGet("audit-logs/export")]
    public async Task<IActionResult> ExportAuditLogs(
        [FromQuery] string? action = null,
        [FromQuery] string? entityType = null,
        [FromQuery] string? actorEmail = null,
        [FromQuery] string? entityId = null,
        [FromQuery] DateTimeOffset? fromUtc = null,
        [FromQuery] DateTimeOffset? toUtc = null,
        CancellationToken cancellationToken = default)
    {
        if (!IsValidQuery(1, 1, fromUtc, toUtc) ||
            action?.Length > 100 || entityType?.Length > 100 ||
            actorEmail?.Length > 320 || entityId?.Length > 100)
        {
            return BadRequest("UTC date range is invalid.");
        }

        var items = await auditLogService.GetForExportAsync(
            action?.Trim(),
            entityType?.Trim(),
            actorEmail?.Trim(),
            entityId?.Trim(),
            fromUtc,
            toUtc,
            cancellationToken);
        if (items.Count > 10_000)
        {
            return BadRequest("Audit exports are limited to 10,000 rows; narrow the date range.");
        }

        await RecordExportAsync(
            "AuditLogsExported",
            items.Count,
            cancellationToken);
        var rows = new List<string>
        {
            "OccurredAtUtc,ActorId,ActorEmail,ActorRole,Action,EntityType,EntityId,Details,IpAddress,CorrelationId"
        };
        rows.AddRange(items.Select(item => string.Join(",",
            Csv(item.OccurredAtUtc.ToString("O")),
            Csv(item.ActorId?.ToString()),
            Csv(item.ActorEmail),
            Csv(item.ActorRole),
            Csv(item.Action),
            Csv(item.EntityType),
            Csv(item.EntityId),
            Csv(item.Details),
            Csv(item.IpAddress),
            Csv(item.CorrelationId))));
        return File(
            System.Text.Encoding.UTF8.GetBytes(string.Join("\r\n", rows)),
            "text/csv",
            $"audit-logs-{DateTimeOffset.UtcNow:yyyyMMddHHmmss}.csv");
    }

    private static bool IsValidQuery(
        int page,
        int pageSize,
        DateTimeOffset? fromUtc,
        DateTimeOffset? toUtc)
    {
        if (page < 1 || page > 1_000_000 || pageSize is < 1 or > 100)
        {
            return false;
        }

        if (fromUtc.HasValue && toUtc.HasValue)
        {
            var range = toUtc.Value - fromUtc.Value;
            return range > TimeSpan.Zero && range <= TimeSpan.FromDays(366);
        }

        return true;
    }

    private static string Csv(string? value)
    {
        var safeValue = value ?? string.Empty;
        var firstContent = safeValue.TrimStart();
        if (firstContent.Length > 0 &&
            firstContent[0] is '=' or '+' or '-' or '@' or '\t' or '\r')
        {
            safeValue = "'" + safeValue;
        }

        return $"\"{safeValue.Replace("\"", "\"\"", StringComparison.Ordinal)}\"";
    }

    private Task RecordExportAsync(
        string action,
        int rowCount,
        CancellationToken cancellationToken)
    {
        var actorId = Guid.TryParse(
            User.FindFirstValue(ClaimTypes.NameIdentifier),
            out var parsedActorId)
            ? parsedActorId
            : (Guid?)null;
        return auditLogService.WriteAsync(
            new AuditLogEntry(
                actorId,
                User.FindFirstValue(ClaimTypes.Email) ?? string.Empty,
                User.FindFirstValue(ClaimTypes.Role) ?? "Admin",
                action,
                "AuditData",
                string.Empty,
                $"Exported {rowCount} rows.",
                HttpContext.Connection.RemoteIpAddress?.ToString()),
            cancellationToken);
    }
}
