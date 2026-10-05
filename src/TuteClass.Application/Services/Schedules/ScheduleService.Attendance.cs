using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Notifications.Outbox;
using TuteClass.Application.Services.Schedules.Models;
using TuteClass.Application.Services.Schedules.Validators;
using TuteClass.Domain.Entities.Schedules;
using TuteClass.Domain.Entities.Users;
using AttendanceEntity = TuteClass.Domain.Entities.Schedules.Attendance;

namespace TuteClass.Application.Services.Schedules;

public sealed partial class ScheduleService
{
    private async Task<User> AttendanceUserAsync(CancellationToken ct)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is not Guid id) throw new UnauthorizedException();
        return await userRepository.GetByIdWithProfilesAsync(id, true, ct) ?? throw new UnauthorizedException();
    }
    private async Task<ClassSession> AttendanceSessionAsync(Guid id, CancellationToken ct) =>
        await scheduleRepository.GetAttendanceSessionAsync(id, ct) ?? throw new NotFoundException(nameof(ClassSession), id);
    private static void EnsureAttendanceTeacher(User user, ClassSession session)
    {
        if (user.TeacherProfile is null || user.TeacherProfile.TeacherId != session.Class.TeacherId)
            throw new ForbiddenException("Chỉ giáo viên của lớp được quản lý điểm danh.");
    }
    private async Task<List<AttendanceStudentDto>> AttendanceRosterAsync(ClassSession session, CancellationToken ct)
    {
        var lesson = session.Lesson;
        if (lesson?.AttendanceOpenedAt is null)
            return await scheduleRepository.GetActiveAttendanceStudentsAsync(session.ClassId, dateTime.UtcNow, ct);
        return lesson.AttendanceStudents.Select(x => {
            var attendance = lesson.Attendances.SingleOrDefault(a => a.StudentId == x.StudentId);
            return new AttendanceStudentDto(x.StudentId, x.Student?.User?.FullName ?? string.Empty, null, attendance?.Status, attendance?.CheckedAt);
        }).OrderBy(x => x.FullName).ThenBy(x => x.StudentId).ToList();
    }
    private static string AttendanceToken(IEnumerable<AttendanceStudentDto> roster) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join("|", roster.Select(x => x.StudentId).Order()))));
    private async Task<AttendanceSheetDto> AttendanceSheetAsync(ClassSession session, CancellationToken ct)
    {
        var roster = await AttendanceRosterAsync(session, ct);
        var now = dateTime.UtcNow;
        var lesson = session.Lesson;
        var opened = lesson?.AttendanceOpenedAt is not null;
        var reason = AttendancePolicy.LockReason(session, opened, now);
        return new(session.SessionId, lesson?.AttendanceVersion ?? 0, AttendanceToken(roster), now,
            session.StartDateTime, session.EndDateTime, null,
            opened, reason is null, reason, lesson?.AttendanceSavedAt, roster);
    }
    public async Task<AttendanceSheetDto> GetAttendanceAsync(Guid sessionId, CancellationToken ct)
    {
        var user = await AttendanceUserAsync(ct);
        var session = await AttendanceSessionAsync(sessionId, ct);
        EnsureAttendanceTeacher(user, session);
        var opened = session.Lesson?.AttendanceOpenedAt is not null;
        if (AttendancePolicy.LockReason(session, opened, dateTime.UtcNow) is "NeverOpened")
        {
            await SaveDefaultAttendanceForSessionAsync(sessionId, ct);
            session = await AttendanceSessionAsync(sessionId, ct);
        }
        return await AttendanceSheetAsync(session, ct);
    }
    public async Task<AttendanceSheetDto> SaveAttendanceAsync(Guid sessionId, SaveAttendanceInput input, CancellationToken ct)
    {
        var user = await AttendanceUserAsync(ct);
        ClassSession? savedSession = null;
        List<Guid> newlyAbsent = [];
        var result = await scheduleRepository.WithAttendanceSessionLockAsync(sessionId, async () => {
            var session = await AttendanceSessionAsync(sessionId, ct);
            EnsureAttendanceTeacher(user, session);
            var sheet = await AttendanceSheetAsync(session, ct);
            if (!sheet.CanEdit) throw AttendanceLocked(sheet.LockReason);
            if (input.ExpectedVersion != sheet.Version)
                throw new ConflictException("Điểm danh đã thay đổi ở phiên khác. Hãy tải lại.", "Attendance.VersionConflict");
            if (input.RosterToken != sheet.RosterToken)
                throw new ConflictException("Danh sách học sinh đã thay đổi. Hãy tải lại.", "Attendance.RosterChanged");
            var validation = await (saveAttendanceInputValidator ?? new Validators.SaveAttendanceInputValidator()).ValidateAsync(input, ct);
            if (!validation.IsValid)
                throw new BadRequestException("Danh sách hoặc trạng thái điểm danh không hợp lệ.", "Attendance.InvalidRoster");
            if (!input.Students.Select(x => x.StudentId).ToHashSet().SetEquals(sheet.Students.Select(x => x.StudentId)))
                throw new BadRequestException("Danh sách hoặc trạng thái điểm danh không hợp lệ.", "Attendance.InvalidRoster");
            var before = sheet.Students.ToDictionary(x => x.StudentId);
            if (input.Students.Any(x => x.Status is null && before[x.StudentId].Status is not null))
                throw new BadRequestException("Không thể xóa kết quả đã điểm danh.", "Attendance.CannotClear");
            var changed = input.Students.Where(x => x.Status != before[x.StudentId].Status).ToList();
            if (changed.Count == 0) return sheet;
            var now = dateTime.UtcNow;
            var reason = AttendancePolicy.LockReason(session, sheet.HasOpened, now);
            if (reason is not null) throw AttendanceLocked(reason);
            var lesson = session.Lesson;
            if (lesson is null)
            {
                lesson = new Lesson { SessionId = sessionId, Session = session, Title = string.Empty };
                session.Lesson = lesson;
                scheduleRepository.AddAttendanceLesson(lesson);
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
                    scheduleRepository.AddAttendance(record);
                }
                record.Status = item.Status!;
                record.CheckedAt = now;
                record.UpdatedAt = now;
            }
            reason = AttendancePolicy.LockReason(session, sheet.HasOpened, dateTime.UtcNow);
            if (reason is not null) throw AttendanceLocked(reason);
            await unitOfWork.SaveChangesAsync(ct);
            savedSession = session;
            newlyAbsent = changed.Where(x => x.Status == "Absent").Select(x => x.StudentId).ToList();
            // First-save roster navigation is not loaded yet; build from the authoritative input snapshot.
            var statuses = input.Students.ToDictionary(x => x.StudentId, x => x.Status);
            return sheet with {
                Version = lesson.AttendanceVersion, ServerNow = dateTime.UtcNow, HasOpened = true, SavedAt = now,
                Students = sheet.Students.Select(x => x with {
                    Status = statuses[x.StudentId],
                    CheckedAt = changed.Any(c => c.StudentId == x.StudentId) ? now : x.CheckedAt
                }).ToList()
            };
        }, ct);

        if (savedSession is not null && newlyAbsent.Count > 0)
        {
            await NotifyAbsenceThresholdsAsync(savedSession, newlyAbsent, ct);
        }

        return result;
    }

    private async Task NotifyAbsenceThresholdsAsync(ClassSession session, IReadOnlyCollection<Guid> studentIds, CancellationToken ct)
    {
        try
        {
            var stats = await scheduleRepository.GetAbsenceStatsAsync(session.ClassId, studentIds, ct);
            var className = session.Class.ClassName;
            Guid? teacherUserId = null;
            foreach (var student in stats.Students)
            {
                var milestone = AbsencePolicy.HighestReachedMilestone(student.AbsentCount, stats.TotalSessions);
                if (milestone is int reached)
                {
                    await notificationOutboxWriter.EnqueueAsync(
                        NotificationEvents.AttendanceAbsenceWarning(
                            student.ClassStudentId, session.ClassId, className, reached,
                            student.AbsentCount, stats.TotalSessions, student.UserId),
                        ct);
                }

                if (AbsencePolicy.ExceedsTeacherThreshold(student.AbsentCount, stats.TotalSessions))
                {
                    teacherUserId ??= await classRepository.GetTeacherUserIdForClassAsync(session.ClassId, ct);
                    if (teacherUserId is Guid teacher)
                    {
                        await notificationOutboxWriter.EnqueueAsync(
                            NotificationEvents.AttendanceAbsenceExceeded(
                                student.ClassStudentId, student.StudentId, session.ClassId, className, student.FullName,
                                student.AbsentCount, stats.TotalSessions, teacher),
                            ct);
                    }
                }
            }

            await unitOfWork.SaveChangesAsync(ct);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            unitOfWork.ClearTrackedChanges();
            logger.LogError(exception, "Absence notifications failed. SessionId={SessionId}", session.SessionId);
        }
    }
    private static ConflictException AttendanceLocked(string? reason) =>
        new("Buổi học hiện không cho phép điểm danh hoặc chỉnh sửa.", $"Attendance.{reason}");

    public async Task<int> SaveDefaultAttendanceForCompletedSessionsAsync(CancellationToken ct = default)
    {
        var now = dateTime.UtcNow;
        var ids = await scheduleRepository.GetCompletedSessionsWithoutAttendanceAsync(now, 100, ct);
        var saved = 0;
        foreach (var id in ids)
        {
            try
            {
                saved += await SaveDefaultAttendanceForSessionAsync(id, ct);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                logger.LogWarning(exception, "Skipping default attendance for session {SessionId}.", id);
            }
        }
        return saved;
    }

    private async Task<int> SaveDefaultAttendanceForSessionAsync(Guid id, CancellationToken ct)
    {
        return await scheduleRepository.WithAttendanceSessionLockAsync(id, async () => {
            var session = await scheduleRepository.GetAttendanceSessionAsync(id, ct);
            var savedAt = dateTime.UtcNow;
            if (session is null || session.IsDeleted || session.Status == "Cancelled" || session.EndDateTime > savedAt
                || session.Lesson?.AttendanceOpenedAt is not null || session.Lesson?.Attendances.Count > 0)
                return 0;

            var students = await scheduleRepository.GetAttendanceStudentsAtSessionAsync(
                session.ClassId, session.StartDateTime, session.EndDateTime, ct);
            if (students.Count == 0)
                students = await scheduleRepository.GetActiveAttendanceStudentsAsync(session.ClassId, savedAt, ct);

            var lesson = session.Lesson;
            if (lesson is null)
            {
                lesson = new Lesson { SessionId = id, Session = session, Title = string.Empty };
                session.Lesson = lesson;
                scheduleRepository.AddAttendanceLesson(lesson);
            }

            lesson.AttendanceOpenedAt = savedAt;
            lesson.AttendanceSavedAt = savedAt;
            lesson.AttendanceSavedByUserId = null;
            lesson.AttendanceVersion++;
            foreach (var student in students)
            {
                lesson.AttendanceStudents.Add(new LessonAttendanceStudent {
                    LessonId = lesson.LessonId, StudentId = student.StudentId
                });
                var record = new AttendanceEntity {
                    LessonId = lesson.LessonId, StudentId = student.StudentId,
                    Status = "Present", CheckedAt = savedAt
                };
                lesson.Attendances.Add(record);
                scheduleRepository.AddAttendance(record);
            }

            await unitOfWork.SaveChangesAsync(ct);
            return 1;
        }, ct);
    }

    public async Task<MyAttendanceDto> GetMyAttendanceAsync(Guid sessionId, CancellationToken ct)
    {
        var user = await AttendanceUserAsync(ct);
        if (user.StudentProfile is null) throw new ForbiddenException("Chỉ học sinh được xem kết quả cá nhân.");
        var session = await AttendanceSessionAsync(sessionId, ct);
        var id = user.StudentProfile.StudentId;
        var opened = session.Lesson?.AttendanceOpenedAt is not null;
        var inRoster = session.Lesson?.AttendanceStudents.Any(x => x.StudentId == id) == true;
        if (!inRoster && !await scheduleRepository.IsAttendanceStudentEnrolledAsync(session.ClassId, id, ct))
            throw new ForbiddenException("Bạn không có quyền xem điểm danh của buổi học này.");
        var record = inRoster ? session.Lesson?.Attendances.SingleOrDefault(x => x.StudentId == id) : null;
        var now = dateTime.UtcNow;
        var reason = AttendancePolicy.LockReason(session, opened, now);
        return new(sessionId, record?.Status, record?.CheckedAt, opened, now, session.StartDateTime,
            session.EndDateTime, null,
            reason is "Cancelled" or "Completed", !opened || inRoster, reason);
    }
}
