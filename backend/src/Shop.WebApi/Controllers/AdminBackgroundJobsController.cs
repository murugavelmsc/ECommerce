using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shop.Application.Abstractions;

namespace Shop.WebApi.Controllers;

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/admin/background-jobs")]
public sealed class AdminBackgroundJobsController(
    IBackgroundOperationsService backgroundOperationsService) : ControllerBase
{
    [HttpGet("status")]
    public async Task<ActionResult<BackgroundJobOperationsStatus>> GetStatus(
        CancellationToken cancellationToken)
    {
        return Ok(await backgroundOperationsService.GetStatusAsync(cancellationToken));
    }
}
