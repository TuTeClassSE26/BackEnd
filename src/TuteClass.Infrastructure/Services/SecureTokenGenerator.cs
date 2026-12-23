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

    public string GenerateNumericCode(int length = 6)
    {
        if (length <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(length), "Code length must be greater than 0.");
        }

        var maxExclusive = (int)Math.Pow(10, length);
        var code = RandomNumberGenerator.GetInt32(0, maxExclusive);

        return code.ToString($"D{length}");
    }
}
