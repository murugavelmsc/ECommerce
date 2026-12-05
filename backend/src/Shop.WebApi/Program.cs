using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Shop.Infrastructure;
using Shop.Infrastructure.Persistence;
using Shop.WebApi.Authentication;
using Shop.WebApi.HostedServices;
using Microsoft.AspNetCore.Authentication;
using Shop.WebApi.Middleware;
using Shop.WebApi.Security;

var builder = WebApplication.CreateBuilder(args);

if (!builder.Environment.IsDevelopment())
{
    var dataProtectionKeysPath = builder.Configuration["DataProtection:KeysPath"];
    if (!Path.IsPathFullyQualified(dataProtectionKeysPath ?? string.Empty))
    {
        throw new InvalidOperationException(
            "Production requires DataProtection:KeysPath to point to a durable, shared key-ring directory.");
    }

    Directory.CreateDirectory(dataProtectionKeysPath!);
    builder.Services.AddDataProtection()
        .SetApplicationName("MarketMate")
        .PersistKeysToFileSystem(new DirectoryInfo(dataProtectionKeysPath!));
}

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
var databaseConnectionString = builder.Configuration.GetConnectionString("CommerceDb");
if (!builder.Environment.IsDevelopment() &&
    (allowedOrigins.Length == 0 ||
     allowedOrigins.Any(origin =>
         !Uri.TryCreate(origin, UriKind.Absolute, out var uri) ||
         uri.Scheme != Uri.UriSchemeHttps ||
         uri.IsLoopback)))
{
    throw new InvalidOperationException(
        "Production requires Cors:AllowedOrigins to contain only explicit HTTPS origins.");
}

if (!builder.Environment.IsDevelopment())
{
    var frontendBaseUrl = builder.Configuration["Frontend:BaseUrl"];
    var smtpHost = builder.Configuration["Email:Smtp:Host"];
    var smtpFromAddress = builder.Configuration["Email:Smtp:FromAddress"];
    var smtpPort = builder.Configuration["Email:Smtp:Port"];
    var smtpUsername = builder.Configuration["Email:Smtp:Username"];
    var smtpPassword = builder.Configuration["Email:Smtp:Password"];
    if (!Uri.TryCreate(frontendBaseUrl, UriKind.Absolute, out var frontendUri) ||
        frontendUri.Scheme != Uri.UriSchemeHttps)
    {
        throw new InvalidOperationException("Production requires Frontend:BaseUrl to be an absolute HTTPS URL.");
    }

    if (string.IsNullOrWhiteSpace(smtpHost) ||
        string.IsNullOrWhiteSpace(smtpFromAddress) ||
        !System.Net.Mail.MailAddress.TryCreate(smtpFromAddress, out _) ||
        !int.TryParse(smtpPort, out var parsedSmtpPort) ||
        parsedSmtpPort is < 1 or > 65535 ||
        !bool.TryParse(builder.Configuration["Email:Smtp:EnableSsl"], out var smtpSslEnabled) ||
        !smtpSslEnabled)
    {
        throw new InvalidOperationException(
            "Production requires SMTP host, sender, port, and TLS configuration for account verification and password recovery.");
    }
    if (!string.IsNullOrWhiteSpace(smtpUsername) && string.IsNullOrWhiteSpace(smtpPassword))
    {
        throw new InvalidOperationException("SMTP password is required when SMTP username is configured.");
    }

    if (builder.Configuration["AllowedHosts"] is "*" or null or "")
    {
        throw new InvalidOperationException("Production requires AllowedHosts to list the API hostnames.");
    }

    if (string.IsNullOrWhiteSpace(databaseConnectionString))
    {
        throw new InvalidOperationException("Production requires ConnectionStrings:CommerceDb.");
    }

    var connectionOptions = new System.Data.Common.DbConnectionStringBuilder
    {
        ConnectionString = databaseConnectionString
    };
    if (!connectionOptions.TryGetValue("Encrypt", out var encryptValue) ||
        !bool.TryParse(encryptValue.ToString(), out var encrypt) ||
        !encrypt ||
        (connectionOptions.TryGetValue("TrustServerCertificate", out var trustValue) &&
         bool.TryParse(trustValue.ToString(), out var trustServerCertificate) &&
         trustServerCertificate))
    {
        throw new InvalidOperationException(
            "Production SQL Server connections must set Encrypt=True and TrustServerCertificate=False.");
    }
}

if (!builder.Environment.IsDevelopment() &&
    builder.Configuration.GetValue<bool>("Database:ApplyMigrationsOnStartup"))
{
    throw new InvalidOperationException("Production deployments must apply database migrations as a separate release step.");
}

var paymentReconciliationEnabled =
    builder.Configuration.GetValue<bool>("BackgroundJobs:PaymentReconciliation:Enabled");
var razorpayCredentialsConfigured =
    !string.IsNullOrWhiteSpace(builder.Configuration["Payments:Razorpay:KeyId"]) &&
    !string.IsNullOrWhiteSpace(builder.Configuration["Payments:Razorpay:KeySecret"]);
if (paymentReconciliationEnabled && !razorpayCredentialsConfigured)
{
    throw new InvalidOperationException(
        "Scheduled payment reconciliation requires Razorpay KeyId and KeySecret.");
}

if (!builder.Environment.IsDevelopment() && !paymentReconciliationEnabled)
{
    throw new InvalidOperationException(
        "Production requires scheduled payment reconciliation to be enabled.");
}

builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy.WithOrigins(allowedOrigins)
            .AllowCredentials()
            .AllowAnyHeader()
            .AllowAnyMethod();
    });
});

builder.Services.AddControllers();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new Microsoft.OpenApi.Models.OpenApiInfo
    {
        Title = "MarketMate Commerce API",
        Version = "v1",
        Description = "Storefront, customer account, checkout, operations, and administration endpoints.",
    });
});
builder.Services.AddProblemDetails();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("auth", context =>
        RateLimitPartition.GetFixedWindowLimiter(
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions
            {
                AutoReplenishment = true,
                PermitLimit = 10,
                QueueLimit = 0,
                Window = TimeSpan.FromMinutes(1)
            }));
});
builder.Services
    .AddAuthentication("Bearer")
    .AddScheme<AuthenticationSchemeOptions, DemoBearerAuthenticationHandler>("Bearer", _ => { });
builder.Services.AddAuthorization();
builder.Services.AddSingleton<GuestCartIdentity>();
builder.Services.AddHealthChecks();

builder.Services.AddInfrastructure(builder.Configuration);
builder.Services.AddHostedService<StockReservationExpirationWorker>();
builder.Services.AddHostedService<NotificationDeliveryWorker>();
builder.Services.AddHostedService<ContentPublicationWorker>();
builder.Services.AddHostedService<PaymentReconciliationWorker>();

var app = builder.Build();

if (app.Environment.IsDevelopment() &&
    builder.Configuration.GetValue<bool>("Database:ApplyMigrationsOnStartup"))
{
    await using var scope = app.Services.CreateAsyncScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<CommerceDbContext>();
    await CommerceDatabaseInitializer.MigrateAndSeedAsync(dbContext);
}

app.UseExceptionHandler();
app.UseMiddleware<CorrelationAndSecurityMonitoringMiddleware>();
app.Use(async (context, next) =>
{
    context.Response.Headers["X-API-Version"] = "v1";
    context.Response.Headers.XContentTypeOptions = "nosniff";
    context.Response.Headers.XFrameOptions = "DENY";
    context.Response.Headers["Referrer-Policy"] = "no-referrer";
    context.Response.Headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
    if (!app.Environment.IsDevelopment())
    {
        context.Response.Headers.StrictTransportSecurity = "max-age=31536000; includeSubDomains";
        context.Response.Headers.ContentSecurityPolicy = "default-src 'none'; frame-ancestors 'none'";
    }

    await next();
});

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseCors();
app.UseHttpsRedirection();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapHealthChecks("/health/live");
app.MapGet("/health/ready", async (CommerceDbContext dbContext, CancellationToken cancellationToken) =>
{
    try
    {
        return await dbContext.Database.CanConnectAsync(cancellationToken)
            ? Results.Ok(new { status = "ready" })
            : Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "Service is not ready.");
    }
    catch (Exception exception)
    {
        app.Logger.LogError(exception, "Readiness check could not connect to the database.");
        return Results.Problem(statusCode: StatusCodes.Status503ServiceUnavailable, title: "Service is not ready.");
    }
});

app.MapGet("/api/v1", (HttpContext context) =>
{
    context.Response.Headers.CacheControl = "no-store";
    return Results.Ok(new
    {
        name = "MarketMate Commerce API",
        version = "v1",
        documentation = "/swagger",
        health = new
        {
            live = "/health/live",
            ready = "/health/ready",
        },
        modules = new[]
        {
            new { name = "Catalog", href = "/api/v1/catalog/search" },
            new { name = "Authentication", href = "/api/v1/auth/me" },
            new { name = "Cart", href = "/api/v1/cart" },
            new { name = "Wishlist", href = "/api/v1/wishlist" },
            new { name = "Pricing", href = "/api/v1/pricing/quote" },
            new { name = "Orders", href = "/api/v1/orders" },
            new { name = "Payments", href = "/api/v1/payments" },
            new { name = "Returns", href = "/api/v1/returns" },
            new { name = "Support", href = "/api/v1/support/tickets" },
            new { name = "Administration", href = "/api/v1/admin/dashboard" },
        },
    });
});

app.MapGet("/api/v1/status", async (
    HttpContext context,
    CommerceDbContext dbContext,
    CancellationToken cancellationToken) =>
{
    context.Response.Headers.CacheControl = "no-store";
    try
    {
        var databaseReady = await dbContext.Database.CanConnectAsync(cancellationToken);
        return databaseReady
            ? Results.Ok(new { status = "operational", database = "ready", version = "v1" })
            : Results.Json(
                new { status = "degraded", database = "unavailable", version = "v1" },
                statusCode: StatusCodes.Status503ServiceUnavailable);
    }
    catch (Exception exception)
    {
        app.Logger.LogError(exception, "API status check could not connect to the database.");
        return Results.Json(
            new { status = "degraded", database = "unavailable", version = "v1" },
            statusCode: StatusCodes.Status503ServiceUnavailable);
    }
});

app.Run();
