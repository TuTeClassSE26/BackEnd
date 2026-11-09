using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Assignments.Helpers;

public static class StudentAssessmentLabels
{
    public const string Tot = "Tốt";
    public const string DatMotPhan = "Đạt một phần";
    public const string CanCaiThien = "Cần cải thiện";
    public const string ChuaDuDuLieu = "Chưa đủ dữ liệu";

    public const string Tang = "Tăng";
    public const string Giam = "Giảm";
    public const string OnDinh = "Ổn định";
    public const string TienBo = "Tiến bộ";
    public const string DiXuong = "Đi xuống";

    public const string NhanhDiemCao = "nhanh, điểm cao";
    public const string NhanhDiemThap = "nhanh, điểm thấp";
    public const string ChamDiemCao = "chậm, điểm cao";
    public const string ChamDiemThap = "chậm, điểm thấp";

    public const string SaiTinhToan = "sai tính toán";
    public const string SaiLapLuan = "sai lập luận";
    public const string ThieuBuoc = "thiếu bước";

    public const string XuatSac = "Xuất sắc";
    public const string Gioi = "Giỏi";
    public const string Kha = "Khá";
    public const string TrungBinh = "Trung bình";
    public const string Kem = "Kém";

    public const string TronVen = "Trọn vẹn";
    public const string MotPhan = "Một phần";
    public const string SaiHan = "Sai hẳn";
    public const string BoTrong = "Bỏ trống";
}

public sealed record AssessmentQuestionInput(
    Guid QuestionId,
    Guid AssignmentId,
    decimal MaxScore,
    decimal? EarnedScore,
    bool IsAttempted,
    bool IncludeInMastery,
    Guid? KnowledgeNodeId,
    string? KnowledgeName,
    Guid? LessonNodeId,
    string? LessonName,
    Guid? ChapterNodeId,
    string? ChapterName,
    CognitiveLevel? CognitiveLevel,
    string? FirstErrorStepName,
    string? FirstErrorKind,
    bool LowStepConfidence,
    bool HasStepGrading);

public sealed record AssessmentAssignmentInput(
    Guid AssignmentId,
    string Title,
    DateTime SubmittedAt,
    int? DurationMinutes,
    DateTime StartedAt,
    DateTime? SubmittedAtExact,
    IReadOnlyList<AssessmentQuestionInput> Questions);

public sealed record MasteryGroupResult(
    string Key,
    string Name,
    string? ParentKey,
    decimal? GradedRatioPercent,
    decimal? AllRatioPercent,
    int GradedCount,
    int TotalCount,
    int BlankCount,
    string Label,
    bool SufficientData);

public sealed record PaceResult(
    Guid AssignmentId,
    decimal? TimeRatio,
    decimal ScorePercent,
    string? Style);

public sealed record TrendResult(
    string Key,
    string Name,
    decimal? PreviousPercent,
    decimal? RecentPercent,
    decimal? Delta,
    string ScoreLabel,
    bool ComparableDifficulty,
    string? AbilityLabel,
    bool SufficientData);

public sealed record ReviewItem(
    string Text,
    string Kind,
    decimal? RatioPercent,
    int QuestionCount);

public sealed record StrengthWeaknessItem(
    string Text,
    string Kind,
    string Label,
    decimal? RatioPercent,
    int QuestionCount);

public sealed record ScoreSeriesPoint(
    Guid AssignmentId,
    string Title,
    DateTime SubmittedAt,
    decimal ScoreOn10,
    decimal ScorePercent);

public sealed record AssignmentBreakdownResult(
    Guid AssignmentId,
    string Title,
    DateTime SubmittedAt,
    decimal ScoreOn10,
    decimal ScorePercent,
    decimal? PreviousScoreOn10,
    decimal? ScoreDeltaOn10,
    string? ScoreTrendLabel,
    IReadOnlyList<MasteryGroupResult> Knowledge,
    IReadOnlyList<MasteryGroupResult> KnowledgeGood,
    IReadOnlyList<MasteryGroupResult> KnowledgeWeak,
    IReadOnlyList<MasteryGroupResult> Cognitive);

public sealed record StudentAssessmentProfile(
    string SubjectName,
    int GradedAssignmentCount,
    decimal? AverageScoreOn10,
    string? GradeBand,
    bool NeedsAttention,
    bool InsufficientData,
    string? TrendLabel,
    IReadOnlyList<StrengthWeaknessItem> Strengths,
    IReadOnlyList<StrengthWeaknessItem> Weaknesses,
    IReadOnlyList<ScoreSeriesPoint> ScoreSeries,
    IReadOnlyList<MasteryGroupResult> Knowledge,
    IReadOnlyList<MasteryGroupResult> Lessons,
    IReadOnlyList<MasteryGroupResult> Chapters,
    IReadOnlyList<MasteryGroupResult> Cognitive,
    IReadOnlyList<PaceResult> RecentPace,
    TrendResult? SubjectTrend,
    IReadOnlyList<TrendResult> ChapterTrends,
    IReadOnlyList<ReviewItem> ReviewList,
    bool AvoidingApply,
    string? DominantFirstErrorKind,
    IReadOnlyList<string> TopFirstErrorSteps,
    object AiInput);
