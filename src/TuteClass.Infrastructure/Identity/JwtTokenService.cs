using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.Models;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Infrastructure.Identity;

public sealed class JwtTokenService(
    IOptions<JwtOptions> jwtOptions,
    IDateTime dateTime) : ITokenService
{
    private readonly JwtOptions _jwtOptions = jwtOptions.Value;

    public int RefreshTokenExpirationDays => _jwtOptions.RefreshTokenExpirationDays;

    public AccessTokenResult GenerateAccessToken(User user, string roleName)
    {
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_jwtOptions.SecretKey));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

        var utcNow = TruncateToWholeSecond(dateTime.UtcNow);
        var expiresAt = utcNow.AddMinutes(_jwtOptions.AccessTokenExpirationMinutes);

        var claims = new List<Claim>
        {
            new Claim(JwtRegisteredClaimNames.Sub, user.UserId.ToString()),
            new Claim(ClaimTypes.NameIdentifier, user.UserId.ToString()),
            new Claim(ClaimTypes.Email, user.Email),
            new Claim(JwtRegisteredClaimNames.Email, user.Email),
            new Claim(ClaimTypes.Role, roleName),
            new Claim("role", roleName),
            new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString())
        };

        var tokenDescriptor = new SecurityTokenDescriptor
        {
            Issuer = _jwtOptions.Issuer,
            Audience = _jwtOptions.Audience,
            Subject = new ClaimsIdentity(claims),
            NotBefore = utcNow,
            Expires = expiresAt,
            SigningCredentials = credentials
        };
        var tokenHandler = new JwtSecurityTokenHandler();
        var token = tokenHandler.CreateToken(tokenDescriptor);

        return new AccessTokenResult(
            tokenHandler.WriteToken(token),
            expiresAt);
    }

    public string GenerateRefreshToken()
    {
        var randomBytes = RandomNumberGenerator.GetBytes(64);
        return Convert.ToBase64String(randomBytes);
    }

    public string HashRefreshToken(string refreshToken)
    {
        var bytes = Encoding.UTF8.GetBytes(refreshToken);
        var hashBytes = SHA256.HashData(bytes);
        return Convert.ToHexString(hashBytes).ToLowerInvariant();
    }

    private static DateTime TruncateToWholeSecond(DateTime value)
    {
        var utcValue = value.Kind == DateTimeKind.Utc ? value : value.ToUniversalTime();
        return DateTimeOffset.FromUnixTimeSeconds(
            new DateTimeOffset(utcValue).ToUnixTimeSeconds()).UtcDateTime;
    }
}
