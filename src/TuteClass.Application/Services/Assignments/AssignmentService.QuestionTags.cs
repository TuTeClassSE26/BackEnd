using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.Services.Assignments.Models.AiContracts;
using TuteClass.Application.Services.Curriculum.Models;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Assignments;

public sealed partial class AssignmentService
{
    private const int TagStemLimit = 1500;

    private async Task<string?> TryBuildTaggedResultJsonAsync(
        ExamImportCompletedEvent evt,
        CancellationToken cancellationToken)
    {
        if (questionTagger is null || curriculumCatalog is null)
        {
            return null;
        }

        var job = await examImportJobRepository.GetByIdAsync(evt.JobId, asNoTracking: true, cancellationToken);
        if (job is null || job.TextbookSeriesId is not Guid seriesId || seriesId == Guid.Empty)
        {
            return null;
        }

        var bucket = string.IsNullOrWhiteSpace(evt.Result.Bucket)
            ? storageOptions.Value.BucketName
            : evt.Result.Bucket;
        if (string.IsNullOrWhiteSpace(bucket) || string.IsNullOrWhiteSpace(evt.Result.Key))
        {
            return null;
        }

        CurriculumTreeDto tree;
        try
        {
            tree = await curriculumCatalog.GetTreeAsync(job.SubjectId, job.GradeId, seriesId, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not load the curriculum catalog to tag JobId={JobId}.", evt.JobId);
            return null;
        }

        var catalog = FlattenTagCatalog(tree);
        if (catalog.Count == 0)
        {
            return null;
        }

        ExamImportParsedResult? parsed;
        try
        {
            await using var stream = await objectStorageService.DownloadAsync(bucket, evt.Result.Key, cancellationToken);
            if (stream is null)
            {
                return null;
            }

            parsed = await JsonSerializer.DeserializeAsync<ExamImportParsedResult>(stream, JsonOptions, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not read the extracted exam before tagging JobId={JobId}.", evt.JobId);
            return null;
        }

        var questions = parsed?.Questions ?? [];
        var stems = questions
            .Where(question => question.QuestionId is Guid id && id != Guid.Empty)
            .Select(question => new QuestionTagStem(question.QuestionId!.Value, TrimStem(question.ResolvedContent)))
            .ToList();
        if (stems.Count == 0)
        {
            return null;
        }

        QuestionTaggingResult tagged;
        try
        {
            // Follow-up of an import the teacher already paid to start: charge the usage, never block it.
            using var usage = TuteClass.Application.Services.AiCredits.AiUsageScope.Begin();
            tagged = await questionTagger.TagAsync(new QuestionTaggingRequest(catalog, stems), cancellationToken);
            await ChargeCapturedAiUsageAsync(job.TeacherId, TuteClass.Application.Services.AiCredits.AiFeatures.ExamImport, usage);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Question tagging failed for JobId={JobId}.", evt.JobId);
            return null;
        }

        var validIds = catalog.Select(item => item.KnowledgeNodeId).ToHashSet();
        var stamped = QuestionTagApplicator.Apply(questions, tagged.Tags, validIds);
        return JsonSerializer.Serialize(parsed! with { Questions = stamped }, new JsonSerializerOptions(JsonSerializerDefaults.Web));
    }

    private async Task SaveTaggedResultOrWarnAsync(
        ExamImportJob job,
        string? taggedJson,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(taggedJson))
        {
            job.TaggingWarning = QuestionTagPlan.TaggingFailedMessage;
            return;
        }

        var bucket = job.ResultBucket ?? storageOptions.Value.BucketName;
        if (string.IsNullOrWhiteSpace(bucket) || string.IsNullOrWhiteSpace(job.ResultKey))
        {
            job.TaggingWarning = QuestionTagPlan.TaggingFailedMessage;
            return;
        }

        try
        {
            await using var stream = new MemoryStream(Encoding.UTF8.GetBytes(taggedJson));
            await objectStorageService.UploadAsync(stream, bucket, job.ResultKey, "application/json", cancellationToken);
            job.TaggingWarning = null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not store tagged exam result for JobId={JobId}.", job.JobId);
            job.TaggingWarning = QuestionTagPlan.TaggingFailedMessage;
        }
    }

    private async Task<List<ExamImportReviewQuestionDto>> AttachTagNamesAsync(
        ExamImportJob job,
        List<ExamImportReviewQuestionDto> questions,
        CancellationToken cancellationToken)
    {
        if (curriculumCatalog is null || job.TextbookSeriesId is not Guid seriesId || seriesId == Guid.Empty)
        {
            return questions;
        }

        CurriculumTreeDto tree;
        try
        {
            tree = await curriculumCatalog.GetTreeAsync(job.SubjectId, job.GradeId, seriesId, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "Could not load tag names for JobId={JobId}.", job.JobId);
            return questions;
        }

        var names = FlattenTagNames(tree);
        return questions.Select(question =>
        {
            if (question.CurriculumNodeId is not Guid nodeId || !names.TryGetValue(nodeId, out var tag))
            {
                return question;
            }

            return question with
            {
                ChapterNodeId = tag.ChapterNodeId,
                ChapterName = tag.ChapterName,
                LessonNodeId = tag.LessonNodeId,
                LessonName = tag.LessonName,
                KnowledgeName = tag.KnowledgeName
            };
        }).ToList();
    }

    private async Task<(Guid? NodeId, CognitiveLevel? Level, QuestionTagSource? Source, decimal? Confidence, bool Confirmed)> ResolveEditedTagsAsync(
        ExamImportJob job,
        UpdateExamImportQuestionInput input,
        ExamImportReviewQuestionDto original,
        CancellationToken cancellationToken)
    {
        if (!input.UpdateTags)
        {
            return KeepTags(original);
        }

        if (input.CurriculumNodeId is not Guid nodeId || nodeId == Guid.Empty)
        {
            return (null, null, null, null, false);
        }

        if (!QuestionTagPlan.TryParseLevel(input.CognitiveLevel, out var level))
        {
            throw new BadRequestException("Mức độ tư duy không hợp lệ.", "INVALID_COGNITIVE_LEVEL");
        }

        var originalLevel = QuestionTagPlan.TryParseLevel(original.CognitiveLevel, out var keptLevel) ? keptLevel : (CognitiveLevel?)null;
        var unchanged = original.CurriculumNodeId == nodeId && originalLevel == level;
        var explicitConfirm = input.TagConfirmed && !original.TagConfirmed;
        if (unchanged && !explicitConfirm)
        {
            return KeepTags(original);
        }

        if (curriculumCatalog is null || job.TextbookSeriesId is not Guid seriesId || seriesId == Guid.Empty)
        {
            throw new BadRequestException("Đề này chưa có bộ sách để gắn kiến thức.", "INVALID_TEXTBOOK_SERIES");
        }

        await curriculumCatalog.ResolveKnowledgeAsync(
            job.SubjectId,
            job.GradeId,
            seriesId,
            [nodeId],
            cancellationToken);

        return (nodeId, level, QuestionTagSource.Teacher, null, true);
    }

    private static (Guid? NodeId, CognitiveLevel? Level, QuestionTagSource? Source, decimal? Confidence, bool Confirmed) KeepTags(
        ExamImportReviewQuestionDto original) =>
        (
            original.CurriculumNodeId,
            QuestionTagPlan.TryParseLevel(original.CognitiveLevel, out var kept) ? kept : null,
            Enum.TryParse<QuestionTagSource>(original.TagSource, out var source) && Enum.IsDefined(source) ? source : null,
            original.TagConfidence,
            original.TagConfirmed);

    private static List<QuestionTagCatalogItem> FlattenTagCatalog(CurriculumTreeDto tree)
    {
        var items = new List<QuestionTagCatalogItem>();
        foreach (var chapter in tree.Chapters)
        {
            foreach (var lesson in chapter.Lessons)
            {
                foreach (var knowledge in lesson.Knowledge)
                {
                    items.Add(new QuestionTagCatalogItem(
                        knowledge.NodeId,
                        chapter.Name,
                        lesson.Name,
                        knowledge.Name,
                        knowledge.Requirement));
                }
            }
        }

        return items;
    }

    private static Dictionary<Guid, TagName> FlattenTagNames(CurriculumTreeDto tree)
    {
        var names = new Dictionary<Guid, TagName>();
        foreach (var chapter in tree.Chapters)
        {
            foreach (var lesson in chapter.Lessons)
            {
                foreach (var knowledge in lesson.Knowledge)
                {
                    names[knowledge.NodeId] = new TagName(
                        chapter.NodeId,
                        chapter.Name,
                        lesson.NodeId,
                        lesson.Name,
                        knowledge.Name);
                }
            }
        }

        return names;
    }

    private static string TrimStem(string? stem)
    {
        var text = stem?.Trim() ?? string.Empty;
        return text.Length <= TagStemLimit ? text : text[..TagStemLimit];
    }

    private readonly record struct TagName(
        Guid ChapterNodeId,
        string ChapterName,
        Guid LessonNodeId,
        string LessonName,
        string KnowledgeName);
}
