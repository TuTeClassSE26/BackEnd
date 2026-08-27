using System.Text.Json;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.ExamImports.Models;
using TuteClass.Domain.Entities.ExamImports;

namespace TuteClass.Application.Services.ExamImports;

/// <summary>
/// Shared helper for loading AI result.json from object storage and merging
/// parsed questions with teacher DB corrections.
/// Used by both ExamImportReviewService and ExamPublishService to eliminate duplication.
/// </summary>
public static class ExamImportResultLoader
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    /// <summary>
    /// Downloads and deserializes the AI result.json from object storage.
    /// Handles null streams, malformed JSON, and download failures uniformly.
    /// </summary>
    public static async Task<ExamImportParsedResult> LoadAndParseResultAsync(
        ExamImportJob job,
        IObjectStorageService objectStorageService,
        string fallbackBucket,
        ILogger logger,
        CancellationToken cancellationToken = default)
    {
        var bucket = job.ResultBucket ?? fallbackBucket;
        var key = job.ResultKey;

        if (string.IsNullOrWhiteSpace(bucket) || string.IsNullOrWhiteSpace(key))
        {
            throw new NotFoundException("Chưa có kết quả xử lý đề thi từ AI.");
        }

        Stream? stream;
        try
        {
            stream = await objectStorageService.DownloadAsync(bucket, key, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex,
                "Failed to download result.json from S3 for JobId={JobId}, Bucket={Bucket}, Key={Key}",
                job.JobId, bucket, key);
            throw new ServiceUnavailableException("Không thể tải kết quả phân tích đề thi từ hệ thống lưu trữ.");
        }

        if (stream is null)
        {
            throw new NotFoundException(
                "Tệp kết quả phân tích đề thi không tồn tại trong hệ thống lưu trữ.");
        }

        await using (stream)
        {
            try
            {
                var result = await JsonSerializer.DeserializeAsync<ExamImportParsedResult>(
                    stream,
                    JsonOptions,
                    cancellationToken);

                if (result is null)
                {
                    throw new BadRequestException(
                        "Dữ liệu kết quả phân tích đề thi rỗng.",
                        "EMPTY_IMPORT_RESULT");
                }

                if (result.DocumentId is { } documentId && documentId != job.DocumentId)
                {
                    logger.LogError(
                        "Exam import artifact document mismatch for JobId={JobId}: ExpectedDocumentId={ExpectedDocumentId}, ArtifactDocumentId={ArtifactDocumentId}",
                        job.JobId,
                        job.DocumentId,
                        documentId);
                    throw new BadRequestException(
                        "Kết quả phân tích không thuộc tài liệu của tiến trình này.",
                        "IMPORT_RESULT_DOCUMENT_MISMATCH");
                }

                return result;
            }
            catch (JsonException ex)
            {
                logger.LogError(ex,
                    "Failed to deserialize result.json for JobId={JobId}, Bucket={Bucket}, Key={Key}",
                    job.JobId, bucket, key);
                throw new BadRequestException(
                    "Dữ liệu kết quả phân tích đề thi không đúng định dạng.",
                    "MALFORMED_IMPORT_RESULT");
            }
        }
    }

    /// <summary>
    /// Merges AI-parsed questions with teacher DB corrections.
    /// Corrections override: content, questionType, score, orderIndex, explanation, and choices.
    /// AI original is preserved for any field not corrected.
    /// </summary>
    public static List<ExamImportReviewQuestionDto> MergeQuestionsWithCorrections(
        Guid jobId,
        IReadOnlyList<ExamImportParsedQuestion> parsedQuestions,
        IReadOnlyList<ExamImportQuestionCorrection> corrections,
        ILogger? logger = null,
        IReadOnlyList<ExamImportReviewIssue>? resultIssues = null)
    {
        var correctionList = corrections ?? [];
        if (correctionList.GroupBy(c => c.QuestionId).Any(group => group.Count() > 1))
        {
            throw new BadRequestException(
                "Dữ liệu hiệu chỉnh câu hỏi bị trùng lặp.",
                "DUPLICATE_CORRECTION");
        }

        var correctionMap = correctionList.ToDictionary(c => c.QuestionId);
        var questions = parsedQuestions ?? [];
        var result = new List<ExamImportReviewQuestionDto>();
        var questionIds = new HashSet<Guid>();

        for (var i = 0; i < questions.Count; i++)
        {
            var pq = questions[i];
            var qId = pq.QuestionId is { } parsedQuestionId && parsedQuestionId != Guid.Empty
                ? parsedQuestionId
                : CreateDeterministicId(jobId, "question", i);

            if (!questionIds.Add(qId))
            {
                throw new BadRequestException(
                    "Kết quả phân tích có mã câu hỏi bị trùng lặp.",
                    "DUPLICATE_QUESTION_ID");
            }

            var orderIndex = pq.ResolvedOrderIndex > 0 ? pq.ResolvedOrderIndex : i + 1;
            var issues = ResolveQuestionIssues(pq, resultIssues)
                .Select(ToReviewIssueDto)
                .ToList();

            if (correctionMap.TryGetValue(qId, out var corr))
            {
                List<ExamImportReviewChoiceDto> corrChoices;
                try
                {
                    corrChoices = JsonSerializer.Deserialize<List<ExamImportReviewChoiceDto>>(
                        corr.ChoicesJson, JsonOptions) ?? [];
                }
                catch (JsonException ex)
                {
                    logger?.LogError(ex,
                        "Malformed ChoicesJson for CorrectionId={CorrectionId}, JobId={JobId}, QuestionId={QuestionId}.",
                        corr.CorrectionId, corr.JobId, corr.QuestionId);
                    throw new BadRequestException(
                        "Dữ liệu hiệu chỉnh phương án không hợp lệ.",
                        "MALFORMED_CORRECTION_DATA");
                }

                result.Add(new ExamImportReviewQuestionDto(
                    QuestionId: qId,
                    OrderIndex: corr.OrderIndex > 0 ? corr.OrderIndex : orderIndex,
                    QuestionType: corr.QuestionType,
                    Content: corr.Content,
                    Score: corr.Score,
                    Explanation: corr.Explanation ?? pq.Explanation,
                    Choices: corrChoices,
                    ReviewIssues: issues));
            }
            else
            {
                var choices = pq.ResolvedChoices.Select((c, cIdx) => new ExamImportReviewChoiceDto(
                    OptionId: c.OptionId is { } parsedOptionId && parsedOptionId != Guid.Empty
                        ? parsedOptionId
                        : CreateDeterministicId(qId, "choice", cIdx),
                    Content: c.Content ?? string.Empty,
                    IsCorrect: IsCorrectChoice(pq.Answer, c),
                    OrderIndex: c.OrderIndex > 0 ? c.OrderIndex : cIdx + 1)).ToList();

                if (choices.GroupBy(choice => choice.OptionId).Any(group => group.Count() > 1))
                {
                    throw new BadRequestException(
                        $"Câu hỏi thứ {orderIndex} có mã phương án bị trùng lặp.",
                        "DUPLICATE_CHOICE_ID");
                }

                result.Add(new ExamImportReviewQuestionDto(
                    QuestionId: qId,
                    OrderIndex: orderIndex,
                    QuestionType: string.IsNullOrWhiteSpace(pq.QuestionType)
                        ? choices.Count > 0 ? "MCQ" : "ESSAY"
                        : pq.QuestionType.Trim().ToUpperInvariant(),
                    Content: pq.ResolvedContent,
                    Score: pq.Score ?? 1.0m,
                    Explanation: pq.Explanation,
                    Choices: choices,
                    ReviewIssues: issues));
            }
        }

        var orphanedCorrection = correctionList.FirstOrDefault(c => !questionIds.Contains(c.QuestionId));
        if (orphanedCorrection is not null)
        {
            logger?.LogError(
                "Correction {CorrectionId} references missing question {QuestionId} for JobId={JobId}.",
                orphanedCorrection.CorrectionId,
                orphanedCorrection.QuestionId,
                jobId);
            throw new BadRequestException(
                "Dữ liệu hiệu chỉnh tham chiếu câu hỏi không tồn tại.",
                "CORRECTION_QUESTION_NOT_FOUND");
        }

        return result.OrderBy(q => q.OrderIndex).ToList();
    }

    public static void ValidateQuestionsForPublication(
        IReadOnlyList<ExamImportReviewQuestionDto> questions)
    {
        if (questions.Count == 0)
        {
            throw new BadRequestException("Đề thi không có câu hỏi nào để xác nhận.", "NO_QUESTIONS");
        }

        if (questions.GroupBy(question => question.OrderIndex).Any(group => group.Count() > 1))
        {
            throw new BadRequestException("Thứ tự câu hỏi bị trùng lặp.", "DUPLICATE_QUESTION_ORDER");
        }

        decimal totalScore = 0;
        foreach (var question in questions)
        {
            if (question.OrderIndex <= 0 || string.IsNullOrWhiteSpace(question.Content))
            {
                throw new BadRequestException(
                    $"Câu hỏi thứ {question.OrderIndex} không hợp lệ.",
                    "INVALID_QUESTION");
            }

            if (!string.Equals(question.QuestionType, "MCQ", StringComparison.Ordinal))
            {
                throw new BadRequestException(
                    $"Câu hỏi thứ {question.OrderIndex} có loại chưa được hỗ trợ chấm tự động.",
                    "UNSUPPORTED_QUESTION_TYPE");
            }

            if (question.Score is <= 0 or > 999.99m)
            {
                throw new BadRequestException(
                    $"Điểm của câu hỏi thứ {question.OrderIndex} không hợp lệ.",
                    "INVALID_QUESTION_SCORE");
            }

            if (question.Choices.Count < 2 || question.Choices.Any(choice => string.IsNullOrWhiteSpace(choice.Content)))
            {
                throw new BadRequestException(
                    $"Câu hỏi thứ {question.OrderIndex} phải có ít nhất 2 phương án hợp lệ.",
                    "INVALID_CHOICES");
            }

            if (question.Choices.GroupBy(choice => choice.OptionId).Any(group => group.Count() > 1) ||
                question.Choices.GroupBy(choice => choice.OrderIndex).Any(group => group.Count() > 1) ||
                question.Choices.Any(choice => choice.OrderIndex <= 0))
            {
                throw new BadRequestException(
                    $"Phương án của câu hỏi thứ {question.OrderIndex} có mã hoặc thứ tự không hợp lệ.",
                    "INVALID_CHOICE_ID_OR_ORDER");
            }

            if (question.Choices.Count(choice => choice.IsCorrect) != 1)
            {
                throw new BadRequestException(
                    $"Câu hỏi thứ {question.OrderIndex} phải có đúng một đáp án đúng.",
                    "INVALID_CORRECT_ANSWER_COUNT");
            }

            totalScore += question.Score;
        }

        if (totalScore > 999.99m)
        {
            throw new BadRequestException("Tổng điểm đề thi vượt quá giới hạn cho phép.", "INVALID_TOTAL_SCORE");
        }
    }

    private static Guid CreateDeterministicId(Guid namespaceId, string scope, int index)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes($"{namespaceId:N}:{scope}:{index}"));
        return new Guid(bytes.AsSpan(0, 16));
    }

    public static ExamImportReviewIssueDto ToReviewIssueDto(ExamImportReviewIssue issue) => new(
        issue.ResolvedCode,
        issue.ResolvedMessage,
        issue.ResolvedSeverity,
        issue.ResolvedField);

    private static IReadOnlyList<ExamImportReviewIssue> ResolveQuestionIssues(
        ExamImportParsedQuestion question,
        IReadOnlyList<ExamImportReviewIssue>? resultIssues)
    {
        var questionIssues = question.ReviewIssues ?? [];
        if (resultIssues is null || resultIssues.Count == 0)
        {
            return questionIssues;
        }

        var sourceBlockIds = new HashSet<Guid>(question.ResolvedSourceBlockIds);
        foreach (var choice in question.ResolvedChoices)
        {
            sourceBlockIds.UnionWith(choice.SourceBlockIds ?? []);
        }

        if (sourceBlockIds.Count == 0)
        {
            return questionIssues;
        }

        return questionIssues
            .Concat(resultIssues.Where(issue =>
                issue.BlockId is { } blockId && sourceBlockIds.Contains(blockId)))
            .DistinctBy(issue => issue.IssueId?.ToString("N") ??
                $"{issue.ResolvedCode}|{issue.BlockId}|{issue.PageNumber}|{issue.ResolvedMessage}")
            .ToList();
    }

    private static bool IsCorrectChoice(string? answer, ExamImportParsedChoice choice)
    {
        if (choice.IsCorrect)
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(answer) || string.IsNullOrWhiteSpace(choice.Label))
        {
            return false;
        }

        return string.Equals(
            NormalizeAnswerLabel(answer),
            NormalizeAnswerLabel(choice.Label),
            StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeAnswerLabel(string value) =>
        value.Trim().TrimEnd('.', ')', ':');
}
