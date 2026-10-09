namespace TuteClass.API.Contracts.Assignments;

public sealed record ConfirmGradeAnswerRequest(decimal FinalScore, string? FeedbackComment, string? GradedBy);
