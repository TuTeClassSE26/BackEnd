using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Assignments.Helpers;

public static class QuestionTagFields
{
    public static void CopySuggestion(ExamImportQuestionCorrection correction, ExamImportReviewQuestionDto question)
    {
        correction.CurriculumNodeId = question.CurriculumNodeId;
        correction.CognitiveLevel = ParseLevel(question.CognitiveLevel);
        correction.TagSource = ParseSource(question.TagSource);
        correction.TagConfidence = question.TagConfidence;
        correction.TagConfirmed = question.TagConfirmed && correction.CurriculumNodeId is not null && correction.CognitiveLevel is not null;
    }

    public static void ApplyOfficial(AssignmentQuestion question, ExamImportReviewQuestionDto source)
    {
        if (source.TagConfirmed
            && source.CurriculumNodeId is Guid nodeId
            && nodeId != Guid.Empty
            && QuestionTagPlan.TryParseLevel(source.CognitiveLevel, out var level))
        {
            question.CurriculumNodeId = nodeId;
            question.CognitiveLevel = level;
            question.TagSource = ParseSource(source.TagSource) ?? QuestionTagSource.Teacher;
            question.TagConfidence = source.TagSource == QuestionTagSource.AiSuggested.ToString()
                ? source.TagConfidence
                : null;
            question.TagConfirmed = true;
            return;
        }

        question.CurriculumNodeId = null;
        question.CognitiveLevel = null;
        question.TagSource = null;
        question.TagConfidence = null;
        question.TagConfirmed = false;
    }

    public static ExamImportReviewQuestionDto WithSuggestion(
        ExamImportReviewQuestionDto question,
        Guid? curriculumNodeId,
        CognitiveLevel? cognitiveLevel,
        QuestionTagSource? tagSource,
        decimal? tagConfidence,
        bool tagConfirmed) =>
        question with
        {
            CurriculumNodeId = curriculumNodeId,
            CognitiveLevel = cognitiveLevel?.ToString(),
            TagSource = tagSource?.ToString(),
            TagConfidence = tagConfidence,
            TagConfirmed = tagConfirmed
        };

    private static CognitiveLevel? ParseLevel(string? value) =>
        QuestionTagPlan.TryParseLevel(value, out var level) ? level : null;

    private static QuestionTagSource? ParseSource(string? value) =>
        Enum.TryParse<QuestionTagSource>(value, ignoreCase: true, out var source) && Enum.IsDefined(source)
            ? source
            : null;
}
