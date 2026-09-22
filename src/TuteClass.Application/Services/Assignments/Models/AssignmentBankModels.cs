namespace TuteClass.Application.Services.Assignments.Models;

public static class FolderDeleteModes
{
    public const string MoveToRoot = "MOVE_TO_ROOT"; // For nested folders, promote to the parent.
    public const string RemoveFromBank = "REMOVE_FROM_BANK";
}

public sealed record BankAssignmentDto(Guid AssignmentId, string Title, Guid? FolderId, string Status,
    Guid ClassId, Guid? SessionId, Guid? LessonId, DateTime CreatedAt, Guid ConcurrencyToken);
public sealed record AssignmentBankPage(IReadOnlyList<BankAssignmentDto> Items, int TotalCount, int Page, int PageSize);
public sealed record AssignmentFolderDto(Guid FolderId, Guid? ParentFolderId, string Name, Guid ConcurrencyToken);
public sealed record AssignmentFolderListItem(Guid FolderId, Guid? ParentFolderId, string Name,
    Guid ConcurrencyToken, int AssignmentCount, int SubtreeAssignmentCount, int DescendantFolderCount);
public sealed record AssignmentFolderListing(IReadOnlyList<AssignmentFolderListItem> Items,
    IReadOnlyList<AssignmentFolderDto> Breadcrumbs);
public sealed record DeleteAssignmentFolderResult(Guid FolderId, string Mode, int AffectedAssignmentCount,
    int DeletedFolderCount, Guid? DestinationFolderId);
