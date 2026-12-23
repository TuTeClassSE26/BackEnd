namespace TuteClass.Domain.Enums;

/// <summary>Lifecycle of a learning path. Only <see cref="Published"/> paths are visible to the student.</summary>
public static class LearningPathStatuses
{
    public const string Draft = "DRAFT";
    public const string Published = "PUBLISHED";
    public const string Completed = "COMPLETED";
    public const string Archived = "ARCHIVED";
}

/// <summary>Why the teacher builds the path. Mirrors FrontEnd <c>Purpose</c>/<c>PersonalGoal</c>.</summary>
public static class LearningPathGoals
{
    /// <summary>Let the planner decide per lesson from mastery data.</summary>
    public const string Auto = "AUTO";

    /// <summary>Never go above CONSOLIDATE (củng cố).</summary>
    public const string Reinforce = "REINFORCE";

    /// <summary>Push every non-remediate lesson one strategy higher (nâng cao).</summary>
    public const string Advance = "ADVANCE";

    public static readonly IReadOnlyList<string> All = [Auto, Reinforce, Advance];
}

/// <summary>Whole-student band, used for display and default thresholds only.</summary>
public static class LearnerTiers
{
    public const string Weak = "WEAK";
    public const string Average = "AVERAGE";
    public const string Strong = "STRONG";
    public const string InsufficientData = "INSUFFICIENT_DATA";
}

/// <summary>Per-lesson strategy. This is the main lever that makes weak / average / strong paths differ.</summary>
public static class StageStrategies
{
    /// <summary>Lấp lỗ hổng: nhiều lý thuyết, Nhận biết/Thông hiểu, nhiều gợi ý, ngưỡng 70%.</summary>
    public const string Remediate = "REMEDIATE";

    /// <summary>Củng cố: Thông hiểu/Vận dụng, ít gợi ý, ngưỡng 80%.</summary>
    public const string Consolidate = "CONSOLIDATE";

    /// <summary>Nâng cao: kiểm tra trước để bỏ qua (test-out), Vận dụng, không gợi ý, ngưỡng 85%.</summary>
    public const string Extend = "EXTEND";

    /// <summary>Last stage: full test to compare against the baseline.</summary>
    public const string FinalTest = "FINAL_TEST";

    /// <summary>First stage: same blueprint as the final test, so pre/post can be compared fairly.</summary>
    public const string PreTest = "PRE_TEST";

    public static bool IsLesson(string strategy) => strategy is Remediate or Consolidate or Extend;
}

public static class LearningActivityKinds
{
    public const string Flashcard = "FLASHCARD";
    public const string Matching = "MATCHING";
    public const string Quiz = "QUIZ";
    public const string Checkpoint = "CHECKPOINT";
    public const string FinalTest = "FINAL_TEST";
    public const string PreTest = "PRE_TEST";

    public static bool IsScored(string kind) =>
        kind is Quiz or Checkpoint or FinalTest or PreTest or Matching;

    public static bool UsesQuestions(string kind) =>
        kind is Quiz or Checkpoint or FinalTest or PreTest;
}

public static class LearningActivityStatuses
{
    public const string Locked = "LOCKED";
    public const string Available = "AVAILABLE";
    public const string Completed = "COMPLETED";

    /// <summary>Skipped because the student passed the stage pre-test (test-out).</summary>
    public const string Skipped = "SKIPPED";
}

/// <summary>Where the content of an activity came from.</summary>
public static class LearningContentSources
{
    /// <summary>Built deterministically from the curriculum tree (no AI).</summary>
    public const string Curriculum = "CURRICULUM";
    public const string Bank = "BANK";
    public const string Ai = "AI";

    /// <summary>Bank questions topped up with AI-generated ones.</summary>
    public const string BankAndAi = "BANK_AI";
    public const string Teacher = "TEACHER";

    /// <summary>Flashcards / matching pairs taken from the teacher's approved knowledge cards.</summary>
    public const string KnowledgeCard = "KNOWLEDGE_CARD";
}

/// <summary>Who wrote a knowledge card.</summary>
public static class KnowledgeCardSources
{
    public const string Teacher = "TEACHER";
    public const string Ai = "AI";
}
