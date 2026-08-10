using System.Security.Cryptography;
using TuteClass.Application.Common.Interfaces;

namespace TuteClass.Infrastructure.Services;

public sealed class SecureTokenGenerator : ISecureTokenGenerator
{
    public string GenerateToken(int byteLength = 32)
    {
        if (byteLength < 16)
        {
            throw new ArgumentOutOfRangeException(nameof(byteLength), "Token byte length must be at least 16.");
        }

        return Convert.ToBase64String(RandomNumberGenerator.GetBytes(byteLength))
            .Replace("+", "-")
            .Replace("/", "_")
            .TrimEnd('=');
    }
}
