namespace Shop.Application.Abstractions;

public record RegisterRequest(string Email, string Password, string FirstName, string LastName);
public record LoginRequest(string Email, string Password);
public record UpdateProfileRequest(string Email, string FirstName, string LastName);
public record AuthUserDto(Guid Id, string Email, string FirstName, string LastName, string Role);
public record AuthResponseDto(string? Token, AuthUserDto User, bool EmailVerificationRequired = false);
public record VerifyEmailRequest(string Token);
public record ChangeEmailRequest(string Email);
public record PasswordResetRequest(string Email);
public record CompletePasswordResetRequest(string Token, string NewPassword);

public interface IAuthService
{
    Task<AuthResponseDto> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default);
    Task<bool> VerifyEmailAsync(string token, CancellationToken cancellationToken = default);
    Task RequestEmailChangeAsync(Guid customerId, string newEmail, CancellationToken cancellationToken = default);
    Task<AuthUserDto?> VerifyEmailChangeAsync(string token, CancellationToken cancellationToken = default);
    Task ResendVerificationAsync(string email, CancellationToken cancellationToken = default);
    Task RequestPasswordResetAsync(string email, CancellationToken cancellationToken = default);
    Task<bool> CompletePasswordResetAsync(
        string token,
        string newPassword,
        CancellationToken cancellationToken = default);
    Task<AuthResponseDto> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default);
    Task<AuthUserDto?> GetCurrentUserAsync(string email, CancellationToken cancellationToken = default);
    Task<AuthUserDto?> GetCurrentUserAsync(Guid customerId, CancellationToken cancellationToken = default);
    Task<AuthUserDto?> UpdateProfileAsync(Guid customerId, UpdateProfileRequest request, CancellationToken cancellationToken = default);
    Task<AuthUserDto?> ValidateTokenAsync(string token, CancellationToken cancellationToken = default);
    Task RevokeTokenAsync(string token, CancellationToken cancellationToken = default);
}
