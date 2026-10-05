using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Assignments.Models;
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
                completed.Count,
                inRange.Count(session => session.AttendanceStatus == "Absent"),
                inRange.Count));
        }

        var scopeRows = classId is Guid selected
            ? classRows.Where(row => row.ClassId == selected).ToList()
            : classRows;
        var assignments = classId is Guid scopedClassId
            ? await assignmentRepository.GetPublishedExamsForStudentAsync(student.StudentId, scopedClassId, cancellationToken)
            : await assignmentRepository.GetPublishedExamsForStudentAsync(student.StudentId, cancellationToken);

        var visibleScores = new List<VisibleScore>();
        foreach (var assignment in assignments.Where(item => !item.IsDeleted && item.IsExam && item.Status == AssignmentStatuses.Published))
        {
            var latest = assignment.Attempts.OrderByDescending(attempt => attempt.StartedAt).FirstOrDefault();
            if (latest is not { Status: AttemptStatuses.Graded, Score: decimal score }
                || assignment.TotalScore is not decimal total || total <= 0
                || !await assignmentRepository.IsClassScoreVisibleAsync(assignment.ClassId, cancellationToken)
                || !await AreScoresReleasableAsync(assignment, cancellationToken))
            {
                continue;
            }

            var scoredAt = latest.GradesPublishedAt ?? latest.SubmittedAt ?? assignment.Deadline;
            if (from is DateTime start && (scoredAt is null || scoredAt < start)) continue;
            visibleScores.Add(new VisibleScore(
                assignment.Title,
                assignment.Class?.ClassName ?? string.Empty,
                decimal.Round(score / total * 10m, 2, MidpointRounding.AwayFromZero),
                scoredAt ?? now));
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
            BuildScoreMonths(visibleScores, from, now),
            visibleScores
                .OrderByDescending(item => item.ScoredAt)
                .Select(item => new StudentDashboardScoreRowDto(item.Title, item.ClassName, item.Score))
                .ToList(),
            visibleScores.Count == 0 ? null : decimal.Round(visibleScores.Average(item => item.Score), 2, MidpointRounding.AwayFromZero),
            visibleScores.Count);
    }

    private static StudentDashboardAttendanceDto SumAttendance(IReadOnlyList<StudentDashboardClassAttendanceDto> rows)
        => new(
            rows.Sum(row => row.PresentSessions),
            rows.Sum(row => row.CompletedSessions),
            rows.Sum(row => row.AbsentSessions),
            rows.Sum(row => row.TotalSessions));

    private static IReadOnlyList<StudentDashboardScoreMonthDto> BuildScoreMonths(
        IReadOnlyList<VisibleScore> scores,
        DateTime? from,
        DateTime now)
    {
        if (scores.Count == 0 && from is null) return [];

        var zone = VietnamTimeZone();
        var localNow = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(now, DateTimeKind.Utc), zone);
        var start = from is DateTime rangeStart
            ? TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(rangeStart, DateTimeKind.Utc), zone)
            : scores.Min(item => TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(item.ScoredAt, DateTimeKind.Utc), zone));
        var cursor = new DateTime(start.Year, start.Month, 1);
        var end = new DateTime(localNow.Year, localNow.Month, 1);
        var months = new List<StudentDashboardScoreMonthDto>();
        while (cursor <= end)
        {
            var values = scores
                .Where(item =>
                {
                    var local = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(item.ScoredAt, DateTimeKind.Utc), zone);
                    return local.Year == cursor.Year && local.Month == cursor.Month;
                })
                .Select(item => item.Score)
                .ToList();
            months.Add(new StudentDashboardScoreMonthDto(
                cursor.ToString("MM/yyyy"),
                values.Count == 0 ? null : decimal.Round(values.Average(), 2, MidpointRounding.AwayFromZero)));
            cursor = cursor.AddMonths(1);
        }

        return months;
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

    private sealed record VisibleScore(string Title, string ClassName, decimal Score, DateTime ScoredAt);
}
