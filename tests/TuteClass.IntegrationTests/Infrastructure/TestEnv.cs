namespace TuteClass.IntegrationTests.Infrastructure;

/// <summary>
/// Địa chỉ của stack Docker test. Có thể ghi đè bằng biến môi trường
/// (vd chạy trong CI hoặc trỏ sang stack khác).
/// </summary>
public static class TestEnv
{
    public static string ApiBaseUrl => Get("TC_API_URL", "http://localhost:18080");
    public static string MailpitUrl => Get("TC_MAILPIT_URL", "http://localhost:18025");
    public static string DbConnectionString => Get(
        "TC_DB_CONNECTION",
        "Host=localhost;Port=15434;Database=TuteClassTestDb;Username=tuteclass_test;Password=tuteclass_test");

    /// <summary>Mật khẩu chung của tài khoản seed (docs/DATABASE_SEEDING.md).</summary>
    public const string SeedPassword = "Password123!";
    public const string TeacherEmail = "teacher@tuteclass.local";
    public const string AdminEmail = "admin@tuteclass.local";
    public const string Student1Email = "student1@tuteclass.local";
    public const string Student2Email = "student2@tuteclass.local";

    /// <summary>Lớp mẫu Toán 9B của teacher@tuteclass.local.</summary>
    public static readonly Guid Toan9BClassId = Guid.Parse("e2a78d5e-c0d9-40d2-86b3-fa31811a95f9");

    /// <summary>Hậu tố duy nhất cho mỗi lần chạy, để dữ liệu test không trùng nhau.</summary>
    public static readonly string RunId = DateTime.UtcNow.ToString("MMddHHmmss");

    public static string UniqueEmail(string prefix) =>
        $"it-{prefix}-{RunId}-{Guid.NewGuid().ToString("N")[..6]}@tuteclass.test";

    private static string Get(string key, string fallback) =>
        Environment.GetEnvironmentVariable(key) is { Length: > 0 } v ? v : fallback;
}
