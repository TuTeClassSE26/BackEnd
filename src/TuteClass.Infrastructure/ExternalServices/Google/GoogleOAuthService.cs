using System.Net.Http.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.Models;

namespace TuteClass.Infrastructure.ExternalServices.Google;

public sealed class GoogleOAuthService(
    HttpClient httpClient,
    IOptions<GoogleOAuthOptions> options,
    ILogger<GoogleOAuthService> logger) : IGoogleOAuthService
{
    private readonly GoogleOAuthOptions options = options.Value;

    public async Task<GoogleUserInfo> VerifyIdTokenAsync(
        string idToken,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(options.ClientId))
        {
            logger.LogWarning("Google OAuth client id is not configured.");
            throw new BadRequestException("Google OAuth is not configured.");
        }

        var response = await httpClient.GetFromJsonAsync<GoogleTokenInfo>(
            $"tokeninfo?id_token={Uri.EscapeDataString(idToken)}",
            cancellationToken);

        if (response is null
            || response.Audience != options.ClientId
            || string.IsNullOrWhiteSpace(response.Subject)
            || string.IsNullOrWhiteSpace(response.Email))
        {
            throw new BadRequestException("Google token is invalid.");
        }

        return new GoogleUserInfo(
            response.Subject,
            response.Email,
            string.Equals(response.EmailVerified, "true", StringComparison.OrdinalIgnoreCase),
            response.Name,
            response.Picture);
    }

    private sealed record GoogleTokenInfo(
        [property: JsonPropertyName("sub")] string? Subject,
        [property: JsonPropertyName("aud")] string? Audience,
        [property: JsonPropertyName("email")] string? Email,
        [property: JsonPropertyName("email_verified")] string? EmailVerified,
        [property: JsonPropertyName("name")] string? Name,
        [property: JsonPropertyName("picture")] string? Picture);
}
