using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Assignments.Helpers;

public static class QuestionTagApplicator
{
    public static IReadOnlyList<ExamImportParsedQuestion> Apply(
        IReadOnlyList<ExamImportParsedQuestion> questions,
        IReadOnlyList<QuestionTagSuggestion> suggestions,
        IReadOnlySet<Guid> validKnowledgeIds)
    {
        var byQuestion = suggestions
            .GroupBy(item => item.QuestionId)
            .ToDictionary(group => group.Key, group => group.First());

        var tagged = new List<ExamImportParsedQuestion>(questions.Count);
        foreach (var question in questions)
        {
            if (question.QuestionId is not Guid questionId
                || questionId == Guid.Empty
                || !byQuestion.TryGetValue(questionId, out var suggestion))
            {
                tagged.Add(Clear(question));
                continue;
            }

            tagged.Add(ApplyOne(question, suggestion, validKnowledgeIds));
        }

        return tagged;
    }

    private static ExamImportParsedQuestion ApplyOne(
        ExamImportParsedQuestion question,
        QuestionTagSuggestion suggestion,
        IReadOnlySet<Guid> validKnowledgeIds)
    {
        var nodeId = suggestion.KnowledgeNodeId;
        var levelOk = QuestionTagPlan.TryParseLevel(suggestion.CognitiveLevel, out var level);
        var nodeOk = nodeId is Guid id && id != Guid.Empty && validKnowledgeIds.Contains(id);
        if (!nodeOk || !levelOk || suggestion.Confidence is not decimal confidence)
        {
            return Clear(question);
        }

        var bounded = confidence < 0 ? 0 : confidence > 1 ? 1 : confidence;
        var confirmed = bounded >= QuestionTagPlan.ConfirmThreshold;
        var issues = question.ReviewIssues?.ToList() ?? [];
        if (!confirmed)
        {
            issues.Add(new ExamImportReviewIssue(
                Code: "tagNeedsConfirmation",
                Message: "Cần xác nhận chương, bài, kiến thức và mức độ.",
                Severity: "warning",
                Field: "curriculumNodeId"));
        }

        return question with
        {
            CurriculumNodeId = nodeId,
            CognitiveLevel = level.ToString(),
            TagSource = QuestionTagSource.AiSuggested.ToString(),
            TagConfidence = decimal.Round(bounded, 3),
            TagConfirmed = confirmed,
            ReviewIssues = issues
        };
    }

    private static ExamImportParsedQuestion Clear(ExamImportParsedQuestion question) =>
        question with
        {
            CurriculumNodeId = null,
            CognitiveLevel = null,
            TagSource = null,
            TagConfidence = null,
            TagConfirmed = false
        };
}
