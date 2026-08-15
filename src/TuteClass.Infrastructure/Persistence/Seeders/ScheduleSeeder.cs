using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TuteClass.Domain.Enums;

namespace TuteClass.Infrastructure.Persistence.Seeders;

/// <summary>
/// Seeds recurring patterns, sessions, lessons, and a small attendance sample.
/// Session clock times are Vietnam (UTC+7); stored as UTC.
/// </summary>
public sealed class ScheduleSeeder(ILogger<ScheduleSeeder> logger) : IDataSeeder
{
    private const int VietnamOffsetHours = 7;

    public int Order => 50;

    public async Task SeedAsync(ApplicationDbContext db, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var thisMondayVn = ThisMondayVietnam(now);

        await SeedPatternWithSessionsAsync(
            db,
            SeedConstants.PatternToan9AWeeknightsId,
            SeedConstants.ClassToan9Id,
            daysOfWeek: "Mon,Wed,Fri",
            startTime: "18:00:00",
            endTime: "20:00:00",
            repeatEndType: RepeatEndType.AfterOccurrences,
            occurrences: 6,
            thisMondayVn,
            offsetsFromMonday: [0, 2, 4, 7, 9, 11],
            startHourIct: 18,
            durationHours: 2,
            location: "Phòng A",
            meetingLink: null,
            titles: ["Ôn chương 3", "Hình học", "Đại số", "Luyện đề", "Chữa bài", "Kiểm tra 15 phút"],
            now,
            cancellationToken);

        await SeedPatternWithSessionsAsync(
            db,
            SeedConstants.PatternToan9ASaturdayId,
            SeedConstants.ClassToan9Id,
            daysOfWeek: "Sat",
            startTime: "19:00:00",
            endTime: "21:00:00",
            repeatEndType: RepeatEndType.UntilDate,
            occurrences: null,
            thisMondayVn,
            offsetsFromMonday: [5, 12, 19, 26],
            startHourIct: 19,
            durationHours: 2,
            location: "Phòng A",
            meetingLink: null,
            titles: ["Buổi T7 1", "Buổi T7 2", "Buổi T7 3", "Buổi T7 4"],
            now,
            cancellationToken);

        await SeedPatternWithSessionsAsync(
            db,
            SeedConstants.PatternAnhUniversityId,
            SeedConstants.ClassAnhUniversityId,
            daysOfWeek: "Tue",
            startTime: "19:00:00",
            endTime: "21:00:00",
            repeatEndType: RepeatEndType.AfterOccurrences,
            occurrences: 4,
            thisMondayVn,
            offsetsFromMonday: [1, 8, 15, 22],
            startHourIct: 19,
            durationHours: 2,
            location: null,
            meetingLink: "https://meet.tuteclass.local/anh-dh",
            titles: ["Speaking", "Listening", "Vocabulary", "Review"],
            now,
            cancellationToken);

        await SeedAttendanceSampleAsync(db, now, cancellationToken);

        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("ScheduleSeeder: demo patterns, sessions, lessons, attendance ready.");
    }

    private static async Task SeedPatternWithSessionsAsync(
        ApplicationDbContext db,
        Guid patternId,
        Guid classId,
        string daysOfWeek,
        string startTime,
        string endTime,
        RepeatEndType repeatEndType,
        int? occurrences,
        DateTime thisMondayVn,
        int[] offsetsFromMonday,
        int startHourIct,
        int durationHours,
        string? location,
        string? meetingLink,
        string[] titles,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var firstStart = ToUtc(thisMondayVn.AddDays(offsetsFromMonday[0]).AddHours(startHourIct));
        var lastEnd = ToUtc(
            thisMondayVn.AddDays(offsetsFromMonday[^1]).AddHours(startHourIct + durationHours));

        var patternExists = await db.SchedulePatterns
            .IgnoreQueryFilters()
            .AnyAsync(p => p.PatternId == patternId, cancellationToken);
        if (!patternExists)
        {
            db.SchedulePatterns.Add(new SchedulePattern
            {
                PatternId = patternId,
                ClassId = classId,
                DaysOfWeek = daysOfWeek,
                StartTime = startTime,
                EndTime = endTime,
                StartDate = firstStart,
                EndDate = lastEnd,
                RepeatEndType = repeatEndType.ToString(),
                Occurrences = occurrences,
                CreatedAt = now,
                IsDeleted = false
            });
        }

        for (var i = 0; i < offsetsFromMonday.Length; i++)
        {
            var start = ToUtc(thisMondayVn.AddDays(offsetsFromMonday[i]).AddHours(startHourIct));
            var end = start.AddHours(durationHours);
            var sessionId = SessionId(patternId, i);
            var lessonId = LessonId(patternId, i);

            var sessionExists = await db.ClassSessions
                .IgnoreQueryFilters()
                .AnyAsync(s => s.SessionId == sessionId, cancellationToken);
            if (!sessionExists)
            {
                db.ClassSessions.Add(new ClassSession
                {
                    SessionId = sessionId,
                    ClassId = classId,
                    PatternId = patternId,
                    StartDateTime = start,
                    EndDateTime = end,
                    Location = location,
                    MeetingLink = meetingLink,
                    Status = SessionStatusFor(start, end, now, i),
                    CancellationReason = i == 2 && end < now ? "Giáo viên bận việc đột xuất" : null,
                    CreatedAt = now,
                    IsDeleted = false
                });
            }

            var lessonExists = await db.Lessons
                .IgnoreQueryFilters()
                .AnyAsync(l => l.LessonId == lessonId, cancellationToken);
            if (!lessonExists)
            {
                db.Lessons.Add(new Lesson
                {
                    LessonId = lessonId,
                    SessionId = sessionId,
                    Title = titles[i],
                    ContentSummary = titles[i],
                    CreatedAt = now,
                    IsDeleted = false
                });
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private static async Task SeedAttendanceSampleAsync(
        ApplicationDbContext db,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var firstLessonId = LessonId(SeedConstants.PatternToan9AWeeknightsId, 0);
        var secondLessonId = LessonId(SeedConstants.PatternToan9AWeeknightsId, 1);

        await AddAttendanceIfMissing(
            db,
            AttendanceId(firstLessonId, SeedConstants.Student1ProfileId),
            firstLessonId,
            SeedConstants.Student1ProfileId,
            AttendanceStatus.Present,
            null,
            now,
            cancellationToken);
        await AddAttendanceIfMissing(
            db,
            AttendanceId(firstLessonId, SeedConstants.Student2ProfileId),
            firstLessonId,
            SeedConstants.Student2ProfileId,
            AttendanceStatus.Absent,
            "Xin phép việc gia đình",
            now,
            cancellationToken);
        await AddAttendanceIfMissing(
            db,
            AttendanceId(secondLessonId, SeedConstants.Student1ProfileId),
            secondLessonId,
            SeedConstants.Student1ProfileId,
            AttendanceStatus.Present,
            null,
            now,
            cancellationToken);
        await AddAttendanceIfMissing(
            db,
            AttendanceId(secondLessonId, SeedConstants.Student2ProfileId),
            secondLessonId,
            SeedConstants.Student2ProfileId,
            AttendanceStatus.Present,
            null,
            now,
            cancellationToken);
    }

    private static async Task AddAttendanceIfMissing(
        ApplicationDbContext db,
        Guid attendanceId,
        Guid lessonId,
        Guid studentId,
        AttendanceStatus status,
        string? reason,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var exists = await db.Attendances
            .IgnoreQueryFilters()
            .AnyAsync(a => a.AttendanceId == attendanceId, cancellationToken);
        if (exists)
        {
            return;
        }

        db.Attendances.Add(new Attendance
        {
            AttendanceId = attendanceId,
            LessonId = lessonId,
            StudentId = studentId,
            Status = status.ToString(),
            Reason = reason,
            CheckedAt = now,
            CreatedAt = now,
            IsDeleted = false
        });
    }

    private static string SessionStatusFor(DateTime start, DateTime end, DateTime now, int index)
    {
        if (index == 2 && end < now)
        {
            return SessionStatus.Cancelled.ToString();
        }

        if (end < now)
        {
            return SessionStatus.Completed.ToString();
        }

        return SessionStatus.Scheduled.ToString();
    }

    private static DateTime ThisMondayVietnam(DateTime utcNow)
    {
        var vn = utcNow.AddHours(VietnamOffsetHours);
        var daysSinceMonday = ((int)vn.DayOfWeek + 6) % 7;
        return vn.Date.AddDays(-daysSinceMonday);
    }

    private static DateTime ToUtc(DateTime vietnamLocal) =>
        DateTime.SpecifyKind(vietnamLocal.AddHours(-VietnamOffsetHours), DateTimeKind.Utc);

    private static Guid SessionId(Guid patternId, int index)
    {
        var bytes = patternId.ToByteArray();
        bytes[15] = (byte)(0xA0 + index);
        return new Guid(bytes);
    }

    private static Guid LessonId(Guid patternId, int index)
    {
        var bytes = patternId.ToByteArray();
        bytes[15] = (byte)(0xB0 + index);
        return new Guid(bytes);
    }

    private static Guid AttendanceId(Guid lessonId, Guid studentId)
    {
        var left = lessonId.ToByteArray();
        var right = studentId.ToByteArray();
        for (var i = 0; i < 8; i++)
        {
            left[i] ^= right[i + 8];
        }

        left[6] = (byte)((left[6] & 0x0F) | 0x40);
        left[8] = (byte)((left[8] & 0x3F) | 0x80);
        return new Guid(left);
    }
}
