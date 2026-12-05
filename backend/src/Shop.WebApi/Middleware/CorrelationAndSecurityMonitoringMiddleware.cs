using System.Diagnostics;
using System.Security.Claims;
using Microsoft.Extensions.DependencyInjection;
using Shop.Application.Abstractions;

namespace Shop.WebApi.Middleware;

public sealed class CorrelationAndSecurityMonitoringMiddleware(
    RequestDelegate next,
    IServiceScopeFactory scopeFactory,
    ILogger<CorrelationAndSecurityMonitoringMiddleware> logger)
{
    private const string CorrelationHeader = "X-Correlation-ID";

    public async Task InvokeAsync(HttpContext context)
    {
        var correlationId = GetCorrelationId(context.Request.Headers[CorrelationHeader].ToString());
        context.TraceIdentifier = correlationId;
        Activity.Current?.SetTag("correlation.id", correlationId);
        context.Response.OnStarting(() =>
        {
            context.Response.Headers[CorrelationHeader] = correlationId;
            return Task.CompletedTask;
        });

        await next(context);

        var isLoginFailure = context.Response.StatusCode == StatusCodes.Status401Unauthorized &&
                             string.Equals(
                                 context.Request.Path.Value,
                                 "/api/v1/auth/login",
                                 StringComparison.OrdinalIgnoreCase);
        var isRateLimited = context.Response.StatusCode == StatusCodes.Status429TooManyRequests;
        if (!isLoginFailure && !isRateLimited)
        {
            return;
        }

        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var securityEvents = scope.ServiceProvider.GetRequiredService<ISecurityEventService>();
            Guid? actorId = Guid.TryParse(
                context.User.FindFirstValue(ClaimTypes.NameIdentifier),
                out var parsedActorId)
                ? parsedActorId
                : null;
            await securityEvents.RecordAsync(
                new SecurityEventEntry(
                    isLoginFailure ? "AuthenticationFailure" : "RateLimitExceeded",
                    actorId,
                    "Denied",
                    isLoginFailure
                        ? "Authentication request was rejected."
                        : "Request exceeded the configured rate limit.",
                    context.Connection.RemoteIpAddress?.ToString(),
                    correlationId),
                context.RequestAborted);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            logger.LogWarning(
                "Security event persistence was cancelled for correlation {CorrelationId}.",
                correlationId);
        }
        catch (Exception exception)
        {
            logger.LogError(
                exception,
                "Could not persist a security event for correlation {CorrelationId}.",
                correlationId);
        }
    }

    private static string GetCorrelationId(string supplied)
    {
        if (supplied.Length is > 0 and <= 64 &&
            supplied.All(character =>
                char.IsAsciiLetterOrDigit(character) ||
                character is '-' or '_' or '.'))
        {
            return supplied;
        }

        return Guid.NewGuid().ToString("N");
    }
}
