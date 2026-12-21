namespace TuteClass.API.Contracts.LearningPaths;

/// <param name="StartDate">yyyy-MM-dd.</param>
/// <param name="Weekdays">1 = Thứ 2 … 7 = Chủ nhật.</param>
/// <param name="Goal">AUTO (default) | REINFORCE | ADVANCE.</param>
public sealed record CreateLearningPathRequest(
    string? Title,
    string? Description,
    IReadOnlyList<Guid> NodeIds,
    string? Goal,
    DateOnly StartDate,
    int Weeks,
    IReadOnlyList<int> Weekdays,
    int SessionMinutes,
    bool? IncludePreTest = null);

/// <summary>Null fields are kept.</summary>
public sealed record UpdateLearningActivityRequest(
    string? Title,
    string? Instructions,
    decimal? PassThresholdPercent,
    int? MaxAttempts,
    int? HintsAllowed,
    int? EstimatedMinutes,
    int? RequestedItemCount = null);

/// <param name="QuestionIds">Quiz item ids to remove; empty = all.</param>
/// <param name="Refill">true (default) = replace with other bank questions at the same levels.</param>
public sealed record ReplaceQuestionsRequest(IReadOnlyList<Guid>? QuestionIds, bool? Refill);

public sealed record AddBankQuestionsRequest(IReadOnlyList<Guid> BankQuestionIds);

public sealed record FlashcardRequest(
    Guid? KnowledgeNodeId,
    string Front,
    string Back,
    string? Example,
    string? CommonMistake,
    string? Hint,
    string? Keyword = null,
    Guid? SourceCardId = null);

public sealed record SetFlashcardsRequest(IReadOnlyList<FlashcardRequest> Cards);

public sealed record MatchingPairRequest(Guid? KnowledgeNodeId, string Left, string Right, Guid? SourceCardId = null);

public sealed record SetMatchingRequest(IReadOnlyList<MatchingPairRequest> Pairs);

public sealed record ReviewFlashcardRequest(Guid CardId, bool Remembered);

/// <param name="MatchText">Short answer shown in the matching game; null / empty clears it.</param>
public sealed record SetMatchTextRequest(string? MatchText);

/// <param name="IsApproved">Only approved cards go into learning paths. Defaults to true for cards the teacher writes.</param>
public sealed record KnowledgeCardRequest(
    Guid KnowledgeNodeId,
    string Term,
    string Definition,
    string? MatchText,
    string? BlankKeyword,
    string? Example,
    string? CommonMistake,
    string? Hint,
    bool? IsApproved);

public sealed record ApproveKnowledgeCardsRequest(IReadOnlyList<Guid> CardIds);

public sealed record DraftKnowledgeCardsRequest(Guid LessonNodeId);

public sealed record QuizAnswerRequest(
    Guid QuestionId,
    IReadOnlyList<Guid>? SelectedOptionIds,
    IReadOnlyDictionary<Guid, bool>? Statements);

public sealed record MatchRequest(Guid LeftId, Guid RightId);

/// <summary>Send the field that fits the activity kind: answers (quiz/checkpoint/final), matches, or knownCardIds (flashcard).</summary>
public sealed record SubmitActivityRequest(
    IReadOnlyList<QuizAnswerRequest>? Answers,
    IReadOnlyList<MatchRequest>? Matches,
    IReadOnlyList<Guid>? KnownCardIds);

/// <param name="Name">Defaults to the path title.</param>
public sealed record SaveLearningPathTemplateRequest(string? Name, string? Description);

/// <param name="StartDate">yyyy-MM-dd.</param>
/// <param name="Weekdays">1 = Thứ 2 … 7 = Chủ nhật. Empty = the weekdays the template was saved with.</param>
public sealed record ApplyLearningPathTemplateRequest(DateOnly StartDate, IReadOnlyList<int>? Weekdays, string? Title);
