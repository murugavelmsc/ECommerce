using System.Security.Cryptography;
using System.Text;
using System.Net.Mail;
using Microsoft.Extensions.Configuration;
using Microsoft.EntityFrameworkCore;
using Shop.Application.Abstractions;
using Shop.Domain.Entities;
using Shop.Infrastructure.Notifications;
using Shop.Infrastructure.Persistence;

namespace Shop.Infrastructure.Identity;

public sealed class EntityAuthService(
    CommerceDbContext dbContext,
    IConfiguration configuration) : IAuthService
{
    public async Task<AuthUserDto?> GetCurrentUserAsync(string email, CancellationToken cancellationToken = default)
    {
        var customer = await dbContext.Customers.AsNoTracking()
            .FirstOrDefaultAsync(current => current.NormalizedEmail == NormalizeEmail(email), cancellationToken);
        return customer is null ? null : MapUser(customer);
    }

    public async Task<AuthUserDto?> GetCurrentUserAsync(Guid customerId, CancellationToken cancellationToken = default)
    {
        var customer = await dbContext.Customers.AsNoTracking()
            .FirstOrDefaultAsync(current => current.Id == customerId, cancellationToken);
        return customer is null ? null : MapUser(customer);
    }

    public async Task<AuthUserDto?> UpdateProfileAsync(
        Guid customerId,
        UpdateProfileRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Email) ||
            string.IsNullOrWhiteSpace(request.FirstName) ||
            string.IsNullOrWhiteSpace(request.LastName))
        {
            throw new InvalidOperationException("Email, first name, and last name are required.");
        }

        var email = NormalizeEmail(request.Email);
        var customer = await dbContext.Customers.FirstOrDefaultAsync(
            current => current.Id == customerId,
            cancellationToken);
        if (customer is null)
        {
            return null;
        }

        if (!string.Equals(customer.NormalizedEmail, email, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(
                "Email addresses must be changed through the verified email-change flow.");
        }

        customer.FirstName = request.FirstName.Trim();
        customer.LastName = request.LastName.Trim();
        await dbContext.SaveChangesAsync(cancellationToken);
        return MapUser(customer);
    }

    public async Task RequestEmailChangeAsync(
        Guid customerId,
        string newEmail,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(newEmail) || !MailAddress.TryCreate(newEmail.Trim(), out _))
        {
            throw new InvalidOperationException("Enter a valid email address.");
        }

        var normalizedEmail = NormalizeEmail(newEmail);
        var customer = await dbContext.Customers.FirstOrDefaultAsync(
            current => current.Id == customerId,
            cancellationToken) ?? throw new InvalidOperationException("Account not found.");
        if (customer.NormalizedEmail == normalizedEmail)
        {
            throw new InvalidOperationException("The new email address matches your current email address.");
        }

        var exists = await dbContext.Customers.AnyAsync(
            current => current.NormalizedEmail == normalizedEmail,
            cancellationToken);
        if (exists)
        {
            throw new InvalidOperationException("An account already exists for this email.");
        }

        var rawToken = CreateToken();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await InvalidateActionTokensAsync(customer.Id, "EmailChange", cancellationToken);
        var token = CreateActionToken(customer.Id, "EmailChange", rawToken, TimeSpan.FromHours(1));
        token.TargetEmail = newEmail.Trim();
        dbContext.AccountActionTokens.Add(token);
        QueueActionEmail(customer, token.TargetEmail, "EmailChange", "verify-email-change", rawToken, "This link expires in one hour.");
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<AuthUserDto?> VerifyEmailChangeAsync(
        string token,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return null;
        }

        var now = DateTimeOffset.UtcNow;
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            System.Data.IsolationLevel.Serializable,
            cancellationToken);
        var actionToken = await dbContext.AccountActionTokens.FirstOrDefaultAsync(
            current => current.TokenHash == HashToken(token) &&
                       current.Purpose == "EmailChange" &&
                       current.ConsumedAtUtc == null &&
                       current.ExpiresAtUtc > now,
            cancellationToken);
        if (actionToken?.TargetEmail is null)
        {
            return null;
        }

        var normalizedEmail = NormalizeEmail(actionToken.TargetEmail);
        var customer = await dbContext.Customers.FirstOrDefaultAsync(
            current => current.Id == actionToken.CustomerId,
            cancellationToken);
        var emailInUse = await dbContext.Customers.AnyAsync(
            current => current.NormalizedEmail == normalizedEmail &&
                       current.Id != actionToken.CustomerId,
            cancellationToken);
        if (customer is null || emailInUse)
        {
            return null;
        }

        customer.Email = actionToken.TargetEmail;
        customer.NormalizedEmail = normalizedEmail;
        customer.EmailVerified = true;
        actionToken.ConsumedAtUtc = now;
        await InvalidateActionTokensAsync(customer.Id, "EmailChange", cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return MapUser(customer);
    }

    public async Task<AuthUserDto?> ValidateTokenAsync(string token, CancellationToken cancellationToken = default)
    {
        var tokenHash = HashToken(token);
        var authToken = await dbContext.AuthTokens.AsNoTracking()
            .Include(current => current.Customer)
            .FirstOrDefaultAsync(current => current.TokenHash == tokenHash, cancellationToken);
        if (authToken?.Customer is null || authToken.ExpiresAtUtc <= DateTimeOffset.UtcNow)
        {
            if (authToken is not null)
            {
                dbContext.AuthTokens.Remove(authToken);
                await dbContext.SaveChangesAsync(cancellationToken);
            }

            return null;
        }

        return MapUser(authToken.Customer);
    }

    public async Task RevokeTokenAsync(string token, CancellationToken cancellationToken = default)
    {
        var tokenHash = HashToken(token);
        var authToken = await dbContext.AuthTokens.FindAsync([tokenHash], cancellationToken);
        if (authToken is null)
        {
            return;
        }

        dbContext.AuthTokens.Remove(authToken);
        await dbContext.SaveChangesAsync(cancellationToken);
    }

    public async Task<AuthResponseDto> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Email) ||
            string.IsNullOrWhiteSpace(request.Password) ||
            request.Password.Length > 128)
        {
            throw new InvalidOperationException("Email and password are required.");
        }

        var email = NormalizeEmail(request.Email);
        var customer = await dbContext.Customers
            .FirstOrDefaultAsync(current => current.NormalizedEmail == email, cancellationToken);
        if (customer is null || !PasswordHashing.Verify(request.Password, customer.Password))
        {
            throw new InvalidOperationException("Invalid email or password.");
        }

        if (!customer.EmailVerified)
        {
            throw new InvalidOperationException("Verify your email address before signing in.");
        }

        return await CreateResponseAsync(customer, cancellationToken);
    }

    public async Task<AuthResponseDto> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.Email) ||
            string.IsNullOrWhiteSpace(request.Password) ||
            string.IsNullOrWhiteSpace(request.FirstName) ||
            string.IsNullOrWhiteSpace(request.LastName))
        {
            throw new InvalidOperationException("All fields are required.");
        }

        if (request.Password.Length is < 12 or > 128)
        {
            throw new InvalidOperationException("Password must be between 12 and 128 characters.");
        }

        if (!MailAddress.TryCreate(request.Email.Trim(), out _))
        {
            throw new InvalidOperationException("Enter a valid email address.");
        }

        var email = request.Email.Trim();
        var normalizedEmail = NormalizeEmail(email);
        var exists = await dbContext.Customers.AnyAsync(current => current.NormalizedEmail == normalizedEmail, cancellationToken);
        if (exists)
        {
            throw new InvalidOperationException("An account already exists for this email.");
        }

        var customer = new Customer
        {
            Id = Guid.NewGuid(),
            Email = email,
            NormalizedEmail = normalizedEmail,
            FirstName = request.FirstName.Trim(),
            LastName = request.LastName.Trim(),
            Password = PasswordHashing.Hash(request.Password),
            Role = "Customer",
            EmailVerified = false,
            CreatedAtUtc = DateTimeOffset.UtcNow
        };
        var rawToken = CreateToken();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        dbContext.Customers.Add(customer);
        dbContext.AccountActionTokens.Add(CreateActionToken(customer.Id, "EmailVerification", rawToken, TimeSpan.FromHours(24)));
        QueueActionEmail(customer, customer.Email, "EmailVerification", "verify-email", rawToken, "This link expires in 24 hours.");
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return new AuthResponseDto(null, MapUser(customer), EmailVerificationRequired: true);
    }

    public async Task<bool> VerifyEmailAsync(string token, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return false;
        }

        var now = DateTimeOffset.UtcNow;
        var actionToken = await dbContext.AccountActionTokens
            .FirstOrDefaultAsync(
                current => current.TokenHash == HashToken(token) &&
                           current.Purpose == "EmailVerification" &&
                           current.ConsumedAtUtc == null &&
                           current.ExpiresAtUtc > now,
                cancellationToken);
        if (actionToken is null)
        {
            return false;
        }

        var customer = await dbContext.Customers.FirstOrDefaultAsync(
            current => current.Id == actionToken.CustomerId,
            cancellationToken);
        if (customer is null)
        {
            return false;
        }

        customer.EmailVerified = true;
        actionToken.ConsumedAtUtc = now;
        await dbContext.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task ResendVerificationAsync(string email, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(email) || !MailAddress.TryCreate(email.Trim(), out _))
        {
            return;
        }

        var customer = await dbContext.Customers.FirstOrDefaultAsync(
            current => current.NormalizedEmail == NormalizeEmail(email) && !current.EmailVerified,
            cancellationToken);
        if (customer is null)
        {
            return;
        }

        var rawToken = CreateToken();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await InvalidateActionTokensAsync(customer.Id, "EmailVerification", cancellationToken);
        dbContext.AccountActionTokens.Add(
            CreateActionToken(customer.Id, "EmailVerification", rawToken, TimeSpan.FromHours(24)));
        QueueActionEmail(customer, customer.Email, "EmailVerification", "verify-email", rawToken, "This link expires in 24 hours.");
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task RequestPasswordResetAsync(string email, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(email) || !MailAddress.TryCreate(email.Trim(), out _))
        {
            return;
        }

        var normalizedEmail = NormalizeEmail(email);
        var customer = await dbContext.Customers.FirstOrDefaultAsync(
            current => current.NormalizedEmail == normalizedEmail && current.EmailVerified,
            cancellationToken);
        if (customer is null)
        {
            return;
        }

        var rawToken = CreateToken();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        await InvalidateActionTokensAsync(customer.Id, "PasswordReset", cancellationToken);
        dbContext.AccountActionTokens.Add(CreateActionToken(customer.Id, "PasswordReset", rawToken, TimeSpan.FromHours(1)));
        QueueActionEmail(customer, customer.Email, "PasswordReset", "reset-password", rawToken, "This link expires in one hour.");
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<bool> CompletePasswordResetAsync(
        string token,
        string newPassword,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(newPassword) || newPassword.Length is < 12 or > 128)
        {
            throw new InvalidOperationException("Password must be between 12 and 128 characters.");
        }

        if (string.IsNullOrWhiteSpace(token))
        {
            return false;
        }

        var now = DateTimeOffset.UtcNow;
        var actionToken = await dbContext.AccountActionTokens
            .FirstOrDefaultAsync(
                current => current.TokenHash == HashToken(token) &&
                           current.Purpose == "PasswordReset" &&
                           current.ConsumedAtUtc == null &&
                           current.ExpiresAtUtc > now,
                cancellationToken);
        if (actionToken is null)
        {
            return false;
        }

        var customer = await dbContext.Customers.FirstOrDefaultAsync(
            current => current.Id == actionToken.CustomerId && current.EmailVerified,
            cancellationToken);
        if (customer is null)
        {
            return false;
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        customer.Password = PasswordHashing.Hash(newPassword);
        actionToken.ConsumedAtUtc = now;
        var activeSessions = await dbContext.AuthTokens
            .Where(current => current.CustomerId == customer.Id)
            .ToListAsync(cancellationToken);
        dbContext.AuthTokens.RemoveRange(activeSessions);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return true;
    }

    private async Task<AuthResponseDto> CreateResponseAsync(Customer customer, CancellationToken cancellationToken)
    {
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
        dbContext.AuthTokens.Add(new AuthToken
        {
            TokenHash = HashToken(token),
            CustomerId = customer.Id,
            ExpiresAtUtc = DateTimeOffset.UtcNow.AddDays(7)
        });
        await dbContext.SaveChangesAsync(cancellationToken);
        return new AuthResponseDto(token, MapUser(customer));
    }

    private static string HashToken(string token)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));
    }

    private async Task InvalidateActionTokensAsync(
        Guid customerId,
        string purpose,
        CancellationToken cancellationToken)
    {
        var activeTokens = await dbContext.AccountActionTokens
            .Where(current => current.CustomerId == customerId &&
                              current.Purpose == purpose &&
                              current.ConsumedAtUtc == null)
            .ToListAsync(cancellationToken);
        foreach (var activeToken in activeTokens)
        {
            activeToken.ConsumedAtUtc = DateTimeOffset.UtcNow;
        }
    }

    private static AccountActionToken CreateActionToken(
        Guid customerId,
        string purpose,
        string rawToken,
        TimeSpan lifetime)
    {
        var now = DateTimeOffset.UtcNow;
        return new AccountActionToken
        {
            TokenHash = HashToken(rawToken),
            CustomerId = customerId,
            Purpose = purpose,
            CreatedAtUtc = now,
            ExpiresAtUtc = now.Add(lifetime)
        };
    }

    private void QueueActionEmail(
        Customer customer,
        string recipient,
        string templateKey,
        string action,
        string token,
        string expiryNote)
    {
        var baseUrl = configuration["Frontend:BaseUrl"]?.TrimEnd('/');
        if (string.IsNullOrWhiteSpace(baseUrl) ||
            !Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) ||
            uri.Scheme is not ("https" or "http"))
        {
            throw new InvalidOperationException("Frontend:BaseUrl must be configured as an absolute URL.");
        }

        var link = $"{baseUrl}/?{action}={Uri.EscapeDataString(token)}";
        NotificationOutbox.Enqueue(
            dbContext,
            templateKey,
            recipient,
            new Dictionary<string, string>
            {
                ["firstName"] = customer.FirstName,
                ["actionUrl"] = link,
                ["expiryNote"] = expiryNote
            });
    }

    private static string CreateToken()
    {
        return Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');
    }

    private static string NormalizeEmail(string email) => email.Trim().ToUpperInvariant();

    private static AuthUserDto MapUser(Customer customer)
    {
        return new AuthUserDto(customer.Id, customer.Email, customer.FirstName, customer.LastName, customer.Role);
    }
}
