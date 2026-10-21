using TuteClass.Domain.Enums;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Application.Services.Assignments;

public sealed partial class AssignmentService
{
    private async Task<StudentAttemptResultDto> BuildVisibleResultAsync(AssignmentAttempt attempt, CancellationToken cancellationToken)
    {
        var allSubmitted = await assignmentRepository.HaveAllStudentsSubmittedAsync(
            attempt.Assignment.AssignmentId, attempt.Assignment.ClassId, cancellationToken);
        var canViewScore = allSubmitted || attempt.Assignment.Deadline is { } deadline && deadline <= DateTime.UtcNow;
        var showScores = canViewScore && attempt.Status == AttemptStatuses.Graded;
        var result = BuildResultDto(attempt);
        var answers = attempt.StudentAnswers.ToDictionary(a => a.QuestionId);
        var questions = canViewScore ? attempt.Assignment.Questions.OrderBy(q => q.OrderIndex).Select(q =>
        {
            answers.TryGetValue(q.QuestionId, out var answer);
            var essay = string.Equals(q.QuestionType, "ESSAY", StringComparison.OrdinalIgnoreCase);
            var correctIds = showScores && !essay ? q.Options.Where(o => o.IsCorrect).Select(o => o.OptionId).ToList() : null;
            return new StudentQuestionResultDto(q.QuestionId, q.OrderIndex, q.QuestionType, q.Content, q.Score,
                q.Options.OrderBy(o => o.OrderIndex).Select(o => new StudentChoiceDto(o.OptionId, o.Content, o.OrderIndex)).ToList(),
                answer?.SelectedOptionId, answer?.AnswerText, showScores ? answer?.Score : null, correctIds,
                correctIds is not null && answer?.SelectedOptionId is Guid selected ? correctIds.Contains(selected) : null);
        }).ToList() : [];
        return result with
        {
            AllStudentsCompleted = allSubmitted,
            CanViewScore = canViewScore,
            Questions = questions,
            Score = showScores ? result.Score : null, TotalScore = showScores ? result.TotalScore : null,
            CorrectCount = showScores ? result.CorrectCount : null, WrongCount = showScores ? result.WrongCount : null,
            UnansweredCount = showScores ? result.UnansweredCount : null
        };
    }
}
