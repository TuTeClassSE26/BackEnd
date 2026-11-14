namespace TuteClass.Application.Services.LearningPaths.Models;

// HTTP contract with AI-Services POST /api/v1/learning-paths/content (camelCase JSON).
// Mirror: AI-Services/app/schemas/learning_paths.py. Change both together.

public sealed record LearningPathAiKnowledge(Guid NodeId, string Name, string? Requirement);

public sealed record LearningPathAiStage(
    string StageKey,
    string LessonName,
    string? ChapterName,
    string Strategy,
    decimal? BaselinePercent,
    int FlashcardCount,
    IReadOnlyList<LearningPathAiKnowledge> Knowledge);

public sealed record LearningPathAiSession(
    string SessionKey,
    string StageKey,
    int OrderIndex,
    IReadOnlyList<string> ActivityKinds);

public sealed record LearningPathAiRequest(
    string Subject,
    string GradeLevel,
    string LearnerTier,
    string Goal,
    IReadOnlyList<LearningPathAiStage> Stages,
    IReadOnlyList<LearningPathAiSession> Sessions);

public sealed record LearningPathAiFlashcard(
    Guid KnowledgeNodeId,
    string Front,
    string Back,
    string? Example,
    string? CommonMistake,
    string? Hint);

public sealed record LearningPathAiStageContent(string StageKey, IReadOnlyList<LearningPathAiFlashcard> Flashcards);

public sealed record LearningPathAiSessionText(string SessionKey, string? Title, string? Goal);

public sealed record LearningPathAiResponse(
    string? Rationale,
    IReadOnlyList<LearningPathAiStageContent> Stages,
    IReadOnlyList<LearningPathAiSessionText> Sessions);

// ── Hints: POST /api/v1/learning-paths/hints ────────────────────────────────

public sealed record LearningPathAiHintQuestion(
    string QuestionKey,
    string LessonName,
    string Level,
    string Type,
    string Content,
    IReadOnlyList<string> Options,
    IReadOnlyList<string> CorrectOptions,
    int HintCount);

public sealed record LearningPathAiHintRequest(
    string Subject,
    string GradeLevel,
    IReadOnlyList<LearningPathAiHintQuestion> Questions);

public sealed record LearningPathAiHintItem(string QuestionKey, IReadOnlyList<string> Hints);

public sealed record LearningPathAiHintResponse(IReadOnlyList<LearningPathAiHintItem> Items);

// ── Gap-fill questions: POST /api/v1/learning-paths/questions ───────────────

/// <summary>One requested question: which knowledge node it must test.</summary>
public sealed record LearningPathAiQuestionTarget(Guid KnowledgeNodeId, string KnowledgeName, string? Requirement);

/// <summary>Questions for one activity at one cognitive level (Recognize | Understand | Apply).</summary>
public sealed record LearningPathAiQuestionSlot(
    string SlotKey,
    string LessonName,
    string? ChapterName,
    string Level,
    IReadOnlyList<LearningPathAiQuestionTarget> Targets);

public sealed record LearningPathAiQuestionRequest(
    string Subject,
    int Grade,
    IReadOnlyList<LearningPathAiQuestionSlot> Slots);

public sealed record LearningPathAiGeneratedChoice(string Label, string Content);

public sealed record LearningPathAiGeneratedQuestion(
    Guid KnowledgeNodeId,
    string Stem,
    IReadOnlyList<LearningPathAiGeneratedChoice> Choices,
    IReadOnlyList<string> CorrectLabels,
    string? Solution);

public sealed record LearningPathAiQuestionSlotResult(string SlotKey, IReadOnlyList<LearningPathAiGeneratedQuestion> Questions);

public sealed record LearningPathAiQuestionResponse(IReadOnlyList<LearningPathAiQuestionSlotResult> Slots);
