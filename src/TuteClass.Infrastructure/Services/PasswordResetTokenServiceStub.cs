using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.Exceptions;

namespace TuteClass.Infrastructure.Services;

/// <summary>
/// Stub implementation of IPasswordResetTokenService for compilation and DI resolution.
/// Full email-based token issuance/validation will be integrated when Password Recovery feature is merged.
/// </summary>
public sealed class PasswordResetTokenServiceStub : IPasswordResetTokenService
{
    public Task<string?> ValidateTokenAndGetEmailAsync(string resetToken, CancellationToken cancellationToken = default)
    {
        throw new ServiceUnavailableException(
            "Password reset is unavailable until the password recovery service is configured.");
    }

    public Task InvalidateTokenAsync(string resetToken, CancellationToken cancellationToken = default)
    {
        throw new ServiceUnavailableException(
            "Password reset is unavailable until the password recovery service is configured.");
    }
}
