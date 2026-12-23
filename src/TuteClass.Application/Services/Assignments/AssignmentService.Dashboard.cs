using System.Globalization;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.Services.Classes.Models;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Assignments;

public sealed partial class AssignmentService
{
    public async Task<StudentDashboardDto> GetStudentDashboardAsync(
        Guid? classId,
        string? range,
        CancellationToken cancellationToken = default)
    {
        var student = await RequireStudentAsync(cancellationToken);
        var enrollments = (await classRepository.GetActiveEnrollmentsForStudentAsync(
            student.StudentId, null, cancellationToken)).ToList();

        if (classId is Guid requested && enrollments.All(enrollment => enrollment.ClassId != requested))
        {
            throw new ForbiddenException("Bạn không có quyền xem thống kê của lớp học này.");
        }

        var normalizedRange = string.IsNullOrWhiteSpace(range) ? "30d" : range.Trim().ToLowerInvariant();
        if (normalizedRange is not ("30d" or "90d" or "all"))
        {
            throw new BadRequestException("Khoảng thời gian không hợp lệ.");
        }

        var now = DateTime.UtcNow;
        var from = normalizedRange switch
        {
            "30d" => now.AddDays(-30),
            "90d" => now.AddDays(-90),
            _ => (DateTime?)null,
        };

        var classRows = new List<StudentDashboardClassAttendanceDto>();
        foreach (var enrollment in enrollments)
        {
            var sessions = await classRepository.GetStudentSessionAttendanceAsync(
                enrollment.ClassId, student.StudentId, cancellationToken);
            var inRange = sessions.Where(session => from is null || session.StartDateTime >= from).ToList();
            var completed = inRange.Where(session => session.EndDateTime <= now).ToList();
            classRows.Add(new StudentDashboardClassAttendanceDto(
                enrollment.ClassId,
                enrollment.Class?.ClassName ?? string.Empty,
                completed.Count(session => session.AttendanceStatus == "Present"),
                // Only sessions that were actually marked count towards the attendance rate; ones nobody took
                // attendance for are neither present nor absent and would otherwise silently lower it.
                completed.Count(session => session.AttendanceStatus is "Present" or "Absent"),
                inRange.Count(session => session.AttendanceStatus == "Absent"),
                inRange.Count,
                inRange
                    .OrderByDescending(session => session.StartDateTime)
                    .Select(session => new StudentDashboardSessionDto(
                        session.SessionId,
                        session.StartDateTime,
                        session.EndDateTime,
                        SessionAttendanceStatus(session, now),
                        session.LessonTitle))
                    .ToList()));
        }

        var scopeRows = classId is Guid selected
            ? classRows.Where(row => row.ClassId == selected).ToList()
            : classRows;
        var assignments = classId is Guid scopedClassId
            ? await assignmentRepository.GetPublishedExamsForStudentAsync(student.StudentId, scopedClassId, cancellationToken)
            : await assignmentRepository.GetPublishedExamsForStudentAsync(student.StudentId, cancellationToken);

        var previousFrom = from?.AddDays(normalizedRange == "90d" ? -90 : -30);
        var visibleScores = new List<VisibleScore>();
        var previousScores = new List<VisibleScore>();
        foreach (var assignment in assignments.Where(item => !item.IsDeleted && item.IsExam && item.Status == AssignmentStatuses.Published))
        {
            var latest = assignment.Attempts.OrderByDescending(attempt => attempt.StartedAt).FirstOrDefault();
            if (latest is not { Score: decimal score } || !AttemptStatuses.HasFinalScore(latest.Status))
                continue;
            if (assignment.TotalScore is not decimal total || total <= 0)
                continue;
            if (!IsScoreReleased(latest))
                continue;

            // Place a score on the day the student took the exam, not the day the teacher released grades:
            // releasing many grades at once would otherwise collapse them all into a single month.
            var scoredAt = latest.SubmittedAt ?? latest.GradesPublishedAt ?? assignment.Deadline;
            var visibleScore = new VisibleScore(
                assignment.Title,
                assignment.Class?.ClassName ?? string.Empty,
                decimal.Round(score / total * 10m, 2, MidpointRounding.AwayFromZero),
                scoredAt ?? now,
                latest.AttemptId,
                assignment.ClassId,
                assignment.Class?.SubjectId ?? Guid.Empty,
                assignment.Class?.Subject?.SubjectName ?? string.Empty,
                assignment.Class?.GradeLevel ?? string.Empty);
            if (from is DateTime start)
            {
                if (scoredAt is null || scoredAt < previousFrom) continue;
                if (scoredAt < start)
                {
                    previousScores.Add(visibleScore);
                    continue;
                }
            }

            visibleScores.Add(visibleScore);
        }

        return new StudentDashboardDto(
            classId,
            normalizedRange,
            scopeRows.Count,
            enrollments
                .Select(enrollment => new StudentDashboardClassOptionDto(enrollment.ClassId, enrollment.Class?.ClassName ?? string.Empty))
                .ToList(),
            SumAttendance(scopeRows),
            SumAttendance(classRows),
            classRows,
            BuildScoreMonths(visibleScores, from, now, normalizedRange),
            visibleScores
                .OrderByDescending(item => item.ScoredAt)
                .Select(item => new StudentDashboardScoreRowDto(item.Title, item.ClassName, item.Score, BucketLabel(ToLocal(item.ScoredAt), normalizedRange), item.AttemptId, item.ClassId))
                .ToList(),
            AverageOf(visibleScores),
            normalizedRange == "all" ? PreviousMonthAverage(visibleScores) : AverageOf(previousScores),
            visibleScores.Count,
            BuildSubjectGroups(visibleScores));
    }

    /// <summary>
    /// One group per (subject, grade level). Each group's average pools every graded exam of all its classes,
    /// so a class with more exams weighs more; classes stay listed separately inside the group.
    /// </summary>
    private static IReadOnlyList<StudentDashboardSubjectGroupDto> BuildSubjectGroups(IReadOnlyList<VisibleScore> scores)
        => scores
            .GroupBy(item => (item.SubjectId, item.GradeLevel))
            .Select(group => new StudentDashboardSubjectGroupDto(
                group.Key.SubjectId,
                group.First().SubjectName,
                group.Key.GradeLevel,
                GradeLabel(group.Key.GradeLevel),
                AverageOf(group.ToList())!.Value,
                group.Count(),
                group
                    .GroupBy(item => item.ClassId)
                    .Select(byClass => new StudentDashboardGroupClassDto(
                        byClass.Key,
                        byClass.First().ClassName,
                        AverageOf(byClass.ToList())!.Value,
                        byClass.Count()))
                    .OrderBy(item => item.ClassName, StringComparer.CurrentCultureIgnoreCase)
                    .ToList()))
            .OrderBy(group => group.SubjectName, StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(group => GradeSortKey(group.GradeLevel))
            .ToList();

    private static string GradeLabel(string gradeLevel)
        => gradeLevel switch
        {
            ClassGradeLevels.University => "Đại học",
            ClassGradeLevels.College => "Cao đẳng",
            "" or ClassGradeLevels.Other => "Khác",
            _ when gradeLevel.StartsWith("Grade", StringComparison.Ordinal) => $"Lớp {gradeLevel["Grade".Length..]}",
            _ => gradeLevel,
        };

    private static int GradeSortKey(string gradeLevel)
        => gradeLevel.StartsWith("Grade", StringComparison.Ordinal) && int.TryParse(gradeLevel["Grade".Length..], out var grade)
            ? grade
            : 100;

    /// <summary>Present / Absent as marked; Cancelled; Upcoming before it ends; Unmarked when it ended without a record.</summary>
    private static string SessionAttendanceStatus(StudentSessionAttendanceDto session, DateTime now)
    {
        if (session.AttendanceStatus is "Present" or "Absent") return session.AttendanceStatus;
        if (session.SessionStatus == "Cancelled") return "Cancelled";
        return session.EndDateTime > now ? "Upcoming" : "Unmarked";
    }

    private static StudentDashboardAttendanceDto SumAttendance(IReadOnlyList<StudentDashboardClassAttendanceDto> rows)
        => new(
            rows.Sum(row => row.PresentSessions),
            rows.Sum(row => row.CompletedSessions),
            rows.Sum(row => row.AbsentSessions),
            rows.Sum(row => row.TotalSessions));

    /// <summary>
    /// Chart buckets follow the selected range: 30d → one point per day, 90d → per week (Monday), all → per month.
    /// Labels are shared with <see cref="StudentDashboardScoreRowDto.Month"/> so the client can split a bucket by class.
    /// </summary>
    private static IReadOnlyList<StudentDashboardScoreMonthDto> BuildScoreMonths(
        IReadOnlyList<VisibleScore> scores,
        DateTime? from,
        DateTime now,
        string range)
    {
        if (scores.Count == 0 && from is null) return [];

        var localNow = ToLocal(now);
        var start = from is DateTime rangeStart ? ToLocal(rangeStart) : scores.Min(item => ToLocal(item.ScoredAt));
        var cursor = range switch
        {
            "30d" => start.Date,
            "90d" => StartOfWeek(start),
            _ => new DateTime(start.Year, start.Month, 1),
        };
        var end = range == "all" ? new DateTime(localNow.Year, localNow.Month, 1) : localNow.Date;

        var byLabel = scores
            .GroupBy(item => BucketLabel(ToLocal(item.ScoredAt), range))
            .ToDictionary(group => group.Key, group => group.Select(item => item.Score).ToList());
        var buckets = new List<StudentDashboardScoreMonthDto>();
        while (cursor <= end)
        {
            var label = BucketLabel(cursor, range);
            buckets.Add(new StudentDashboardScoreMonthDto(
                label,
                byLabel.TryGetValue(label, out var values)
                    ? decimal.Round(values.Average(), 2, MidpointRounding.AwayFromZero)
                    : null));
            cursor = range switch
            {
                "30d" => cursor.AddDays(1),
                "90d" => cursor.AddDays(7),
                _ => cursor.AddMonths(1),
            };
        }

        return buckets;
    }

    private static string BucketLabel(DateTime local, string range)
        => range switch
        {
            "30d" => local.ToString("dd/MM", CultureInfo.InvariantCulture),
            "90d" => StartOfWeek(local).ToString("dd/MM", CultureInfo.InvariantCulture),
            _ => local.ToString("MM/yyyy", CultureInfo.InvariantCulture),
        };

    private static DateTime StartOfWeek(DateTime local)
        => local.Date.AddDays(-(((int)local.DayOfWeek + 6) % 7));

    private static DateTime ToLocal(DateTime utc)
        => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), VietnamTimeZone());

    private static decimal? AverageOf(IReadOnlyList<VisibleScore> scores)
        => scores.Count == 0
            ? null
            : decimal.Round(scores.Average(item => item.Score), 2, MidpointRounding.AwayFromZero);

    private static decimal? PreviousMonthAverage(IReadOnlyList<VisibleScore> scores)
    {
        var months = scores
            .OrderBy(item => item.ScoredAt)
            .GroupBy(item => MonthLabel(item.ScoredAt))
            .ToList();
        return months.Count < 2 ? null : AverageOf(months[^2].ToList());
    }

    private static string MonthLabel(DateTime utc)
    {
        var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), VietnamTimeZone());
        return local.ToString("MM/yyyy");
    }

    private static TimeZoneInfo VietnamTimeZone()
    {
        foreach (var id in new[] { "SE Asia Standard Time", "Asia/Ho_Chi_Minh" })
        {
            try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
            catch (TimeZoneNotFoundException) { }
            catch (InvalidTimeZoneException) { }
        }

        return TimeZoneInfo.Utc;
    }

    private sealed record VisibleScore(string Title, string ClassName, decimal Score, DateTime ScoredAt, Guid AttemptId, Guid ClassId, Guid SubjectId, string SubjectName, string GradeLevel);
}
