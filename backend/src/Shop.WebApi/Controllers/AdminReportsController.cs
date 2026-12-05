using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shop.Application.Abstractions;

namespace Shop.WebApi.Controllers;

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/admin/reports")]
public sealed class AdminReportsController(IAdminReportingService reportingService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<AdminReportDto>> Get(
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        CancellationToken cancellationToken)
    {
        if (from is null || to is null)
        {
            return BadRequest("Both from and to UTC dates are required.");
        }

        try
        {
            return Ok(await reportingService.GetReportAsync(from.Value, to.Value, cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(exception.Message);
        }
    }

    [HttpGet("export")]
    public async Task<IActionResult> Export(
        [FromQuery] string type,
        [FromQuery] DateOnly? from,
        [FromQuery] DateOnly? to,
        CancellationToken cancellationToken)
    {
        if (from is null || to is null)
        {
            return BadRequest("Both from and to UTC dates are required.");
        }

        try
        {
            var csv = await reportingService.ExportCsvAsync(type, from.Value, to.Value, cancellationToken);
            return File(
                System.Text.Encoding.UTF8.GetBytes(csv),
                "text/csv; charset=utf-8",
                $"marketmate-{type.ToLowerInvariant()}-{from.Value:yyyyMMdd}-{to.Value:yyyyMMdd}.csv");
        }
        catch (ArgumentException exception)
        {
            return BadRequest(exception.Message);
        }
        catch (InvalidOperationException exception)
        {
            return UnprocessableEntity(exception.Message);
        }
    }
}
