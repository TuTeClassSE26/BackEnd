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
    string? Hint);

public sealed record SetFlashcardsRequest(IReadOnlyList<FlashcardRequest> Cards);

public sealed record ReviewFlashcardRequest(Guid CardId, bool Remembered);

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
