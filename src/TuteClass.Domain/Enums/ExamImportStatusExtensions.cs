namespace TuteClass.Domain.Enums;

public static class ExamImportStatusExtensions
{
    public static string ToApiValue(this ExamImportStatus status) => status switch
    {
        ExamImportStatus.Queued => "QUEUED",
        ExamImportStatus.Uploading => "UPLOADING",
        ExamImportStatus.Processing => "PROCESSING",
        ExamImportStatus.ReviewRequired => "REVIEW_REQUIRED",
        ExamImportStatus.Verified => "VERIFIED",
        ExamImportStatus.Published => "PUBLISHED",
        ExamImportStatus.Failed => "FAILED",
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Unknown exam import status.")
    };
}
