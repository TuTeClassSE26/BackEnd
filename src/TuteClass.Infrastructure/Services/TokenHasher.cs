using System.Security.Cryptography;
using System.Text;
using TuteClass.Application.Common.Interfaces;

namespace TuteClass.Infrastructure.Services;

public sealed class TokenHasher : ITokenHasher
{
    public string Hash(string token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            throw new ArgumentException("Token cannot be empty.", nameof(token));
        }

        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(token));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }
}
