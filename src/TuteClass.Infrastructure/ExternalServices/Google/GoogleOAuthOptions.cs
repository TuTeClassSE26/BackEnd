namespace TuteClass.Infrastructure.ExternalServices.Google;

public sealed class GoogleOAuthOptions
{
    public const string SectionName = "GoogleOAuth";

    public string ClientId { get; set; } = string.Empty;
}
