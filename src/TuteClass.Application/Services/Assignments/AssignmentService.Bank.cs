using System.Text;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Assignments;

public sealed partial class AssignmentService
{
    public async Task<AssignmentBankPage> GetAssignmentBankAsync(Guid? folderId, string? search,
        int page = 1, int pageSize = 20, Guid? forClassId = null, CancellationToken cancellationToken = default)
    {
        ValidateBankId(folderId);
        if (page < 1 || pageSize is < 1 or > 100 || (long)(page - 1) * pageSize > int.MaxValue
            || search?.Length > 255)
            throw new BadRequestException("Invalid bank search or pagination.");
        var teacher = await TeacherAuthorizationHelper.RequireTeacherAsync(currentUser, userRepository, logger, cancellationToken);
        if (folderId.HasValue) await RequireBankFolderAsync(folderId.Value, teacher.TeacherId, cancellationToken);
        // Choosing for a class: only assignments of the same subject and grade (the ones it can be given to).
        (Guid SubjectId, string GradeLevel)? scope = null;
        if (forClassId.HasValue)
        {
            var facts = await assignmentRepository.GetClassFactsAsync(forClassId.Value, cancellationToken)
                        ?? throw new NotFoundException("Không tìm thấy lớp.");
            scope = (facts.SubjectId, facts.GradeLevel);
        }

        return await assignmentRepository.GetBankPageAsync(teacher.TeacherId, folderId, search, page, pageSize, scope, cancellationToken);
    }

    public async Task<AssignmentFolderListing> GetAssignmentFoldersAsync(Guid? parentFolderId, CancellationToken cancellationToken = default)
    {
        ValidateBankId(parentFolderId);
        var teacher = await TeacherAuthorizationHelper.RequireTeacherAsync(currentUser, userRepository, logger, cancellationToken);
        if (parentFolderId.HasValue) await RequireBankFolderAsync(parentFolderId.Value, teacher.TeacherId, cancellationToken);
        var folders = await assignmentRepository.GetBankFoldersAsync(teacher.TeacherId, cancellationToken);
        var counts = await assignmentRepository.GetBankFolderCountsAsync(teacher.TeacherId, cancellationToken);
        var byId = folders.ToDictionary(f => f.FolderId);
        var breadcrumbs = Ancestors(parentFolderId, byId).Reverse().Select(MapBankFolder).ToList();
        var items = folders.Where(f => f.ParentFolderId == parentFolderId).OrderBy(f => f.NormalizedName).ThenBy(f => f.FolderId)
            .Select(f =>
            {
                var subtree = Subtree(f.FolderId, folders);
                return new AssignmentFolderListItem(f.FolderId, f.ParentFolderId, f.Name, f.ConcurrencyToken,
                    counts.GetValueOrDefault(f.FolderId), subtree.Sum(id => counts.GetValueOrDefault(id)), subtree.Count - 1);
            }).ToList();
        return new(items, breadcrumbs);
    }

    public Task<AssignmentFolderDto> CreateAssignmentFolderAsync(string name, Guid? parentFolderId, CancellationToken cancellationToken = default)
        => WriteBankAsync<AssignmentFolderDto>(async (teacherId, folders) =>
        {
            ValidateBankId(parentFolderId);
            if (parentFolderId.HasValue) await RequireBankFolderAsync(parentFolderId.Value, teacherId, cancellationToken);
            var (display, normalized) = NormalizeBankFolderName(name);
            EnsureBankFolderName(folders, parentFolderId, normalized);
            var folder = new AssignmentFolder { TeacherId = teacherId, ParentFolderId = parentFolderId, Name = display, NormalizedName = normalized };
            await assignmentRepository.AddBankFolderAsync(folder, cancellationToken);
            TouchBankAncestors(parentFolderId, folders);
            return () => MapBankFolder(folder);
        }, cancellationToken);

    public Task<AssignmentFolderDto> RenameAssignmentFolderAsync(Guid folderId, string name, Guid expectedVersion, CancellationToken cancellationToken = default)
        => WriteBankAsync<AssignmentFolderDto>(async (teacherId, folders) =>
        {
            var folder = await RequireBankFolderAsync(folderId, teacherId, cancellationToken);
            RequireBankVersion(folder.ConcurrencyToken, expectedVersion);
            var (display, normalized) = NormalizeBankFolderName(name);
            EnsureBankFolderName(folders, folder.ParentFolderId, normalized, folderId);
            folder.Name = display;
            folder.NormalizedName = normalized;
            TouchBankAncestors(folderId, folders);
            return () => MapBankFolder(folder);
        }, cancellationToken);

    public Task<AssignmentFolderDto> MoveAssignmentFolderAsync(Guid folderId, Guid? parentFolderId, Guid expectedVersion, CancellationToken cancellationToken = default)
        => WriteBankAsync<AssignmentFolderDto>(async (teacherId, folders) =>
        {
            ValidateBankId(parentFolderId);
            var folder = await RequireBankFolderAsync(folderId, teacherId, cancellationToken);
            RequireBankVersion(folder.ConcurrencyToken, expectedVersion);
            if (parentFolderId.HasValue) await RequireBankFolderAsync(parentFolderId.Value, teacherId, cancellationToken);
            if (parentFolderId.HasValue && Subtree(folderId, folders).Contains(parentFolderId.Value))
                throw new ConflictException("A folder cannot be moved into itself or its descendants.", "FOLDER_CYCLE");
            EnsureBankFolderName(folders, parentFolderId, folder.NormalizedName, folderId);
            if (folder.ParentFolderId != parentFolderId)
            {
                TouchBankAncestors(folderId, folders);
                folder.ParentFolderId = parentFolderId;
                TouchBankAncestors(folderId, folders);
            }
            return () => MapBankFolder(folder);
        }, cancellationToken);

    public Task<BankAssignmentDto> MoveBankAssignmentAsync(Guid assignmentId, Guid? folderId, Guid expectedVersion, CancellationToken cancellationToken = default)
        => WriteBankAsync<BankAssignmentDto>(async (teacherId, folders) =>
        {
            ValidateBankId(assignmentId);
            ValidateBankId(folderId);
            var assignment = await assignmentRepository.GetBankAssignmentAsync(assignmentId, cancellationToken)
                ?? throw new NotFoundException("Assignment", assignmentId);
            if (assignment.CreatedByTeacherId != teacherId) throw BankForbidden();
            RequireBankVersion(assignment.ConcurrencyToken, expectedVersion);
            if (!IsBankVisible(assignment))
                throw new ConflictException("This assignment is not in the bank.", "ASSIGNMENT_NOT_IN_BANK");
            if (folderId.HasValue) await RequireBankFolderAsync(folderId.Value, teacherId, cancellationToken);
            if (assignment.FolderId != folderId)
            {
                TouchBankAncestors(assignment.FolderId, folders);
                TouchBankAncestors(folderId, folders);
                assignment.FolderId = folderId;
            }
            return () => MapBankAssignment(assignment);
        }, cancellationToken);

    public Task<DeleteAssignmentFolderResult> DeleteAssignmentFolderAsync(Guid folderId, string mode, Guid expectedVersion, CancellationToken cancellationToken = default)
        => WriteBankAsync<DeleteAssignmentFolderResult>(async (teacherId, folders) =>
        {
            if (mode is not (FolderDeleteModes.MoveToRoot or FolderDeleteModes.RemoveFromBank))
                throw new BadRequestException("mode must be MOVE_TO_ROOT or REMOVE_FROM_BANK.");
            var folder = await RequireBankFolderAsync(folderId, teacherId, cancellationToken);
            RequireBankVersion(folder.ConcurrencyToken, expectedVersion);
            var remove = mode == FolderDeleteModes.RemoveFromBank;
            var affectedIds = remove ? Subtree(folderId, folders) : new HashSet<Guid> { folderId };
            var children = folders.Where(f => f.ParentFolderId == folderId).ToList();
            if (!remove)
            {
                // Reject before any writes. Do not merge or silently rename promoted folders.
                foreach (var child in children)
                    EnsureBankFolderName(folders.Where(f => f.FolderId != folderId), folder.ParentFolderId, child.NormalizedName, child.FolderId);
            }
            var assignments = await assignmentRepository.GetAssignmentsInBankFoldersAsync(teacherId, affectedIds, cancellationToken);
            var affectedCount = assignments.Count(IsBankVisible);
            var now = DateTime.UtcNow;
            TouchBankAncestors(folder.ParentFolderId, folders);
            foreach (var assignment in assignments)
            {
                assignment.FolderId = remove ? null : folder.ParentFolderId;
                if (remove)
                {
                    assignment.IsRemovedFromBank = true;
                    assignment.BankRemovedAt = now;
                    assignment.BankRemovedByUserId = currentUser.UserId;
                }
            }
            foreach (var deleted in folders.Where(f => affectedIds.Contains(f.FolderId)))
            {
                deleted.IsDeleted = true;
                deleted.DeletedAt = now;
                deleted.DeletedByUserId = currentUser.UserId;
            }
            if (!remove && children.Count > 0)
            {
                // Free the deleted parent's sibling name before promoting children. Both saves
                // remain in the same transaction; a later failure rolls back the earlier SQL too.
                await unitOfWork.SaveChangesAsync(cancellationToken);
                foreach (var child in children)
                {
                    child.ParentFolderId = folder.ParentFolderId;
                    child.ConcurrencyToken = Guid.NewGuid();
                }
            }
            logger.LogInformation("Bank folder deletion: TeacherId={TeacherId}, FolderId={FolderId}, Mode={Mode}, Assignments={Count}",
                teacherId, folderId, mode, affectedCount);
            return () => new DeleteAssignmentFolderResult(folderId, mode, affectedCount, affectedIds.Count,
                remove ? null : folder.ParentFolderId);
        }, cancellationToken);

    private async Task<T> WriteBankAsync<T>(Func<Guid, List<AssignmentFolder>, Task<Func<T>>> operation, CancellationToken cancellationToken)
    {
        var teacher = await TeacherAuthorizationHelper.RequireTeacherAsync(currentUser, userRepository, logger, cancellationToken);
        await using var transaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        try
        {
            await assignmentRepository.LockAssignmentBankAsync(teacher.TeacherId, cancellationToken);
            var folders = await assignmentRepository.GetBankFoldersAsync(teacher.TeacherId, cancellationToken);
            var result = await operation(teacher.TeacherId, folders);
            await unitOfWork.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return result(); // Map AFTER SaveChanges refreshes concurrency tokens.
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            unitOfWork.ClearTrackedChanges();
            throw;
        }
    }

    private async Task<AssignmentFolder> RequireBankFolderAsync(Guid folderId, Guid teacherId, CancellationToken cancellationToken)
    {
        ValidateBankId(folderId);
        var folder = await assignmentRepository.GetBankFolderAsync(folderId, cancellationToken)
            ?? throw new NotFoundException("AssignmentFolder", folderId);
        if (folder.TeacherId != teacherId) throw BankForbidden();
        return folder;
    }

    private ForbiddenException BankForbidden()
    {
        logger.LogWarning("Unauthorized assignment bank access by UserId={UserId}", currentUser.UserId);
        return new ForbiddenException("You can only organize your own assignments and folders.");
    }

    private static void ValidateBankId(Guid? id)
    {
        if (id == Guid.Empty) throw new BadRequestException("An empty UUID is not valid. Use null for Root.");
    }

    private static void RequireBankVersion(Guid actual, Guid expected)
    {
        if (expected == Guid.Empty) throw new BadRequestException("expectedVersion is required.");
        if (actual != expected) throw new ConflictException("The bank changed. Reload before confirming this operation.", "BANK_VERSION_CONFLICT");
    }

    private static (string Name, string Normalized) NormalizeBankFolderName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 255 || name.Any(char.IsControl))
            throw new BadRequestException("Folder name must contain 1-255 characters and no control characters.");
        var display = name.Trim().Normalize(NormalizationForm.FormC);
        var normalized = display.ToUpperInvariant();
        if (normalized.Length > 255) throw new BadRequestException("Folder name is too long.");
        return (display, normalized);
    }

    private static void EnsureBankFolderName(IEnumerable<AssignmentFolder> folders, Guid? parentId, string normalized, Guid? except = null)
    {
        if (folders.Any(f => !f.IsDeleted && f.ParentFolderId == parentId && f.NormalizedName == normalized && f.FolderId != except))
            throw new ConflictException("A folder with this name already exists at the destination.", "FOLDER_NAME_CONFLICT");
    }

    private static IEnumerable<AssignmentFolder> Ancestors(Guid? id, IReadOnlyDictionary<Guid, AssignmentFolder> folders)
    {
        var visited = new HashSet<Guid>();
        while (id.HasValue)
        {
            if (!visited.Add(id.Value) || !folders.TryGetValue(id.Value, out var folder))
                throw new ConflictException("The folder tree changed or is inconsistent. Reload the bank.", "FOLDER_TREE_CONFLICT");
            yield return folder;
            id = folder.ParentFolderId;
        }
    }

    private static void TouchBankAncestors(Guid? id, List<AssignmentFolder> folders)
    {
        foreach (var folder in Ancestors(id, folders.ToDictionary(f => f.FolderId)))
            folder.ConcurrencyToken = Guid.NewGuid();
    }

    private static HashSet<Guid> Subtree(Guid root, List<AssignmentFolder> folders)
    {
        var children = folders.Where(f => f.ParentFolderId.HasValue).ToLookup(f => f.ParentFolderId!.Value);
        var result = new HashSet<Guid>();
        var pending = new Stack<Guid>();
        pending.Push(root);
        while (pending.TryPop(out var id))
        {
            if (!result.Add(id)) throw new ConflictException("Invalid folder cycle.", "FOLDER_TREE_CONFLICT");
            foreach (var child in children[id]) pending.Push(child.FolderId);
        }
        return result;
    }

    private static bool IsBankVisible(Assignment a) => !a.IsDeleted && !a.IsRemovedFromBank && a.SourceAssignmentId is null
        && a.Status is AssignmentStatuses.Published or AssignmentStatuses.Closed;
    private static AssignmentFolderDto MapBankFolder(AssignmentFolder f) => new(f.FolderId, f.ParentFolderId, f.Name, f.ConcurrencyToken);
    private static BankAssignmentDto MapBankAssignment(Assignment a) => new(a.AssignmentId, a.Title, a.FolderId,
        a.Status, a.ClassId, a.SessionId, a.LessonId, a.CreatedAt, a.ConcurrencyToken, IsExam: a.IsExam);
}
