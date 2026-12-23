namespace TuteClass.Application.Services.Auth;

/// <summary>Wording and codes shown to a user whose account an administrator has locked.</summary>
public static class AccountMessages
{
    public const string LockedCode = "AccountLocked";
    public const string SupportEmail = "tuteclass.support@gmail.com";

    public static string Locked(string? status) =>
        string.Equals(status, "Inactive", StringComparison.OrdinalIgnoreCase)
            ? $"Tài khoản của bạn đã bị vô hiệu hóa bởi quản trị viên. Vui lòng liên hệ {SupportEmail} để được hỗ trợ."
            : $"Tài khoản của bạn đã bị khóa bởi quản trị viên. Vui lòng liên hệ {SupportEmail} để được hỗ trợ.";
}
