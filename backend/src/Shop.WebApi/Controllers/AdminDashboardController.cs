using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shop.Application.Abstractions;

namespace Shop.WebApi.Controllers;

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/v1/admin")]
public sealed class AdminDashboardController(
    IAdminDashboardService dashboardService,
    IProductReviewService reviewService,
    IAuditLogService auditLogService) : ControllerBase
{
    [HttpGet("dashboard")]
    public async Task<ActionResult<AdminDashboardDto>> GetDashboard(CancellationToken cancellationToken)
    {
        return Ok(await dashboardService.GetDashboardAsync(cancellationToken));
    }

    [HttpPatch("reviews/{reviewId:guid}/visibility")]
    public async Task<ActionResult<ProductReviewDto>> SetReviewVisibility(
        Guid reviewId,
        [FromBody] ReviewVisibilityRequest request,
        CancellationToken cancellationToken)
    {
        var actorId = Guid.TryParse(
            User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value,
            out var parsedActorId)
            ? parsedActorId
            : (Guid?)null;
        ProductReviewDto? review;
        try
        {
            review = await reviewService.ModerateReviewAsync(
                reviewId,
                request.IsVisible,
                request.Reason,
                actorId,
                cancellationToken);
        }
        catch (ArgumentException exception)
        {
            return BadRequest(exception.Message);
        }

        if (review is null)
        {
            return NotFound();
        }

        await auditLogService.WriteAsync(
            new AuditLogEntry(
                actorId,
                User.FindFirst(System.Security.Claims.ClaimTypes.Email)?.Value ?? "unknown",
                "Admin",
                request.IsVisible ? "ProductReviewPublished" : "ProductReviewHidden",
                "ProductReview",
                review.Id.ToString(),
                $"{(request.IsVisible ? "Published" : "Hid")} review for '{review.ProductName}'. Reason: {request.Reason.Trim()}",
                HttpContext.Connection.RemoteIpAddress?.ToString()),
            cancellationToken);
        return Ok(review);
    }
}

public sealed record ReviewVisibilityRequest(bool IsVisible, string Reason);
