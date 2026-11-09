using TuteClass.Application.Services.Analytics.Models;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Analytics;

internal static class StudentAssessmentMapping
{
    private static readonly TimeZoneInfo Vietnam =
        ResolveVietnamTimeZone();

    public static (DateTime? FromUtc, DateTime? ToUtcExclusive) ParseDateRange(string? fromDate, string? toDate)
    {
        DateTime? fromUtc = null;
        DateTime? toExclusive = null;
        if (!string.IsNullOrWhiteSpace(fromDate))
        {
            if (!DateOnly.TryParse(fromDate, out var from))
            {
                throw new Common.Exceptions.BadRequestException("from must be YYYY-MM-DD.");
            }

            fromUtc = TimeZoneInfo.ConvertTimeToUtc(from.ToDateTime(TimeOnly.MinValue), Vietnam);
        }

        if (!string.IsNullOrWhiteSpace(toDate))
        {
            if (!DateOnly.TryParse(toDate, out var to))
            {
                throw new Common.Exceptions.BadRequestException("to must be YYYY-MM-DD.");
            }

            toExclusive = TimeZoneInfo.ConvertTimeToUtc(to.AddDays(1).ToDateTime(TimeOnly.MinValue), Vietnam);
        }

        if (fromUtc.HasValue && toExclusive.HasValue && fromUtc >= toExclusive)
        {
            throw new Common.Exceptions.BadRequestException("from must not be after to.");
        }

        return (fromUtc, toExclusive);
    }

    public static string MapAcademicLevel(string? gradeBand) => gradeBand switch
    {
        StudentAssessmentLabels.XuatSac => StudentPopupCodes.Excellent,
        StudentAssessmentLabels.Gioi => StudentPopupCodes.Good,
        StudentAssessmentLabels.Kha => StudentPopupCodes.Fair,
        StudentAssessmentLabels.TrungBinh => StudentPopupCodes.Average,
        StudentAssessmentLabels.Kem => StudentPopupCodes.Weak,
        _ => StudentPopupCodes.Insufficient
    };

    public static string? MapAcademicLevelOrNull(string? gradeBand, int gradedCount) =>
        gradedCount == 0 || gradeBand is null ? null : MapAcademicLevel(gradeBand);

    public static string MapTrendCode(TrendResult? trend)
    {
        if (trend is null || !trend.SufficientData)
        {
            return StudentPopupCodes.Insufficient;
        }

        return trend.ScoreLabel switch
        {
            StudentAssessmentLabels.Tang => StudentPopupCodes.Up,
            StudentAssessmentLabels.Giam => StudentPopupCodes.Down,
            _ => StudentPopupCodes.Stable
        };
    }

    public static string MapAssignmentTrend(string? label) => label switch
    {
        StudentAssessmentLabels.Tang => StudentPopupCodes.Up,
        StudentAssessmentLabels.Giam => StudentPopupCodes.Down,
        StudentAssessmentLabels.OnDinh => StudentPopupCodes.Stable,
        _ => StudentPopupCodes.Insufficient
    };

    public static string MapCognitiveCode(string key)
    {
        if (key == CognitiveLevel.Recognize.ToString())
        {
            return StudentPopupCodes.Remember;
        }

        if (key == CognitiveLevel.Understand.ToString())
        {
            return StudentPopupCodes.Understand;
        }

        if (key == CognitiveLevel.Apply.ToString())
        {
            return StudentPopupCodes.Apply;
        }

        return key;
    }

    public static decimal? ToCorrectRate(decimal? percent) =>
        percent is null ? null : Math.Round(percent.Value / 100m, 3, MidpointRounding.AwayFromZero);

    public static decimal? ScoreDeltaOn10(TrendResult? trend)
    {
        if (trend is null || !trend.SufficientData || trend.Delta is null)
        {
            return null;
        }

        return Math.Round(trend.Delta.Value / 10m, 1, MidpointRounding.AwayFromZero);
    }

    private static TimeZoneInfo ResolveVietnamTimeZone()
    {
        foreach (var id in new[] { "SE Asia Standard Time", "Asia/Ho_Chi_Minh" })
        {
            try
            {
                return TimeZoneInfo.FindSystemTimeZoneById(id);
            }
            catch (TimeZoneNotFoundException)
            {
            }
            catch (InvalidTimeZoneException)
            {
            }
        }

        return TimeZoneInfo.CreateCustomTimeZone("Vietnam", TimeSpan.FromHours(7), "Vietnam", "Vietnam");
    }
}
