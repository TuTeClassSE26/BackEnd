using TuteClass.Application.Common.Models;

namespace TuteClass.Application.Common.Interfaces;

public interface IGoogleOAuthService
{
    Task<GoogleUserInfo> VerifyIdTokenAsync(string idToken, CancellationToken cancellationToken = default);
}
