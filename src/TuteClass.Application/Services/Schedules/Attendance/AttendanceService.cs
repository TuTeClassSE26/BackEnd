using System.Security.Cryptography;
using System.Text;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Domain.Entities.Schedules;
using TuteClass.Domain.Entities.Users;
using AttendanceEntity = TuteClass.Domain.Entities.Schedules.Attendance;

namespace TuteClass.Application.Services.Schedules.Attendance;

public sealed class AttendanceService(IAttendanceRepository repository, IUserRepository users,
    ICurrentUser currentUser, IDateTime clock, IUnitOfWork uow) : IAttendanceService
{
    private async Task<User> UserAsync(CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is not Guid id) throw new UnauthorizedException();
        return await users.GetByIdWithProfilesAsync(id, true, ct) ?? throw new UnauthorizedException();
    }
    private async Task<ClassSession> SessionAsync(Guid id, CancellationToken ct) =>
        await repository.GetAsync(id, ct) ?? throw new NotFoundException(nameof(ClassSession), id);
    private static void Teacher(User user, ClassSession session)
    {
        if (user.TeacherProfile is null || user.TeacherProfile.TeacherId != session.Class.TeacherId)
            throw new ForbiddenException("Chỉ giáo viên của lớp được quản lý điểm danh.");
    }
    private async Task<List<AttendanceStudentDto>> RosterAsync(ClassSession session, CancellationToken ct)
    {
        var lesson = session.Lesson;
        if (lesson?.AttendanceOpenedAt is null)
            return await repository.GetActiveStudentsAsync(session.ClassId, clock.UtcNow, ct);
        return lesson.AttendanceStudents.Select(x => {
            var attendance = lesson.Attendances.SingleOrDefault(a => a.StudentId == x.StudentId);
            return new AttendanceStudentDto(x.StudentId, x.Student.User.FullName, null, attendance?.Status, attendance?.CheckedAt);
        }).OrderBy(x => x.FullName).ThenBy(x => x.StudentId).ToList();
    }
    private static string Token(IEnumerable<AttendanceStudentDto> roster) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("|", roster.Select(x => x.StudentId).Order()))));
    private async Task<AttendanceSheetDto> SheetAsync(ClassSession session, CancellationToken ct)
    {
        var roster = await RosterAsync(session, ct);
        var now = clock.UtcNow;
        var lesson = session.Lesson;
        var opened = lesson?.AttendanceOpenedAt is not null;
        var reason = AttendancePolicy.LockReason(session, opened, now);
        return new(session.SessionId, lesson?.AttendanceVersion ?? 0, Token(roster), now,
            session.StartDateTime, session.EndDateTime, session.EndDateTime.AddHours(24),
            opened, reason is null, reason, lesson?.AttendanceSavedAt, roster);
    }
    public async Task<AttendanceSheetDto> GetAsync(Guid sessionId, CancellationToken ct)
    {
        var user = await UserAsync(ct);
        var session = await SessionAsync(sessionId, ct);
        Teacher(user, session);
        return await SheetAsync(session, ct);
    }
    public async Task<AttendanceSheetDto> SaveAsync(Guid sessionId, SaveAttendanceInput input, CancellationToken ct)
    {
        var user = await UserAsync(ct);
        return await repository.WithSessionLockAsync(sessionId, async () => {
            var session = await SessionAsync(sessionId, ct);
            Teacher(user, session);
            var sheet = await SheetAsync(session, ct);
            if (!sheet.CanEdit) throw Locked(sheet.LockReason);
            if (input.ExpectedVersion != sheet.Version)
                throw new ConflictException("Điểm danh đã thay đổi ở phiên khác. Hãy tải lại.", "Attendance.VersionConflict");
            if (input.RosterToken != sheet.RosterToken)
                throw new ConflictException("Danh sách học sinh đã thay đổi. Hãy tải lại.", "Attendance.RosterChanged");
            if (input.Students is null || input.Students.Count == 0 ||
                input.Students.Any(x => x is null || x.Status is not (null or "Present" or "Absent")) ||
                input.Students.Select(x => x.StudentId).Distinct().Count() != input.Students.Count ||
                !input.Students.Select(x => x.StudentId).ToHashSet().SetEquals(sheet.Students.Select(x => x.StudentId)))
                throw new BadRequestException("Danh sách hoặc trạng thái điểm danh không hợp lệ.", "Attendance.InvalidRoster");
            var before = sheet.Students.ToDictionary(x => x.StudentId);
            if (input.Students.Any(x => x.Status is null && before[x.StudentId].Status is not null))
                throw new BadRequestException("Không thể xóa kết quả đã điểm danh.", "Attendance.CannotClear");
            var changed = input.Students.Where(x => x.Status != before[x.StudentId].Status).ToList();
            if (changed.Count == 0) return sheet;
            var now = clock.UtcNow;
            var reason = AttendancePolicy.LockReason(session, sheet.HasOpened, now);
            if (reason is not null) throw Locked(reason);
            var lesson = session.Lesson;
            if (lesson is null)
            {
                lesson = new Lesson { SessionId = sessionId, Session = session, Title = string.Empty };
                session.Lesson = lesson;
                repository.AddLesson(lesson);
            }
            if (!sheet.HasOpened)
            {
                lesson.AttendanceOpenedAt = now;
                foreach (var student in sheet.Students)
                    lesson.AttendanceStudents.Add(new LessonAttendanceStudent { LessonId = lesson.LessonId, StudentId = student.StudentId });
            }
            lesson.AttendanceVersion++;
            lesson.AttendanceSavedAt = now;
            lesson.AttendanceSavedByUserId = user.UserId;
            foreach (var item in changed)
            {
                var record = lesson.Attendances.SingleOrDefault(x => x.StudentId == item.StudentId);
                if (record is null)
                {
                    record = new AttendanceEntity { LessonId = lesson.LessonId, StudentId = item.StudentId };
                    lesson.Attendances.Add(record);
                    repository.AddAttendance(record);
                }
                repository.AddChange(new AttendanceChange {
                    LessonId = lesson.LessonId, StudentId = item.StudentId,
                    FromStatus = before[item.StudentId].Status, ToStatus = item.Status!,
                    ChangedAt = now, ChangedByUserId = user.UserId, Version = lesson.AttendanceVersion
                });
                record.Status = item.Status!;
                record.CheckedAt = now;
                record.UpdatedAt = now;
            }
            reason = AttendancePolicy.LockReason(session, sheet.HasOpened, clock.UtcNow);
            if (reason is not null) throw Locked(reason);
            await uow.SaveChangesAsync(ct);
            // First-save roster navigation is not loaded yet; build from the authoritative input snapshot.
            var statuses = input.Students.ToDictionary(x => x.StudentId, x => x.Status);
            return sheet with {
                Version = lesson.AttendanceVersion, ServerNow = clock.UtcNow, HasOpened = true, SavedAt = now,
                Students = sheet.Students.Select(x => x with {
                    Status = statuses[x.StudentId],
                    CheckedAt = changed.Any(c => c.StudentId == x.StudentId) ? now : x.CheckedAt
                }).ToList()
            };
        }, ct);
    }
    private static ConflictException Locked(string? reason) =>
        new("Buổi học chưa mở điểm danh hoặc đã hết thời gian chỉnh sửa.", $"Attendance.{reason}");
    public async Task<MyAttendanceDto> GetMineAsync(Guid sessionId, CancellationToken ct)
    {
        var user = await UserAsync(ct);
        if (user.StudentProfile is null) throw new ForbiddenException("Chỉ học sinh được xem kết quả cá nhân.");
        var session = await SessionAsync(sessionId, ct);
        var id = user.StudentProfile.StudentId;
        var opened = session.Lesson?.AttendanceOpenedAt is not null;
        var inRoster = session.Lesson?.AttendanceStudents.Any(x => x.StudentId == id) == true;
        if (!inRoster && !await repository.IsEnrolledAsync(session.ClassId, id, ct))
            throw new ForbiddenException("Bạn không có quyền xem điểm danh của buổi học này.");
        var record = inRoster ? session.Lesson?.Attendances.SingleOrDefault(x => x.StudentId == id) : null;
        var now = clock.UtcNow;
        var reason = AttendancePolicy.LockReason(session, opened, now);
        return new(sessionId, record?.Status, record?.CheckedAt, opened, now, session.StartDateTime,
            session.EndDateTime, session.EndDateTime.AddHours(24),
            reason is "Expired" or "Cancelled" or "NeverOpened" or "Completed", !opened || inRoster, reason);
    }
}
