namespace TuteClass.Application.Services.ExamImports;

public static class ExamImportStorageKeyHelper
{
    public static string BuildOriginalKey(Guid jobId, string originalFileName)
    {
        var extension = Path.GetExtension(originalFileName)?.ToLowerInvariant();
        var normalizedExtension = extension switch
        {
            ".docx" => ".docx",
            _ => ".pdf"
        };

        return $"imports/{jobId}/original/source{normalizedExtension}";
    }

    public static string BuildPreviewKey(Guid jobId) => $"imports/{jobId}/preview/preview.pdf";

    public static string BuildResultKey(Guid jobId) => $"imports/{jobId}/result/result.json";
}
