using System.Text.Json;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Assignments;

/// <summary>
/// "Từ ngân hàng đề": a draft made from a bank assignment. It is an import job already in review (source
/// <see cref="ExamImportSource.Bank"/>) whose result file holds a copy of the questions, so the teacher edits it in the same
/// editor as an imported or AI-generated exam and publishes it with the same settings. Nothing is sent to students until then.
/// </summary>
public sealed partial class AssignmentService
{
    public async Task<BankDraftDto> CreateBankDraftAsync(
        Guid assignmentId, CreateBankDraftInput input, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        var teacher = await TeacherAuthorizationHelper.RequireTeacherAsync(currentUser, userRepository, logger, cancellationToken);
        var source = await RequireBankSourceAsync(assignmentId, teacher.TeacherId, cancellationToken);
        if (!IsBankVisible(source))
            throw new ConflictException("Bài tập này không còn trong kho.", "ASSIGNMENT_NOT_IN_BANK");
        if (input.SessionId == Guid.Empty)
            throw new BadRequestException("Chọn buổi học để giao bài.", "INVALID_SESSION");
        var title = string.IsNullOrWhiteSpace(input.Title) ? source.Title : input.Title.Trim();
        if (title.Length > 255)
            throw new BadRequestException("Tên bài tập tối đa 255 ký tự.", "INVALID_TITLE");

        var session = await RequireReuseSessionAsync(source, input.SessionId, teacher.TeacherId, cancellationToken);
        var questions = source.Questions.Where(q => !q.IsDeleted).OrderBy(q => q.OrderIndex).ToList();
        if (questions.Count == 0)
            throw new BadRequestException("Bài tập này không có câu hỏi.", "ASSIGNMENT_EMPTY");

        var sourceJob = await examImportJobRepository.GetByAssignmentIdAsync(FigureSourceId(source), cancellationToken);
        var jobId = Guid.NewGuid();
        var bucket = storageOptions.Value.BucketName;
        if (string.IsNullOrWhiteSpace(bucket))
            throw new ServiceUnavailableException("Hệ thống lưu trữ tệp chưa được cấu hình.");

        var result = BuildBankDraftResult(title, source, questions);
        var resultKey = ExamImportStorageKeyHelper.BuildResultKey(jobId);
        var copiedKeys = new List<string>();
        try
        {
            await CopyBankFiguresAsync(sourceJob, bucket, jobId, questions, copiedKeys, cancellationToken);
            await using var stream = new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(result));
            await objectStorageService.UploadAsync(stream, bucket, resultKey, "application/json", cancellationToken);
            copiedKeys.Add(resultKey);

            var job = new ExamImportJob
            {
                JobId = jobId,
                DocumentId = Guid.NewGuid(),
                TeacherId = teacher.TeacherId,
                ExamName = title,
                SubjectId = session.Class!.SubjectId,
                GradeId = session.Class.GradeLevel,
                SessionId = session.SessionId,
                TextbookSeriesId = sourceJob?.TextbookSeriesId,
                OriginalFileName = "bank",
                Source = ExamImportSource.Bank,
                CreatedByUserId = currentUser.UserId,
            };
            job.MarkAsProcessing();
            job.MarkAsReviewRequired(resultBucket: bucket, resultKey: resultKey);
            await examImportJobRepository.AddAsync(job, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch
        {
            foreach (var key in copiedKeys)
            {
                try { await objectStorageService.DeleteAsync(bucket, key, CancellationToken.None); }
                catch (Exception ex) { logger.LogWarning(ex, "Could not remove bank draft object {Key}", key); }
            }

            throw;
        }

        logger.LogInformation(
            "Bank draft: SourceAssignmentId={SourceId} -> JobId={JobId}, SessionId={SessionId}, TeacherId={TeacherId}",
            source.AssignmentId, jobId, session.SessionId, teacher.TeacherId);
        return new BankDraftDto(jobId, session.ClassId, session.SessionId, session.Class!.SubjectId, session.Class.GradeLevel, title, questions.Count,
            questions.Count(q => q.PublishedVisualOperationId is not null));
    }

    /// <summary>The question list of the draft, in the shape the import editor reads (new ids: it is a separate assignment).</summary>
    private static ExamImportParsedResult BuildBankDraftResult(string title, Assignment source, IReadOnlyList<AssignmentQuestion> questions)
    {
        var parsed = questions.Select((q, index) =>
        {
            var isTrueFalse = string.Equals(q.QuestionType, "TRUE_FALSE", StringComparison.OrdinalIgnoreCase);
            var choices = AssignmentQuestionTypes.StoresOptions(q.QuestionType)
                ? q.Options.Where(o => !o.IsDeleted).OrderBy(o => o.OrderIndex)
                    .Select((o, i) => new ExamImportParsedChoice(
                        Guid.NewGuid(), o.Content, o.IsCorrect, i + 1,
                        isTrueFalse ? ((char)('a' + i)).ToString() : ((char)('A' + i)).ToString()))
                    .ToList()
                : [];
            return new ExamImportParsedQuestion(
                QuestionId: Guid.NewGuid(),
                OrderIndex: index + 1,
                QuestionType: q.QuestionType,
                Content: q.Content,
                Score: q.Score,
                Explanation: null,
                Choices: choices,
                Options: null,
                ReviewIssues: [],
                Rubric: q.Rubric,
                CurriculumNodeId: q.CurriculumNodeId,
                CognitiveLevel: q.CognitiveLevel?.ToString(),
                TagSource: q.TagSource?.ToString(),
                TagConfidence: q.TagConfidence,
                TagConfirmed: q.TagConfirmed);
        }).ToList();

        return new ExamImportParsedResult(
            ExamName: title, Subject: null, Grade: null, DurationMinutes: source.DurationMinutes,
            TotalScore: source.TotalScore, Questions: parsed, ReviewIssues: []);
    }

    /// <summary>Figures are stored per import job: copy the ones the questions point at into the draft's own folder.</summary>
    private async Task CopyBankFiguresAsync(
        ExamImportJob? sourceJob, string bucket, Guid newJobId, IEnumerable<AssignmentQuestion> questions,
        List<string> copiedKeys, CancellationToken cancellationToken)
    {
        if (sourceJob is null)
            return;
        var sourceBucket = sourceJob.ResultBucket ?? bucket;
        var filenames = questions
            .SelectMany(q => ExamImportResultLoader.ExtractMarkdownImageFilenames(q.Content)
                .Concat(ExamImportResultLoader.ExtractMarkdownDocumentFilenames(q.Content))
                .Concat(ExamImportResultLoader.ExtractHtmlAssetFilenames(q.Content)))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        foreach (var filename in filenames)
        {
            foreach (var sourceKey in new[]
                     {
                         ExamImportStorageKeyHelper.BuildFigureKey(sourceJob.JobId, filename),
                         ExamImportStorageKeyHelper.BuildCropKey(sourceJob.JobId, filename)
                     })
            {
                await using var content = await objectStorageService.DownloadAsync(sourceBucket, sourceKey, cancellationToken);
                if (content is null)
                    continue;
                var targetKey = ExamImportStorageKeyHelper.BuildFigureKey(newJobId, filename);
                await objectStorageService.UploadAsync(content, bucket, targetKey, ContentTypeOf(filename), cancellationToken);
                copiedKeys.Add(targetKey);
                break;
            }
        }
    }

    private static string ContentTypeOf(string filename) => Path.GetExtension(filename).ToLowerInvariant() switch
    {
        ".png" => "image/png",
        ".jpg" or ".jpeg" => "image/jpeg",
        ".gif" => "image/gif",
        ".webp" => "image/webp",
        ".svg" => "image/svg+xml",
        ".pdf" => "application/pdf",
        _ => "application/octet-stream"
    };
}
