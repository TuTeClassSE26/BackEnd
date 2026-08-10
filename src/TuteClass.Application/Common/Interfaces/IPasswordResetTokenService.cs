namespace TuteClass.Application.Common.Interfaces;

public interface IPasswordResetTokenService
{
    Task<string?> ValidateTokenAndGetEmailAsync(string resetToken, CancellationToken cancellationToken = default);

    Task InvalidateTokenAsync(string resetToken, CancellationToken cancellationToken = default);
}
