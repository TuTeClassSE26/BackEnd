using Microsoft.Extensions.Options;
using TuteClass.Application.Common.Interfaces;

namespace TuteClass.Infrastructure.Services;

public sealed class AuthLinkBuilder(IOptions<AuthLinkOptions> options) : IAuthLinkBuilder
{
    private readonly AuthLinkOptions options = options.Value;

    public string BuildEmailVerificationLink(string token)
    {
        return BuildLink(options.EmailVerificationPath, token);
    }

    public string BuildPasswordResetLink(string token)
    {
        return BuildLink(options.PasswordResetPath, token);
    }

    public string BuildClassInvitationLink(string token)
    {
        return BuildLink(options.ClassInvitationPath, token);
    }

    private string BuildLink(string path, string token)
    {
        var baseUrl = string.IsNullOrWhiteSpace(options.FrontendBaseUrl)
            ? "http://localhost:8081"
            : options.FrontendBaseUrl.TrimEnd('/');

        var normalizedPath = path.StartsWith('/') ? path : $"/{path}";
        return $"{baseUrl}{normalizedPath}?token={Uri.EscapeDataString(token)}";
    }
}
