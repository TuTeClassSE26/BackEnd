using System.Text.RegularExpressions;

namespace TuteClass.Application.Services.Assignments.Helpers;

public static partial class ExamImportErrorSanitizer
{
    public const string StorageFailureCode = "STORAGE_UPLOAD_FAILED";
    public const string StorageFailureMessage = "Không thể lưu tệp đề thi vào hệ thống lưu trữ.";
    public const string DispatchFailureCode = "AI_DISPATCH_FAILED";
    public const string DispatchFailureMessage = "Không thể gửi đề thi tới dịch vụ xử lý.";
    public const string AiFailureMessage = "Dịch vụ AI không thể xử lý tệp đề thi này.";

    public static string SanitizeCode(string? rawCode, string fallback = "AI_PROCESSING_ERROR")
    {
        var value = string.IsNullOrWhiteSpace(rawCode) ? fallback : rawCode.Trim();
        value = UnsafeCodeCharacters().Replace(value, "_").Trim('_');
        if (string.IsNullOrWhiteSpace(value)) value = fallback;
        return value[..Math.Min(value.Length, 100)].ToUpperInvariant();
    }

    public static string SafeAiMessage(string? _) => AiFailureMessage;

    [GeneratedRegex("[^A-Za-z0-9._-]+", RegexOptions.CultureInvariant)]
    private static partial Regex UnsafeCodeCharacters();
}
