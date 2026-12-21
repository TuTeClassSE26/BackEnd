using Microsoft.EntityFrameworkCore;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Classes.Models;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Infrastructure.Repositories;

/// <summary>
/// EF implementation for IClassRepository. Put Include/query logic only here.
/// </summary>
public sealed class ClassRepository(ApplicationDbContext context) : IClassRepository
{
    public Task<bool> ExistsByTeacherAndNormalizedNameAsync(
        Guid teacherId,
        string normalizedClassName,
        CancellationToken cancellationToken = default)
    {
        return context.Classes
            .AsNoTracking()
            .AnyAsync(
                classEntity =>
                    classEntity.TeacherId == teacherId &&
                    classEntity.NormalizedClassName == normalizedClassName,
                cancellationToken);
    }

    public async Task<IReadOnlyList<TeacherClassMineDto>> GetOwnedClassesWithStudentCountsAsync(
        Guid teacherId,
        string? status = null,
        CancellationToken cancellationToken = default)
    {
        var active = ClassStudentStatus.Active.ToString();
        var pending = ClassStudentStatus.Pending.ToString();

        var query = context.Classes
            .AsNoTracking()
            .Where(c => c.TeacherId == teacherId);

        if (!string.IsNullOrWhiteSpace(status))
        {
            query = query.Where(c => c.Status == status);
        }

        return await query
            .OrderByDescending(c => c.CreatedAt)
            .Select(c => new TeacherClassMineDto(
                c.ClassId,
                c.ClassName,
                c.ClassStudents.Count(cs => cs.Status == active),
                c.ClassStudents.Count(cs => cs.Status == pending),
                c.ImageUrl,
                c.Status,
                c.SubjectId,
                c.GradeLevel,
                c.TermId,
                c.CancelReason))
            .ToListAsync(cancellationToken);
    }

    public async Task AddAsync(ClassEntity classEntity, CancellationToken cancellationToken = default)
    {
        await context.Classes.AddAsync(classEntity, cancellationToken);
    }

    public async Task<ClassEntity?> GetByIdWithDetailsAsync(Guid classId, CancellationToken cancellationToken = default)
    {
        return await context.Classes
            .Include(c => c.Subject)
            .Include(c => c.Teacher)
                .ThenInclude(t => t.User)
            .Include(c => c.ClassSettings)
            .FirstOrDefaultAsync(c => c.ClassId == classId, cancellationToken);
    }

    public async Task<IReadOnlyList<ClassStudent>> GetActiveEnrollmentsForStudentAsync(
        Guid studentId,
        string? status = null,
        CancellationToken cancellationToken = default)
    {
        var active = ClassStudentStatus.Active.ToString();

        var query = context.ClassStudents
            .AsNoTracking()
            .Where(cs => cs.StudentId == studentId && cs.Status == active);

        if (!string.IsNullOrWhiteSpace(status))
        {
            query = query.Where(cs => cs.Class.Status == status);
        }

        return await query
            .Include(cs => cs.Class)
                .ThenInclude(c => c.Subject)
            .Include(cs => cs.Class)
                .ThenInclude(c => c.Teacher)
                    .ThenInclude(t => t.User)
            .OrderBy(cs => cs.JoinedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<(int Total, int Active, int Inactive)> GetEnrollmentCountsForClassAsync(
        Guid classId,
        CancellationToken cancellationToken = default)
    {
        var activeStatus = ClassStudentStatus.Active.ToString();
        // Chỉ đếm học viên đã vào lớp; yêu cầu chờ duyệt / bị từ chối không phải học viên đã nghỉ.
        string[] memberStatuses =
        [
            activeStatus,
            ClassStudentStatus.Left.ToString(),
            ClassStudentStatus.Removed.ToString()
        ];

        var total = await context.ClassStudents
            .AsNoTracking()
            .CountAsync(cs => cs.ClassId == classId && memberStatuses.Contains(cs.Status), cancellationToken);

        var active = await context.ClassStudents
            .AsNoTracking()
            .CountAsync(
                cs => cs.ClassId == classId && cs.Status == activeStatus,
                cancellationToken);

        return (total, active, total - active);
    }

    public async Task<(IReadOnlyList<ClassStudent> Items, int TotalCount)> GetEnrollmentsForClassAsync(
        Guid classId,
        string? status,
        IReadOnlyCollection<string>? statuses,
        string? search,
        int skip,
        int take,
        string? sortBy,
        string? sortDirection,
        CancellationToken cancellationToken = default)
    {
        var query = context.ClassStudents
            .AsNoTracking()
            .Where(cs => cs.ClassId == classId);

        if (!string.IsNullOrWhiteSpace(status))
        {
            var normalizedStatus = status.Trim();
            query = query.Where(cs => cs.Status == normalizedStatus);
        }
        else if (statuses is { Count: > 0 })
        {
            query = query.Where(cs => statuses.Contains(cs.Status));
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(cs =>
                cs.Student.User.FullName.ToLower().Contains(term) ||
                cs.Student.User.Email.ToLower().Contains(term));
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var descending = string.Equals(sortDirection, "desc", StringComparison.OrdinalIgnoreCase);
        var byJoinedAt = string.Equals(sortBy, "requestedAt", StringComparison.OrdinalIgnoreCase)
            || string.Equals(sortBy, "joinedAt", StringComparison.OrdinalIgnoreCase);
        var orderedQuery = byJoinedAt
            ? descending
                ? query.OrderByDescending(cs => cs.JoinedAt).ThenBy(cs => cs.Student.User.FullName)
                : query.OrderBy(cs => cs.JoinedAt).ThenBy(cs => cs.Student.User.FullName)
            : string.Equals(sortBy, "name", StringComparison.OrdinalIgnoreCase) && descending
                ? query.OrderByDescending(cs => cs.Student.User.FullName).ThenBy(cs => cs.JoinedAt)
                : query.OrderBy(cs => cs.Student.User.FullName).ThenBy(cs => cs.JoinedAt);

        var items = await orderedQuery
            .Include(cs => cs.Student)
                .ThenInclude(s => s.User)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public async Task<ClassAttendanceFactsDto> GetAttendanceFactsAsync(
        Guid classId,
        IReadOnlyCollection<Guid> studentIds,
        DateTime now,
        CancellationToken cancellationToken = default)
    {
        if (studentIds.Count == 0) return new([], []);

        var sessions = await context.ClassSessions.AsNoTracking()
            .Where(session => session.ClassId == classId
                && session.Status != "Cancelled" && session.EndDateTime <= now)
            .Select(session => new { session.SessionId, session.StartDateTime, session.EndDateTime })
            .ToListAsync(cancellationToken);
        var requestedStudentIds = studentIds.ToArray();
        var recordedPairs = await context.Attendances.AsNoTracking()
            .Where(attendance => requestedStudentIds.Contains(attendance.StudentId)
                && attendance.Lesson.Session.ClassId == classId
                && attendance.Lesson.Session.Status != "Cancelled"
                && attendance.Lesson.Session.EndDateTime <= now)
            .Select(attendance => new { attendance.StudentId, attendance.Lesson.SessionId, attendance.Status })
            .ToListAsync(cancellationToken);
        return new(
            sessions.Select(session => new CompletedAttendanceSessionDto(
                session.SessionId, session.StartDateTime, session.EndDateTime)).ToList(),
            recordedPairs.Where(pair => pair.Status == "Present")
                .Select(pair => new PresentAttendancePairDto(pair.StudentId, pair.SessionId)).ToList(),
            recordedPairs.Select(pair => new PresentAttendancePairDto(pair.StudentId, pair.SessionId)).ToList());
    }

    public async Task<IReadOnlyList<StudentSessionAttendanceDto>> GetStudentSessionAttendanceAsync(
        Guid classId,
        Guid studentId,
        CancellationToken cancellationToken = default)
    {
        var sessions = await context.ClassSessions.AsNoTracking()
            .Where(session => session.ClassId == classId)
            .Select(session => new
            {
                session.SessionId,
                session.StartDateTime,
                session.EndDateTime,
                session.Status,
                LessonTitle = session.Lesson == null ? null : session.Lesson.Title,
                Statuses = session.Lesson!.Attendances
                    .Where(attendance => attendance.StudentId == studentId)
                    .Select(attendance => attendance.Status)
                    .ToList(),
            })
            .ToListAsync(cancellationToken);

        // Set when the student came back to the class (see ClassService.PrepareReEnrollment).
        var stintStart = await context.ClassStudents.AsNoTracking()
            .Where(cs => cs.ClassId == classId && cs.StudentId == studentId)
            .Select(cs => cs.TuitionStartDate)
            .FirstOrDefaultAsync(cancellationToken);

        return sessions
            // Sessions held before the current stint without attendance for this student are time away, not absences.
            .Where(session => stintStart is not DateOnly start || session.Statuses.Count > 0
                || DateOnly.FromDateTime(session.StartDateTime.AddHours(7)) >= start)
            .Select(session => new StudentSessionAttendanceDto(
                session.SessionId,
                session.StartDateTime,
                session.EndDateTime,
                session.Statuses.Contains("Present") ? "Present"
                    : session.Statuses.Contains("Absent") ? "Absent" : null,
                session.Status,
                string.IsNullOrWhiteSpace(session.LessonTitle) ? null : session.LessonTitle.Trim()))
            .ToList();
    }

    public async Task<ClassStudent?> GetEnrollmentAsync(
        Guid classId,
        Guid studentId,
        CancellationToken cancellationToken = default)
    {
        return await context.ClassStudents
            .AsNoTracking()
            .Include(cs => cs.Student)
                .ThenInclude(s => s.User)
            .Include(cs => cs.Class)
            .FirstOrDefaultAsync(
                cs => cs.ClassId == classId && cs.StudentId == studentId,
                cancellationToken);
    }

    public async Task<ClassStudent?> GetEnrollmentForUpdateAsync(
        Guid classId,
        Guid studentId,
        CancellationToken cancellationToken = default)
    {
        if (context.Database.IsNpgsql())
        {
            await context.Database
                .SqlQuery<Guid>($"""
                    SELECT "ClassStudentId" AS "Value"
                    FROM "ClassStudents"
                    WHERE "ClassId" = {classId} AND "StudentId" = {studentId} AND "IsDeleted" = false
                    FOR UPDATE
                    """)
                .ToListAsync(cancellationToken);
        }

        return await context.ClassStudents
            .Include(cs => cs.Student)
                .ThenInclude(s => s.User)
            .Include(cs => cs.Class)
            .FirstOrDefaultAsync(
                cs => cs.ClassId == classId && cs.StudentId == studentId,
                cancellationToken);
    }

    public async Task LockClassesForUpdateAsync(
        IReadOnlyCollection<Guid> classIds,
        CancellationToken cancellationToken = default)
    {
        foreach (var classId in classIds
                     .Where(id => id != Guid.Empty)
                     .Distinct()
                     .OrderBy(id => id))
        {
            await LockClassForUpdateAsync(classId, cancellationToken);
        }
    }

    public async Task<ClassEntity?> GetByIdAsync(
        Guid classId,
        CancellationToken cancellationToken = default)
    {
        return await context.Classes
            .FirstOrDefaultAsync(c => c.ClassId == classId, cancellationToken);
    }

    public async Task<bool> InviteCodeExistsAsync(
        string inviteCode,
        CancellationToken cancellationToken = default)
    {
        return await context.ClassInvitations
            .AnyAsync(i => i.InviteCode == inviteCode, cancellationToken);
    }

    public async Task<bool> InviteTokenExistsAsync(
        string inviteToken,
        CancellationToken cancellationToken = default)
    {
        return await context.ClassInvitations
            .AnyAsync(i => i.InviteToken == inviteToken, cancellationToken);
    }

    public async Task AddInvitationAsync(
        ClassInvitation invitation,
        CancellationToken cancellationToken = default)
    {
        await context.ClassInvitations.AddAsync(invitation, cancellationToken);
    }

    public async Task<IReadOnlyList<ClassInvitation>> GetInvitationsForClassAsync(
        Guid classId,
        CancellationToken cancellationToken = default)
    {
        return await context.ClassInvitations
            .AsNoTracking()
            .Where(i => i.ClassId == classId)
            .OrderByDescending(i => i.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<ClassInvitation?> GetInvitationByIdAsync(
        Guid classId,
        Guid invitationId,
        CancellationToken cancellationToken = default)
    {
        return await context.ClassInvitations
            .FirstOrDefaultAsync(
                i => i.ClassId == classId && i.InvitationId == invitationId,
                cancellationToken);
    }

    public async Task<ClassInvitation?> GetInvitationByCodeOrTokenAsync(
        string invitation,
        CancellationToken cancellationToken = default)
    {
        var value = invitation.Trim();

        return await context.ClassInvitations
            .Include(i => i.Class)
                .ThenInclude(c => c.ClassSettings)
            .Include(i => i.Class)
                .ThenInclude(c => c.Subject)
            .Include(i => i.Class)
                .ThenInclude(c => c.Teacher)
                    .ThenInclude(t => t.User)
            .FirstOrDefaultAsync(
                i => i.InviteCode == value || i.InviteToken == value,
                cancellationToken);
    }

    public async Task<int> DeactivateExpiredInvitationsAsync(
        DateTime utcNow,
        CancellationToken cancellationToken = default)
    {
        var invitations = await context.ClassInvitations
            .Where(i =>
                i.IsActive &&
                i.ExpiresAt != null &&
                i.ExpiresAt <= utcNow)
            .ToListAsync(cancellationToken);

        foreach (var invitation in invitations)
        {
            invitation.IsActive = false;
        }

        return invitations.Count;
    }

    public async Task<bool> EnrollmentExistsAsync(
        Guid classId,
        Guid studentId,
        CancellationToken cancellationToken = default)
    {
        return await context.ClassStudents
            .AnyAsync(
                cs => cs.ClassId == classId && cs.StudentId == studentId,
                cancellationToken);
    }

    public async Task AddEnrollmentAsync(
        ClassStudent enrollment,
        CancellationToken cancellationToken = default)
    {
        await context.ClassStudents.AddAsync(enrollment, cancellationToken);
    }

    public Task<bool> ActiveEnrollmentExistsAsync(
        Guid classId,
        Guid studentId,
        CancellationToken cancellationToken = default)
    {
        var active = ClassStudentStatus.Active.ToString();

        return context.ClassStudents
            .AsNoTracking()
            .AnyAsync(
                cs => cs.ClassId == classId &&
                      cs.StudentId == studentId &&
                      cs.Status == active,
                cancellationToken);
    }

    public async Task<IReadOnlyList<ClassNote>> GetNotesForClassAsync(
        Guid classId,
        CancellationToken cancellationToken = default)
    {
        return await context.ClassNotes
            .AsNoTracking()
            .Where(n => n.ClassId == classId)
            .OrderBy(n => n.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public Task<ClassNote?> GetNoteAsync(
        Guid classId,
        Guid noteId,
        CancellationToken cancellationToken = default)
    {
        return context.ClassNotes
            .FirstOrDefaultAsync(
                n => n.ClassId == classId && n.ClassNoteId == noteId,
                cancellationToken);
    }

    public async Task AddNoteAsync(ClassNote note, CancellationToken cancellationToken = default)
    {
        await context.ClassNotes.AddAsync(note, cancellationToken);
    }

    public void RemoveNote(ClassNote note)
    {
        context.ClassNotes.Remove(note);
    }

    public async Task<IReadOnlyList<ClassTodo>> GetTodosForOwnerAsync(
        Guid classId,
        Guid ownerUserId,
        CancellationToken cancellationToken = default)
    {
        return await context.ClassTodos
            .AsNoTracking()
            .Where(t => t.ClassId == classId && t.OwnerUserId == ownerUserId)
            .OrderBy(t => t.IsCompleted)
            .ThenBy(t => t.DueAt == null)
            .ThenBy(t => t.DueAt)
            .ThenBy(t => t.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public Task<ClassTodo?> GetTodoAsync(
        Guid classId,
        Guid todoId,
        CancellationToken cancellationToken = default)
    {
        return context.ClassTodos
            .FirstOrDefaultAsync(
                t => t.ClassId == classId && t.ClassTodoId == todoId,
                cancellationToken);
    }

    public async Task AddTodoAsync(ClassTodo todo, CancellationToken cancellationToken = default)
    {
        await context.ClassTodos.AddAsync(todo, cancellationToken);
    }

    public void RemoveTodo(ClassTodo todo)
    {
        context.ClassTodos.Remove(todo);
    }

    public async Task<ClassEntity?> GetByIdWithSettingsAsync(
        Guid classId,
        CancellationToken cancellationToken = default)
    {
        return await context.Classes
            .Include(c => c.ClassSettings)
            .FirstOrDefaultAsync(c => c.ClassId == classId, cancellationToken);
    }

    public async Task<Guid?> GetTeacherUserIdForClassAsync(
        Guid classId,
        CancellationToken cancellationToken = default)
    {
        return await context.Classes
            .AsNoTracking()
            .Where(c => c.ClassId == classId)
            .Select(c => (Guid?)c.Teacher.UserId)
            .FirstOrDefaultAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> GetActiveStudentUserIdsForClassAsync(
        Guid classId,
        CancellationToken cancellationToken = default)
    {
        var active = ClassStudentStatus.Active.ToString();
        return await context.ClassStudents
            .AsNoTracking()
            .Where(cs => cs.ClassId == classId && cs.Status == active)
            .Select(cs => cs.Student.UserId)
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> UserCanViewClassNotificationsAsync(
        Guid userId,
        Guid classId,
        CancellationToken cancellationToken = default)
    {
        var isTeacher = await context.Classes
            .AsNoTracking()
            .AnyAsync(c => c.ClassId == classId && c.Teacher.UserId == userId, cancellationToken);
        if (isTeacher)
        {
            return true;
        }

        var pending = ClassStudentStatus.Pending.ToString();
        var active = ClassStudentStatus.Active.ToString();
        return await context.ClassStudents
            .AsNoTracking()
            .AnyAsync(
                cs => cs.ClassId == classId
                      && cs.Student.UserId == userId
                      && (cs.Status == active || cs.Status == pending),
                cancellationToken);
    }

    private async Task LockClassForUpdateAsync(Guid classId, CancellationToken cancellationToken)
    {
        if (!context.Database.IsNpgsql())
        {
            return;
        }

        await context.Database
            .SqlQuery<Guid>($"""
                SELECT "ClassId" AS "Value"
                FROM "Classes"
                WHERE "ClassId" = {classId} AND "IsDeleted" = false
                FOR UPDATE
                """)
            .ToListAsync(cancellationToken);
    }

    public async Task<(IReadOnlyList<ClassEntity> Classes, int TotalCount)> GetAdminPagedClassesAsync(
        int page,
        int pageSize,
        string? search,
        string? status,
        int? year = null,
        int? month = null,
        string? subject = null,
        CancellationToken cancellationToken = default)
    {
        IQueryable<ClassEntity> query = context.Classes
            .AsNoTracking()
            .Include(c => c.Teacher)
                .ThenInclude(t => t.User)
            .Include(c => c.Subject)
            .Include(c => c.ClassStudents.Where(cs => cs.Status == nameof(ClassStudentStatus.Active)));

        if (!string.IsNullOrWhiteSpace(search))
        {
            var s = search.Trim().ToLower();
            query = query.Where(c => c.ClassName.ToLower().Contains(s) || c.Teacher.User.FullName.ToLower().Contains(s));
        }

        if (!string.IsNullOrWhiteSpace(status))
        {
            var st = status.Trim().ToLower();
            query = query.Where(c => c.Status.ToLower() == st);
        }

        if (year.HasValue)
        {
            var from = new DateTime(year.Value, month ?? 1, 1, 0, 0, 0, DateTimeKind.Utc);
            var to = month.HasValue ? from.AddMonths(1) : from.AddYears(1);
            query = query.Where(c => c.CreatedAt >= from && c.CreatedAt < to);
        }

        if (!string.IsNullOrWhiteSpace(subject))
        {
            var sub = subject.Trim();
            query = query.Where(c => c.Subject.SubjectName == sub);
        }

        var totalCount = await query.CountAsync(cancellationToken);

        var classes = await query
            .OrderByDescending(c => c.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (classes, totalCount);
    }

    public async Task<(int TotalClasses, int ActiveClasses)> GetClassStatsAsync(CancellationToken cancellationToken = default)
    {
        var total = await context.Classes.CountAsync(cancellationToken);
        var active = await context.Classes.CountAsync(c => c.Status == nameof(ClassStatus.Active), cancellationToken);
        return (total, active);
    }

    public async Task<IReadOnlyList<TuteClass.Application.Services.Admin.Models.AdminClassStatRow>> GetAdminClassStatRowsAsync(
        CancellationToken cancellationToken = default)
    {
        return await context.Classes
            .AsNoTracking()
            .Select(c => new TuteClass.Application.Services.Admin.Models.AdminClassStatRow(
                c.ClassId,
                c.TeacherId,
                c.Subject.SubjectName,
                c.GradeLevel,
                c.Status,
                c.ClassStudents.Count(cs => cs.Status == nameof(ClassStudentStatus.Active)),
                c.CreatedAt,
                c.UpdatedAt))
            .ToListAsync(cancellationToken);
    }

    public async Task<bool> UpdateClassStatusAsync(
        Guid classId,
        string status,
        string? cancelReason,
        CancellationToken cancellationToken = default)
    {
        var entity = await context.Classes.FirstOrDefaultAsync(c => c.ClassId == classId, cancellationToken);
        if (entity == null)
            return false;

        entity.Status = status;
        entity.CancelReason = cancelReason;
        await context.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<(string Status, string? CancelReason)?> GetStatusAsync(
        Guid classId,
        CancellationToken cancellationToken = default)
    {
        var row = await context.Classes
            .AsNoTracking()
            .Where(c => c.ClassId == classId)
            .Select(c => new { c.Status, c.CancelReason })
            .FirstOrDefaultAsync(cancellationToken);
        return row is null ? null : (row.Status, row.CancelReason);
    }

    public async Task<int> GetClassCountByTeacherAsync(Guid teacherId, CancellationToken cancellationToken = default)
    {
        return await context.Classes
            .CountAsync(c => c.TeacherId == teacherId, cancellationToken);
    }

    public async Task<int> GetClassCountByStudentAsync(Guid studentId, CancellationToken cancellationToken = default)
    {
        return await context.ClassStudents
            .CountAsync(cs => cs.StudentId == studentId && cs.Status == nameof(ClassStudentStatus.Active), cancellationToken);
    }

    public async Task<int> CountOpenClassesByTeacherAsync(Guid teacherId, CancellationToken cancellationToken = default)
    {
        return await context.Classes
            .CountAsync(c => c.TeacherId == teacherId
                && c.Status == nameof(ClassStatus.Active), cancellationToken);
    }
}
