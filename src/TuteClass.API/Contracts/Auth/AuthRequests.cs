namespace TuteClass.API.Contracts.Auth;

public sealed record RegisterRequest(
    string FullName,
    string Email,
    string Password,
    string? Role);

public sealed record LoginRequest(string Email, string Password);

public sealed record RefreshTokenRequest(string RefreshToken);

public sealed record LogoutRequest(string RefreshToken);

public sealed record RequestEmailVerificationRequest(string Email);

public sealed record VerifyEmailRequest(string Token);

public sealed record ForgotPasswordRequest(string Email);

public sealed record ResetPasswordRequest(
    string Otp,
    string NewPassword);

public sealed record GoogleLoginRequest(string IdToken, string? Role);
