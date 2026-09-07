namespace TuteClass.Application.Services.Assignments.Models;

public sealed class ExamImportOptions
{
    public const string SectionName = "ExamImport";

    /// <summary>
    /// Maximum allowed file size for exam import in megabytes (MB). Default is 50 MB.
    /// </summary>
    public int MaxFileSizeMb { get; set; } = 50;

    public int MaxDocxEntryCount { get; set; } = 5000;

    public int MaxDocxUncompressedSizeMb { get; set; } = 100;

    public int MaxDocxXmlPartSizeBytes { get; set; } = 5 * 1024 * 1024;
}
