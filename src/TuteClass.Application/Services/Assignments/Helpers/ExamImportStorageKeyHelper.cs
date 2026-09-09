namespace TuteClass.Application.Services.Assignments.Helpers;

public static class ExamImportStorageKeyHelper
{
    public static string BuildOriginalKey(Guid jobId, string originalFileName)
    {
        var extension = Path.GetExtension(originalFileName)?.ToLowerInvariant();
        var normalizedExtension = extension switch
        {
            ".docx" => ".docx",
            ".pptx" => ".pptx",
            ".doc" => ".doc",
            ".wpd" => ".wpd",
            ".odt" => ".odt",
            _ => ".pdf"
        };

        return $"imports/{jobId}/original/source{normalizedExtension}";
    }

    public static string BuildPreviewKey(Guid jobId) => $"imports/{jobId}/preview.pdf";

    public static string BuildResultKey(Guid jobId) => $"imports/{jobId}/result.json";

    public static string BuildCropKey(Guid jobId, string filename)
    {
        var safeName = filename.Trim().Replace('\\', '/').Split('/').LastOrDefault() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(safeName) || safeName is "." or "..")
        {
            throw new ArgumentException("Crop filename must be a non-empty basename.", nameof(filename));
        }

        return $"imports/{jobId}/crops/{safeName}";
    }

    public static string BuildFigureKey(Guid jobId, string filename)
    {
        var safeName = filename.Trim().Replace('\\', '/').Split('/').LastOrDefault() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(safeName) || safeName is "." or "..")
        {
            throw new ArgumentException("Figure filename must be a non-empty basename.", nameof(filename));
        }

        return $"imports/{jobId}/figures/{safeName}";
    }
}
