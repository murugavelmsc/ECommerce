using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using System.Net.Mail;
using Shop.Application.Abstractions;

namespace Shop.WebApi.Controllers;

[ApiController]
[Route("api/v1/[controller]")]
public class AuthController : ControllerBase
{
    private readonly IAuthService _authService;
    private readonly IAuditLogService _auditLogService;

    public AuthController(IAuthService authService, IAuditLogService auditLogService)
    {
        _authService = authService;
        _auditLogService = auditLogService;
    }

    [HttpPost("register")]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<AuthResponseDto>> Register([FromBody] RegisterRequest request)
    {
        try
        {
            var result = await _authService.RegisterAsync(request);
            await WriteAuditAsync(result.User.Id, result.User.Email, result.User.Role, "AccountRegistered", "Customer", result.User.Id.ToString(), "Created a customer account.", HttpContext.RequestAborted);
            return Ok(result);
        }
        catch (InvalidOperationException exception) when (
            exception.Message.StartsWith("An account already exists", StringComparison.Ordinal))
        {
            return Conflict(exception.Message);
        }
        catch (InvalidOperationException exception) when (
            exception.Message.StartsWith("Email delivery is not configured", StringComparison.Ordinal) ||
            exception.Message.StartsWith("Frontend:BaseUrl", StringComparison.Ordinal))
        {
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: exception.Message);
        }
        catch (SmtpException)
        {
            return Problem(
                statusCode: StatusCodes.Status503ServiceUnavailable,
                title: "Account verification email could not be sent. Please try again later.");
        }
        catch (InvalidOperationException exception)
        {
            return BadRequest(exception.Message);
        }
    }

    [HttpPost("verify-email")]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> VerifyEmail(
        [FromBody] VerifyEmailRequest request,
        CancellationToken cancellationToken)
    {
        if (!await _authService.VerifyEmailAsync(request.Token, cancellationToken))
        {
            return BadRequest("Verification link is invalid, expired, or already used.");
        }

        return Ok(new { message = "Email address verified. You can now sign in." });
    }

    [HttpPost("verify-email-change")]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> VerifyEmailChange(
        [FromBody] VerifyEmailRequest request,
        CancellationToken cancellationToken)
    {
        AuthUserDto? user;
        try
        {
            user = await _authService.VerifyEmailChangeAsync(request.Token, cancellationToken);
        }
        catch (Microsoft.EntityFrameworkCore.DbUpdateException)
        {
            return Conflict("This email address is already associated with an account.");
        }

        if (user is null)
        {
            return BadRequest("Email change link is invalid, expired, already used, or no longer available.");
        }

        await WriteAuditAsync(
            user.Id,
            user.Email,
            user.Role,
            "EmailChanged",
            "Customer",
            user.Id.ToString(),
            "Verified a new email address.",
            cancellationToken);
        return Ok(new { message = "Your email address has been updated." });
    }

    [Authorize]
    [HttpPost("change-email")]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> ChangeEmail(
        [FromBody] ChangeEmailRequest request,
        CancellationToken cancellationToken)
    {
        var customerId = GetCustomerId();
        if (customerId is null)
        {
            return Unauthorized();
        }

        try
        {
            await _authService.RequestEmailChangeAsync(customerId.Value, request.Email, cancellationToken);
            await WriteAuditAsync(
                customerId,
                User.FindFirstValue(ClaimTypes.Email) ?? string.Empty,
                User.FindFirstValue(ClaimTypes.Role) ?? "Customer",
                "EmailChangeRequested",
                "Customer",
                customerId.Value.ToString(),
                "Requested verification of a new email address.",
                cancellationToken);
            return Ok(new { message = "Check your new email address for a verification link." });
        }
        catch (InvalidOperationException exception)
            when (exception.Message.StartsWith("Email delivery is not configured", StringComparison.Ordinal) ||
                  exception.Message.StartsWith("Email change verification could not be sent", StringComparison.Ordinal))
        {
            return Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: exception.Message);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new ProblemDetails { Title = exception.Message, Status = StatusCodes.Status409Conflict });
        }
        catch (Microsoft.EntityFrameworkCore.DbUpdateException)
        {
            return Conflict("This email address is already associated with an account.");
        }
    }

    [HttpPost("resend-verification")]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> ResendVerification(
        [FromBody] PasswordResetRequest request,
        CancellationToken cancellationToken)
    {
        await _authService.ResendVerificationAsync(request.Email, cancellationToken);
        return Ok(new
        {
            message = "If an unverified account exists, a new verification link will be sent."
        });
    }

    [HttpPost("forgot-password")]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> ForgotPassword(
        [FromBody] PasswordResetRequest request,
        CancellationToken cancellationToken)
    {
        await _authService.RequestPasswordResetAsync(request.Email, cancellationToken);
        return Ok(new
        {
            message = "If an eligible account exists, password reset instructions will be sent."
        });
    }

    [HttpPost("reset-password")]
    [EnableRateLimiting("auth")]
    public async Task<IActionResult> ResetPassword(
        [FromBody] CompletePasswordResetRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            if (!await _authService.CompletePasswordResetAsync(
                    request.Token,
                    request.NewPassword,
                    cancellationToken))
            {
                return BadRequest("Password reset link is invalid, expired, or already used.");
            }

            return Ok(new { message = "Password updated. Sign in with your new password." });
        }
        catch (InvalidOperationException exception)
        {
            return BadRequest(exception.Message);
        }
    }

    [HttpPost("login")]
    [EnableRateLimiting("auth")]
    public async Task<ActionResult<AuthResponseDto>> Login([FromBody] LoginRequest request)
    {
        try
        {
            var result = await _authService.LoginAsync(request);
            await WriteAuditAsync(result.User.Id, result.User.Email, result.User.Role, "LoginSucceeded", "Customer", result.User.Id.ToString(), "Signed in successfully.", HttpContext.RequestAborted);
            return Ok(result);
        }
        catch (InvalidOperationException exception) when (
            exception.Message == "Invalid email or password.")
        {
            return Unauthorized(exception.Message);
        }
        catch (InvalidOperationException exception)
        {
            return BadRequest(exception.Message);
        }
    }

    [Authorize]
    [HttpGet("me")]
    public async Task<ActionResult<AuthUserDto>> Me()
    {
        var customerId = GetCustomerId();
        if (customerId is null)
        {
            return Unauthorized();
        }

        var user = await _authService.GetCurrentUserAsync(customerId.Value);
        return user is null ? NotFound() : Ok(user);
    }

    [Authorize]
    [HttpPatch("me")]
    public async Task<ActionResult<AuthUserDto>> UpdateMe(
        [FromBody] UpdateProfileRequest request,
        CancellationToken cancellationToken)
    {
        var customerId = GetCustomerId();
        if (customerId is null)
        {
            return Unauthorized();
        }

        try
        {
            var user = await _authService.UpdateProfileAsync(customerId.Value, request, cancellationToken);
            if (user is null)
            {
                return NotFound();
            }

            await WriteAuditAsync(customerId, user.Email, user.Role, "ProfileUpdated", "Customer", customerId.Value.ToString(), "Updated account profile.", cancellationToken);
            return Ok(user);
        }
        catch (InvalidOperationException exception)
        {
            return Conflict(new ProblemDetails { Title = exception.Message, Status = StatusCodes.Status409Conflict });
        }
    }

    [Authorize]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout(CancellationToken cancellationToken)
    {
        var authorization = Request.Headers.Authorization.ToString();
        var token = authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            ? authorization["Bearer ".Length..].Trim()
            : string.Empty;
        if (token.Length == 0)
        {
            return Unauthorized();
        }

        await _authService.RevokeTokenAsync(token, cancellationToken);
        var customerId = GetCustomerId();
        await WriteAuditAsync(
            customerId,
            User.FindFirstValue(ClaimTypes.Email) ?? string.Empty,
            User.FindFirstValue(ClaimTypes.Role) ?? "Customer",
            "Logout",
            "Customer",
            customerId?.ToString() ?? string.Empty,
            "Revoked the current session token.",
            cancellationToken);
        return NoContent();
    }

    private Task WriteAuditAsync(
        Guid? actorId,
        string actorEmail,
        string actorRole,
        string action,
        string entityType,
        string entityId,
        string details,
        CancellationToken cancellationToken)
    {
        return _auditLogService.WriteAsync(
            new AuditLogEntry(
                actorId,
                actorEmail,
                actorRole,
                action,
                entityType,
                entityId,
                details,
                HttpContext.Connection.RemoteIpAddress?.ToString()),
            cancellationToken);
    }

    private Guid? GetCustomerId()
    {
        return Guid.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var customerId)
            ? customerId
            : null;
    }
}
