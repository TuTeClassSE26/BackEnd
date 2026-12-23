namespace TuteClass.Domain.Enums;

public enum ExamImportStatus
{
    Queued = 1,
    Uploading = 2,
    Processing = 3,
    ReviewRequired = 4,
    Verified = 5,
    Published = 6,
    Failed = 7
}
