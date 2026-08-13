namespace TuteClass.Application.Services.Auth.Models;

public sealed record RegisterResponseDto(
    Guid UserId,
    string FullName,
    string Email,
    string RoleName,
    bool EmailVerified,
    DateTime EmailVerificationExpiresAt,
    DateTime ResendAvailableAt,
    DateTime CreatedAt);

public sealed record AuthUserDto(
    Guid UserId,
    string FullName,
    string Email,
    string RoleName,
    bool IsFirstLogin);

public sealed record AuthResponseDto(
    string AccessToken,
    string RefreshToken,
    DateTime AccessTokenExpiresAt,
    DateTime RefreshTokenExpiresAt,
    AuthUserDto User);

public sealed record ForgotPasswordResponseDto(
    int OtpExpiresInMinutes,
    DateTime OtpExpiresAt,
    DateTime ResendAvailableAt);

public sealed record EmailVerificationResponseDto(
    int TokenExpiresInMinutes,
    DateTime TokenExpiresAt,
    DateTime ResendAvailableAt);

public sealed record RegisterInput(string FullName, string Email, string Password, string? Role);

public sealed record LoginInput(string Email, string Password);

public sealed record RefreshTokenInput(string RefreshToken);

public sealed record LogoutInput(string RefreshToken);

public sealed record RequestEmailVerificationInput(string Email);

public sealed record VerifyEmailInput(string Token);

public sealed record ForgotPasswordInput(string Email);

public sealed record ResetPasswordInput(string Otp, string NewPassword);

public sealed record GoogleLoginInput(string IdToken, string? Role);
