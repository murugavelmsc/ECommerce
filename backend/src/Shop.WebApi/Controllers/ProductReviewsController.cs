using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Shop.Application.Abstractions;

namespace Shop.WebApi.Controllers;

[ApiController]
[Route("api/v1/products/{productId:guid}/reviews")]
public sealed class ProductReviewsController(
    IProductReviewService reviewService,
    IAuditLogService auditLogService) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<ProductReviewListDto>> Get(
        Guid productId,
        CancellationToken cancellationToken)
    {
        return Ok(await reviewService.GetProductReviewsAsync(productId, cancellationToken));
    }

    [Authorize(Roles = "Customer")]
    [HttpPost]
    public async Task<ActionResult<ProductReviewDto>> Create(
        Guid productId,
        [FromBody] ProductReviewRequest request,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var customerId))
        {
            return Unauthorized();
        }

        try
        {
            var review = await reviewService.AddReviewAsync(productId, customerId, request, cancellationToken);
            await auditLogService.WriteAsync(
                new AuditLogEntry(
                    customerId,
                    User.FindFirstValue(ClaimTypes.Email) ?? string.Empty,
                    "Customer",
                    "ProductReviewCreated",
                    "ProductReview",
                    review.Id.ToString(),
                    $"Submitted a {review.Rating}-star review for '{review.ProductName}'.",
                    HttpContext.Connection.RemoteIpAddress?.ToString()),
                cancellationToken);
            return Created($"/api/v1/products/{productId}/reviews", review);
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (UnauthorizedAccessException exception)
        {
            return StatusCode(StatusCodes.Status403Forbidden, exception.Message);
        }
        catch (ArgumentOutOfRangeException exception)
        {
            return BadRequest(exception.Message);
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

    [Authorize(Roles = "Customer")]
    [HttpPut("{reviewId:guid}")]
    public async Task<ActionResult<ProductReviewDto>> Update(
        Guid productId,
        Guid reviewId,
        [FromBody] ProductReviewRequest request,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var customerId))
        {
            return Unauthorized();
        }

        try
        {
            var review = await reviewService.UpdateReviewAsync(productId, reviewId, customerId, request, cancellationToken);
            if (review is null)
            {
                return NotFound();
            }

            await WriteReviewAuditAsync(
                customerId,
                "ProductReviewUpdated",
                review,
                "Customer edited their review.",
                cancellationToken);
            return Ok(review);
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
        catch (ArgumentException exception)
        {
            return BadRequest(exception.Message);
        }
    }

    [Authorize(Roles = "Customer")]
    [HttpDelete("{reviewId:guid}")]
    public async Task<IActionResult> Delete(
        Guid productId,
        Guid reviewId,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var customerId))
        {
            return Unauthorized();
        }

        try
        {
            var deleted = await reviewService.DeleteReviewAsync(productId, reviewId, customerId, cancellationToken);
            if (!deleted)
            {
                return NotFound();
            }

            await auditLogService.WriteAsync(
                new AuditLogEntry(
                    customerId,
                    User.FindFirstValue(ClaimTypes.Email) ?? string.Empty,
                    "Customer",
                    "ProductReviewDeleted",
                    "ProductReview",
                    reviewId.ToString(),
                    "Customer deleted their review.",
                    HttpContext.Connection.RemoteIpAddress?.ToString()),
                cancellationToken);
            return NoContent();
        }
        catch (UnauthorizedAccessException)
        {
            return Forbid();
        }
    }

    private Task WriteReviewAuditAsync(
        Guid customerId,
        string action,
        ProductReviewDto review,
        string details,
        CancellationToken cancellationToken) =>
        auditLogService.WriteAsync(
            new AuditLogEntry(
                customerId,
                User.FindFirstValue(ClaimTypes.Email) ?? string.Empty,
                "Customer",
                action,
                "ProductReview",
                review.Id.ToString(),
                details,
                HttpContext.Connection.RemoteIpAddress?.ToString()),
            cancellationToken);
}
