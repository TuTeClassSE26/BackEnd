using Microsoft.AspNetCore.Identity;
using TuteClass.Application.Common.Interfaces;

namespace TuteClass.Infrastructure.Services;

/// <summary>
/// Wraps ASP.NET Core Identity PasswordHasher for Application use.
/// Shared by Auth (Huy) and Users ChangePassword (Kiệt).
/// </summary>
public sealed class PasswordHasher : IPasswordHasher
{
    private readonly PasswordHasher<object> _hasher = new();

    public string Hash(string password)
        => _hasher.HashPassword(new object(), password);

    public bool Verify(string password, string passwordHash)
    {
        var result = _hasher.VerifyHashedPassword(new object(), passwordHash, password);
        return result is PasswordVerificationResult.Success
            or PasswordVerificationResult.SuccessRehashNeeded;
    }
}
