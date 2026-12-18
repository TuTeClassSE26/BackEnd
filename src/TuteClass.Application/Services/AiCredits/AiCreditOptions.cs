namespace TuteClass.Application.Services.AiCredits;

/// <summary>Feature keys used for estimates, reservations and the AIRequests usage log.</summary>
public static class AiFeatures
{
    public const string AssignmentGenerate = "AssignmentGenerate";
    public const string ExamImport = "ExamImport";
    public const string QuestionEdit = "QuestionEdit";
    public const string StemVisual = "StemVisual";
    public const string EssayGrading = "EssayGrading";
    public const string RubricBatchGenerate = "RubricBatchGenerate";
    public const string RubricGenerate = "RubricGenerate";
    public const string EssayOcr = "EssayOcr";
    public const string EssayQuestionGrading = "EssayQuestionGrading";
    public const string TeacherReferenceExtract = "TeacherReferenceExtract";
    public const string OfficialRubricIngest = "OfficialRubricIngest";
    public const string LearningPathContent = "LearningPathContent";
    public const string LearningPathHints = "LearningPathHints";
    public const string LearningPathQuestions = "LearningPathQuestions";
    public const string StudentInsights = "StudentInsights";
    public const string StudentComment = "StudentComment";

    /// <summary>
    /// Starting estimates in credits (1 credit = <see cref="AiCreditOptions.UsdPerCredit"/>), biased high.
    /// Tune them in configuration once real usage is visible in the AIRequests log.
    /// </summary>
    public static IReadOnlyDictionary<string, AiCreditEstimate> Defaults { get; } = new Dictionary<string, AiCreditEstimate>
    {
        [AssignmentGenerate] = new(300, 60),       // per generated question
        [ExamImport] = new(1500, 0),
        [QuestionEdit] = new(150, 0),
        [StemVisual] = new(200, 0),
        [EssayGrading] = new(300, 100),            // per essay question in the submission
        [RubricBatchGenerate] = new(100, 300),     // per question
        [RubricGenerate] = new(300, 0),
        [EssayOcr] = new(150, 0),
        [EssayQuestionGrading] = new(100, 150),    // per question graded
        [TeacherReferenceExtract] = new(300, 0),
        [OfficialRubricIngest] = new(50, 0),
        [LearningPathContent] = new(800, 0),
        [LearningPathHints] = new(50, 50),         // per question
        [LearningPathQuestions] = new(50, 100),    // per question slot
        [StudentInsights] = new(300, 0),
        [StudentComment] = new(200, 0),
    };
}

public sealed record AiCreditEstimate(int Base, int PerUnit);

public sealed class AiCreditOptions
{
    public const string SectionName = "AiCredits";

    /// <summary>USD value of one credit. Credits charged = ceil(cost / UsdPerCredit).</summary>
    public decimal UsdPerCredit { get; set; } = 0.0001m;

    /// <summary>VND per USD, only to show AI cost next to revenue in admin reports. Update when the rate moves.</summary>
    public decimal UsdToVndRate { get; set; } = 25_500m;

    /// <summary>Billing rate for tokens of models the AI service has no price for.</summary>
    public int UnpricedTokensPerCredit { get; set; } = 100;

    /// <summary>How long a hold for a direct (HTTP) AI call lives before the expiry job returns it.</summary>
    public int CallReservationMinutes { get; set; } = 15;

    /// <summary>How long a hold for a queued AI job lives before the expiry job returns it.</summary>
    public int JobReservationMinutes { get; set; } = 180;

    /// <summary>Per-feature overrides of <see cref="AiFeatures.Defaults"/>.</summary>
    public Dictionary<string, AiCreditEstimate> Estimates { get; set; } = new();

    public int Estimate(string feature, int units)
    {
        var estimate = Estimates.TryGetValue(feature, out var configured)
            ? configured
            : AiFeatures.Defaults.TryGetValue(feature, out var fallback) ? fallback : new AiCreditEstimate(500, 0);
        return Math.Max(1, estimate.Base + estimate.PerUnit * Math.Max(0, units));
    }

    public int ToCredits(AiUsage usage)
    {
        if (usage.IsEmpty && usage.CostUsd <= 0) return 0;
        var priced = UsdPerCredit > 0 ? usage.CostUsd / UsdPerCredit : 0m;
        var unpriced = UnpricedTokensPerCredit > 0 ? (decimal)usage.UnpricedTokens / UnpricedTokensPerCredit : 0m;
        var credits = (int)Math.Ceiling(priced + unpriced);
        return Math.Max(1, credits);
    }
}
