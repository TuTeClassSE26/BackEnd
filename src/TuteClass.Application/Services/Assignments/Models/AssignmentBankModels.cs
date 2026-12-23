namespace TuteClass.Application.Services.Assignments.Models;

public static class FolderDeleteModes
{
    public const string MoveToRoot = "MOVE_TO_ROOT"; // For nested folders, promote to the parent.
    public const string RemoveFromBank = "REMOVE_FROM_BANK";
}

/// <param name="ReuseCount">How many times the assignment was given again from the bank (copies).</param>
public sealed record BankAssignmentDto(Guid AssignmentId, string Title, Guid? FolderId, string Status,
    Guid ClassId, Guid? SessionId, Guid? LessonId, DateTime CreatedAt, Guid ConcurrencyToken,
    string? ClassName = null, bool IsExam = false, int QuestionCount = 0, int ReuseCount = 0);
public sealed record AssignmentBankPage(IReadOnlyList<BankAssignmentDto> Items, int TotalCount, int Page, int PageSize);
public sealed record AssignmentFolderDto(Guid FolderId, Guid? ParentFolderId, string Name, Guid ConcurrencyToken);
public sealed record AssignmentFolderListItem(Guid FolderId, Guid? ParentFolderId, string Name,
    Guid ConcurrencyToken, int AssignmentCount, int SubtreeAssignmentCount, int DescendantFolderCount);
public sealed record AssignmentFolderListing(IReadOnlyList<AssignmentFolderListItem> Items,
    IReadOnlyList<AssignmentFolderDto> Breadcrumbs);
public sealed record BankQuestionOptionDto(string Content, bool IsCorrect);
public sealed record BankQuestionDto(Guid QuestionId, int OrderIndex, string QuestionType, string Content, decimal Score,
    IReadOnlyList<BankQuestionOptionDto> Options);
/// <summary>One time the bank assignment was given again (a copy in a class).</summary>
public sealed record BankReuseDto(Guid AssignmentId, Guid ClassId, string? ClassName, DateTime? SessionStart,
    DateTime? Deadline, string Status, DateTime CreatedAt);
public sealed record BankAssignmentDetailDto(Guid AssignmentId, string Title, string? Description, bool IsExam, string Status,
    Guid ClassId, string? ClassName, string? GradeLevel, decimal? TotalScore, int? DurationMinutes, DateTime CreatedAt,
    Guid ConcurrencyToken, IReadOnlyList<BankQuestionDto> Questions, IReadOnlyList<BankReuseDto> Reuses);
public sealed record BankReuseSessionDto(Guid SessionId, DateTime StartDateTime, DateTime EndDateTime, string? LessonTitle);
/// <summary>A class of the teacher (same subject and grade as the bank assignment) with its upcoming scheduled sessions.</summary>
public sealed record BankReuseTargetDto(Guid ClassId, string ClassName, bool IsOriginalClass,
    IReadOnlyList<BankReuseSessionDto> Sessions);
public sealed record ReuseBankAssignmentInput(Guid SessionId, DateTime Deadline, int? DurationMinutes, string? Title);
public sealed record CreateBankDraftInput(Guid SessionId, string? Title);
/// <param name="VisualCount">Questions whose AI stem figure is not copied into the draft (the teacher can add it again).</param>
public sealed record BankDraftDto(Guid JobId, Guid ClassId, Guid SessionId, Guid SubjectId, string GradeId, string Title, int QuestionCount, int VisualCount);
public sealed record ReusedAssignmentDto(Guid AssignmentId, Guid SourceAssignmentId, Guid ClassId, Guid SessionId,
    string Title, DateTime Deadline, int QuestionCount);
public sealed record DeleteAssignmentFolderResult(Guid FolderId, string Mode, int AffectedAssignmentCount,
    int DeletedFolderCount, Guid? DestinationFolderId);
