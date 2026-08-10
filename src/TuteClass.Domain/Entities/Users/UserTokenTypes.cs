namespace TuteClass.Domain.Entities.Users;

public static class UserTokenTypes
{
    public const string EmailVerification = "EmailVerification";
    public const string PasswordReset = "PasswordReset";

    public static bool IsValid(string tokenType)
    {
        return tokenType is EmailVerification or PasswordReset;
    }
}
