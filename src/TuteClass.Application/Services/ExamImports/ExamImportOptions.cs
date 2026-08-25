namespace TuteClass.Application.Services.ExamImports;

public sealed class ExamImportOptions
{
    public const string SectionName = "ExamImport";

    /// <summary>
    /// Maximum allowed file size for exam import in megabytes (MB). Default is 50 MB.
    /// </summary>
    public int MaxFileSizeMb { get; set; } = 50;
}
