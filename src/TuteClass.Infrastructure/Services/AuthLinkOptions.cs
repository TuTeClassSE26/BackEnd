namespace TuteClass.Infrastructure.Services;

public sealed class AuthLinkOptions
{
    public const string SectionName = "AuthLinks";

    public string FrontendBaseUrl { get; set; } = string.Empty;

    public string EmailVerificationPath { get; set; } = "/verify-email";

    public string PasswordResetPath { get; set; } = "/reset-password";

    public string ClassInvitationPath { get; set; } = "/join-class";
}
