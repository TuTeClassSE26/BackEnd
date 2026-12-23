using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Application.Services.Assignments.Helpers;

internal static class AssignmentQuestionTypes
{
    public static bool IsEssay(AssignmentQuestion question) =>
        string.Equals(question.QuestionType, "ESSAY", StringComparison.OrdinalIgnoreCase);

    public static bool IsMcq(AssignmentQuestion question) =>
        string.Equals(question.QuestionType, "MCQ", StringComparison.OrdinalIgnoreCase);

    public static bool IsTrueFalse(AssignmentQuestion question) =>
        IsTrueFalse(question.QuestionType);

    public static bool IsTrueFalse(string? questionType) =>
        string.Equals(questionType, "TRUE_FALSE", StringComparison.OrdinalIgnoreCase);

    public static bool StoresOptions(string? questionType) =>
        string.Equals(questionType, "MCQ", StringComparison.OrdinalIgnoreCase)
        || IsTrueFalse(questionType);

    public static bool HasEssayResponse(
        IReadOnlyDictionary<Guid, StudentAnswer> answerMap,
        Guid questionId)
    {
        if (!answerMap.TryGetValue(questionId, out var essayAnswer) || essayAnswer.IsDeleted)
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(essayAnswer.AnswerText))
        {
            return true;
        }

        return essayAnswer.Attachments.Any(attachment => !attachment.IsDeleted);
    }
}
