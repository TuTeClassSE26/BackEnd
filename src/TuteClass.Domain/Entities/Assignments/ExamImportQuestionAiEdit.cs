using TuteClass.Domain.Common;

namespace TuteClass.Domain.Entities.Assignments;

public static class ExamImportQuestionAiEditStatuses
{
    public const string Queued = "queued";
    public const string Processing = "processing";
    public const string Completed = "completed";
    public const string Failed = "failed";
}

public class ExamImportQuestionAiEdit : AuditableEntity
{
    public Guid EditId { get; set; } = Guid.NewGuid();

    public Guid JobId { get; set; }

    public Guid QuestionId { get; set; }

    public string Prompt { get; set; } = string.Empty;

    public string RequestJson { get; set; } = "{}";

    public string? ResultJson { get; set; }

    public string Status { get; set; } = ExamImportQuestionAiEditStatuses.Queued;

    public string? ErrorMessage { get; set; }

    public ExamImportJob Job { get; set; } = null!;

    public void MarkProcessing()
    {
        if (Status is ExamImportQuestionAiEditStatuses.Completed or ExamImportQuestionAiEditStatuses.Failed)
        {
            return;
        }

        Status = ExamImportQuestionAiEditStatuses.Processing;
        UpdatedAt = DateTime.UtcNow;
    }

    public void MarkCompleted(string resultJson)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resultJson);
        Status = ExamImportQuestionAiEditStatuses.Completed;
        ResultJson = resultJson;
        ErrorMessage = null;
        UpdatedAt = DateTime.UtcNow;
    }

    public void MarkFailed(string errorMessage)
    {
        Status = ExamImportQuestionAiEditStatuses.Failed;
        ErrorMessage = string.IsNullOrWhiteSpace(errorMessage)
            ? "AI không thể chỉnh câu hỏi này."
            : errorMessage.Trim();
        UpdatedAt = DateTime.UtcNow;
    }
}
