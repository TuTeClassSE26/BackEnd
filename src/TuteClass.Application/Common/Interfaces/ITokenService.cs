using TuteClass.Domain.Entities.Users;
using TuteClass.Application.Common.Models;

namespace TuteClass.Application.Common.Interfaces;

public interface ITokenService
{
    AccessTokenResult GenerateAccessToken(User user, string roleName);

    string GenerateRefreshToken();

    string HashRefreshToken(string refreshToken);

    int RefreshTokenExpirationDays { get; }
}
