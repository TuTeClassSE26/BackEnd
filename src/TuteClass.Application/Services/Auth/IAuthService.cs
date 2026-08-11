using TuteClass.Application.Services.Auth.Models;

namespace TuteClass.Application.Services.Auth;

public interface IAuthService
{
    Task<RegisterResponseDto> RegisterAsync(RegisterInput input, CancellationToken cancellationToken = default);

    Task<AuthResponseDto> LoginAsync(LoginInput input, CancellationToken cancellationToken = default);

    Task<AuthResponseDto> RefreshTokenAsync(RefreshTokenInput input, CancellationToken cancellationToken = default);

    Task LogoutAsync(LogoutInput input, CancellationToken cancellationToken = default);

    Task<EmailVerificationResponseDto> RequestEmailVerificationAsync(RequestEmailVerificationInput input, CancellationToken cancellationToken = default);

    Task VerifyEmailAsync(VerifyEmailInput input, CancellationToken cancellationToken = default);

    Task<ForgotPasswordResponseDto> ForgotPasswordAsync(ForgotPasswordInput input, CancellationToken cancellationToken = default);

    Task ResetPasswordAsync(ResetPasswordInput input, CancellationToken cancellationToken = default);

    Task<AuthResponseDto> GoogleLoginAsync(GoogleLoginInput input, CancellationToken cancellationToken = default);
}
