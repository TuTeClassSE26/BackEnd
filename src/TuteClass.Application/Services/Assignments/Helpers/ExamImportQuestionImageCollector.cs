namespace TuteClass.Application.Services.Assignments.Helpers;

/// <summary>
/// Builds S3 object keys for AI edit: question ImageKey plus markdown images
/// and PDF/DOCX attachments in the stem, options, and extra markdown (explanation).
/// Missing files are skipped by the worker, not here.
/// </summary>
public static class ExamImportQuestionImageCollector
{
    public const int MaxImages = 5;
    public const int MaxDocuments = 3;

    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".webp", ".gif"
    };

    public static IReadOnlyList<string> CollectObjectKeys(
        Guid jobId,
        string? imageKey,
        string? content,
        IEnumerable<string?>? optionContents = null)
    {
        var filenames = CollectFilenames(imageKey, content, optionContents);
        var keys = new List<string>(filenames.Count * 2);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var filename in filenames)
        {
            TryAdd(keys, seen, ExamImportStorageKeyHelper.BuildFigureKey(jobId, filename));
            if (IsImageFilename(filename))
            {
                TryAdd(keys, seen, ExamImportStorageKeyHelper.BuildCropKey(jobId, filename));
            }
        }

        return keys;
    }

    public static IReadOnlyList<string> CollectFilenames(
        string? imageKey,
        string? content,
        IEnumerable<string?>? optionContents = null)
    {
        var extras = (optionContents ?? []).ToArray();
        var names = new List<string>(MaxImages + MaxDocuments);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        TryAddFilename(names, seen, ExamImportResultLoader.NormalizeQuestionImageKey(imageKey), MaxImages);

        foreach (var filename in ExamImportResultLoader.ExtractMarkdownImageFilenames(content))
        {
            TryAddFilename(names, seen, filename, MaxImages);
        }

        foreach (var extra in extras)
        {
            foreach (var filename in ExamImportResultLoader.ExtractMarkdownImageFilenames(extra))
            {
                TryAddFilename(names, seen, filename, MaxImages);
            }
        }

        var documentCap = names.Count + MaxDocuments;
        foreach (var filename in ExamImportResultLoader.ExtractMarkdownDocumentFilenames(content))
        {
            TryAddFilename(names, seen, filename, documentCap);
        }

        foreach (var extra in extras)
        {
            foreach (var filename in ExamImportResultLoader.ExtractMarkdownDocumentFilenames(extra))
            {
                TryAddFilename(names, seen, filename, documentCap);
            }
        }

        return names;
    }

    private static void TryAddFilename(List<string> names, HashSet<string> seen, string? filename, int cap)
    {
        if (names.Count >= cap || string.IsNullOrWhiteSpace(filename) || !seen.Add(filename))
        {
            return;
        }

        names.Add(filename);
    }

    private static bool IsImageFilename(string filename)
        => ImageExtensions.Contains(Path.GetExtension(filename));

    private static void TryAdd(List<string> keys, HashSet<string> seen, string key)
    {
        if (seen.Add(key))
        {
            keys.Add(key);
        }
    }
}
