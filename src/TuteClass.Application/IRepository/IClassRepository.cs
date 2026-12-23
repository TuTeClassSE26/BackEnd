using TuteClass.Application.Services.Classes.Models;
using TuteClass.Domain.Entities.Classes;

namespace TuteClass.Application.IRepository;

/// <summary>
/// Persistence port for Classes. Add query/command methods here - do not create a duplicate repository interface.
/// </summary>
public interface IClassRepository
{
    Task<bool> ExistsByTeacherAndNormalizedNameAsync(
        Guid teacherId,
        string normalizedClassName,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Classes owned by the teacher (soft-deleted excluded). Ordered by CreatedAt descending.
    /// <see cref="TeacherClassMineDto.StudentCount"/> counts Active enrollments only.
    /// </summary>
    Task<IReadOnlyList<TeacherClassMineDto>> GetOwnedClassesWithStudentCountsAsync(
        Guid teacherId,
        string? status = null,
        CancellationToken cancellationToken = default);

    Task AddAsync(ClassEntity classEntity, CancellationToken cancellationToken = default);

    Task<ClassEntity?> GetByIdWithDetailsAsync(Guid classId, CancellationToken cancellationToken = default);

    /// <summary>
    /// Active memberships for a student, ordered by JoinedAt ascending.
    /// Includes Class → Subject, Class → Teacher → User.
    /// Optionally filters by Class status (e.g. Active, Completed).
    /// </summary>
    Task<IReadOnlyList<ClassStudent>> GetActiveEnrollmentsForStudentAsync(
        Guid studentId,
        string? status = null,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Class-wide enrollment counts (soft-deleted excluded by global filter).
    /// Inactive = Pending + Rejected + Left + Removed.
    /// </summary>
    Task<(int Total, int Active, int Inactive)> GetEnrollmentCountsForClassAsync(
        Guid classId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Paged enrollments for a class. Includes Student → User.
    /// Ordered by FullName, then JoinedAt.
    /// </summary>
    Task<(IReadOnlyList<ClassStudent> Items, int TotalCount)> GetEnrollmentsForClassAsync(
        Guid classId,
        string? status,
        IReadOnlyCollection<string>? statuses,
        string? search,
        int skip,
        int take,
        string? sortBy,
        string? sortDirection,
        CancellationToken cancellationToken = default);

    Task<ClassAttendanceFactsDto> GetAttendanceFactsAsync(
        Guid classId,
        IReadOnlyCollection<Guid> studentIds,
        DateTime now,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<StudentSessionAttendanceDto>> GetStudentSessionAttendanceAsync(
        Guid classId,
        Guid studentId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Single enrollment for class + student. Includes Student → User and Class.
    /// </summary>
    Task<ClassStudent?> GetEnrollmentAsync(
        Guid classId,
        Guid studentId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Single enrollment for class + student tracked for status updates.
    /// Includes Student → User and Class.
    /// </summary>
    Task<ClassStudent?> GetEnrollmentForUpdateAsync(
        Guid classId,
        Guid studentId,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Locks classes in ascending ClassId order to keep transfer/join/leave deadlock-free.
    /// </summary>
    Task LockClassesForUpdateAsync(
        IReadOnlyCollection<Guid> classIds,
        CancellationToken cancellationToken = default);

    Task<ClassEntity?> GetByIdAsync(Guid classId, CancellationToken cancellationToken = default);

    Task<bool> InviteCodeExistsAsync(string inviteCode, CancellationToken cancellationToken = default);

    Task<bool> InviteTokenExistsAsync(string inviteToken, CancellationToken cancellationToken = default);

    Task AddInvitationAsync(ClassInvitation invitation, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ClassInvitation>> GetInvitationsForClassAsync(
        Guid classId,
        CancellationToken cancellationToken = default);

    Task<ClassInvitation?> GetInvitationByIdAsync(
        Guid classId,
        Guid invitationId,
        CancellationToken cancellationToken = default);

    Task<ClassInvitation?> GetInvitationByCodeOrTokenAsync(
        string invitation,
        CancellationToken cancellationToken = default);

    Task<int> DeactivateExpiredInvitationsAsync(
        DateTime utcNow,
        CancellationToken cancellationToken = default);

    Task<bool> EnrollmentExistsAsync(
        Guid classId,
        Guid studentId,
        CancellationToken cancellationToken = default);

    Task AddEnrollmentAsync(
        ClassStudent enrollment,
        CancellationToken cancellationToken = default);

    Task<bool> ActiveEnrollmentExistsAsync(
        Guid classId,
        Guid studentId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ClassNote>> GetNotesForClassAsync(
        Guid classId,
        CancellationToken cancellationToken = default);

    Task<ClassNote?> GetNoteAsync(
        Guid classId,
        Guid noteId,
        CancellationToken cancellationToken = default);

    Task AddNoteAsync(ClassNote note, CancellationToken cancellationToken = default);

    void RemoveNote(ClassNote note);

    Task<IReadOnlyList<ClassTodo>> GetTodosForOwnerAsync(
        Guid classId,
        Guid ownerUserId,
        CancellationToken cancellationToken = default);

    Task<ClassTodo?> GetTodoAsync(
        Guid classId,
        Guid todoId,
        CancellationToken cancellationToken = default);

    Task AddTodoAsync(ClassTodo todo, CancellationToken cancellationToken = default);

    void RemoveTodo(ClassTodo todo);

    Task<ClassEntity?> GetByIdWithSettingsAsync(
        Guid classId,
        CancellationToken cancellationToken = default);

    Task<Guid?> GetTeacherUserIdForClassAsync(
        Guid classId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Guid>> GetActiveStudentUserIdsForClassAsync(
        Guid classId,
        CancellationToken cancellationToken = default);

    Task<bool> UserCanViewClassNotificationsAsync(
        Guid userId,
        Guid classId,
        CancellationToken cancellationToken = default);

    Task<(IReadOnlyList<ClassEntity> Classes, int TotalCount)> GetAdminPagedClassesAsync(
        int page,
        int pageSize,
        string? search,
        string? status,
        int? year = null,
        int? month = null,
        string? subject = null,
        CancellationToken cancellationToken = default);

    Task<(int TotalClasses, int ActiveClasses)> GetClassStatsAsync(CancellationToken cancellationToken = default);

    /// <summary>Mọi lớp ở dạng gọn (không phân trang) để admin tổng hợp theo năm/tháng.</summary>
    Task<IReadOnlyList<TuteClass.Application.Services.Admin.Models.AdminClassStatRow>> GetAdminClassStatRowsAsync(
        CancellationToken cancellationToken = default);

    Task<bool> UpdateClassStatusAsync(
        Guid classId,
        string status,
        string? cancelReason,
        CancellationToken cancellationToken = default);

    /// <summary>Status and cancel reason of a class, or null when it does not exist. Read-only, used by the write guard.</summary>
    Task<(string Status, string? CancelReason)?> GetStatusAsync(
        Guid classId,
        CancellationToken cancellationToken = default);

    Task<int> GetClassCountByTeacherAsync(Guid teacherId, CancellationToken cancellationToken = default);

    Task<int> GetClassCountByStudentAsync(Guid studentId, CancellationToken cancellationToken = default);

    /// <summary>Classes of a teacher that are still Active.</summary>
    Task<int> CountOpenClassesByTeacherAsync(Guid teacherId, CancellationToken cancellationToken = default);
}
