using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;

namespace Shop.WebApi.Security;

public sealed class GuestCartIdentity
{
    private const string CookieName = "marketmate-guest-cart";
    private static readonly TimeSpan CookieLifetime = TimeSpan.FromDays(30);
    private readonly IDataProtector _protector;
    private readonly IWebHostEnvironment _environment;
    private readonly HashSet<string> _trustedOrigins;

    public GuestCartIdentity(
        IDataProtectionProvider dataProtectionProvider,
        IWebHostEnvironment environment,
        IConfiguration configuration)
    {
        _protector = dataProtectionProvider.CreateProtector("MarketMate.GuestCart.v1");
        _environment = environment;
        _trustedOrigins = (configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [])
            .Select(origin => Uri.TryCreate(origin, UriKind.Absolute, out var uri)
                ? uri.GetLeftPart(UriPartial.Authority)
                : string.Empty)
            .Where(origin => !string.IsNullOrWhiteSpace(origin))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    public Guid? GetCustomerId(HttpContext context)
    {
        if (!context.Request.Cookies.TryGetValue(CookieName, out var value) ||
            string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        try
        {
            return Guid.TryParse(_protector.Unprotect(value), out var id) && id != Guid.Empty
                ? id
                : null;
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    public bool HasTrustedOrigin(HttpContext context)
    {
        var origin = context.Request.Headers.Origin.ToString();
        return Uri.TryCreate(origin, UriKind.Absolute, out var uri) &&
            _trustedOrigins.Contains(uri.GetLeftPart(UriPartial.Authority));
    }

    public void SetCookie(HttpContext context, Guid customerId)
    {
        context.Response.Cookies.Append(CookieName, _protector.Protect(customerId.ToString("D")), new CookieOptions
        {
            HttpOnly = true,
            Secure = !_environment.IsDevelopment() || context.Request.IsHttps,
            SameSite = SameSiteMode.Lax,
            IsEssential = true,
            Path = "/api/v1",
            Expires = DateTimeOffset.UtcNow.Add(CookieLifetime),
            MaxAge = CookieLifetime
        });
    }

    public void ClearCookie(HttpContext context)
    {
        context.Response.Cookies.Delete(CookieName, new CookieOptions
        {
            HttpOnly = true,
            Secure = !_environment.IsDevelopment() || context.Request.IsHttps,
            SameSite = SameSiteMode.Lax,
            Path = "/api/v1"
        });
    }
}
