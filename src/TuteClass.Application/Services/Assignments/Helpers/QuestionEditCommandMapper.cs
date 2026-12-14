using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.Services.Assignments.Models.AiContracts;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Assignments.Helpers;

public static class QuestionEditCommandMapper
{
    public static QuestionEditAiCommand ToAiCommand(
        ExamImportJob job,
        ExamImportQuestionAiEdit edit,
        ExamImportReviewQuestionDto original,
        RequestExamImportQuestionAiEditInput input,
        IReadOnlyList<string> imageKeys,
        Guid messageId,
        DateTime requestedAtUtc,
        QuestionFigureContext? figure = null)
    {
        ArgumentNullException.ThrowIfNull(job);
        ArgumentNullException.ThrowIfNull(edit);
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(input);

        var bucket = job.ResultBucket ?? job.OriginalBucket
            ?? throw new InvalidOperationException("Exam import job must have a storage bucket before AI edit.");

        var snapshotType = string.IsNullOrWhiteSpace(input.QuestionType)
            ? original.QuestionType
            : input.QuestionType.Trim().ToUpperInvariant();

        return new QuestionEditAiCommand(
            SchemaVersion: QuestionEditAiContract.SchemaVersion,
            MessageId: messageId,
            JobId: job.JobId,
            JobType: QuestionEditAiContract.JobType,
            CorrelationId: edit.EditId.ToString(),
            RequestedAt: DateTime.SpecifyKind(requestedAtUtc, DateTimeKind.Utc),
            EditId: edit.EditId,
            QuestionId: edit.QuestionId,
            Prompt: input.Prompt.Trim(),
            Snapshot: new QuestionEditSnapshot(
                Content: input.Content.Trim(),
                QuestionType: snapshotType,
                Explanation: string.IsNullOrWhiteSpace(input.Explanation) ? original.Explanation : input.Explanation.Trim(),
                Score: original.Score,
                OrderIndex: original.OrderIndex,
                Choices: (input.Choices ?? []).Select((choice, index) => new QuestionEditChoiceSnapshot(
                    Label: string.IsNullOrWhiteSpace(choice.Label)
                        ? ((char)('A' + Math.Clamp(index, 0, 25))).ToString()
                        : choice.Label.Trim(),
                    Content: choice.Content,
                    IsCorrect: choice.IsCorrect,
                    OrderIndex: choice.OrderIndex > 0 ? choice.OrderIndex : index + 1,
                    OptionId: choice.OptionId)).ToList(),
                FigureSource: figure?.FigureSource,
                VisualRole: figure?.VisualRole,
                HasFigure: figure?.HasFigure ?? false,
                Grade: ClassGradeLevels.TryParse(job.GradeId, out var gradeLevel) ? (int)gradeLevel : null,
                ChapterName: Clean(input.ChapterName),
                LessonName: Clean(input.LessonName),
                CognitiveLevel: Clean(input.CognitiveLevel),
                KnowledgeName: Clean(input.KnowledgeName)),
            ImageKeys: imageKeys,
            PreviewKey: job.PreviewKey ?? ExamImportStorageKeyHelper.BuildPreviewKey(job.JobId),
            PageNumber: original.PageNumber,
            Bucket: bucket);
    }

    private static string? Clean(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim()[..Math.Min(value.Trim().Length, 300)];
}
