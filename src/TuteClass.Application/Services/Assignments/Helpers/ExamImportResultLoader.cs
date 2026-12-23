using System.Text.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.Services.Assignments.Validators;

namespace TuteClass.Application.Services.Assignments.Helpers;

/// <summary>
/// Shared helper for loading AI result.json from object storage and merging
/// parsed questions with teacher DB corrections.
/// Used by both ExamImportReviewService and AssignmentService publish flow to eliminate duplication.
/// </summary>
public static class ExamImportResultLoader
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private static readonly Regex ChoiceLabelPrefixRegex = new(
        @"^([A-D])[\.\)]\s*",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    private static readonly Regex MarkdownImage = new(
        @"!\[[^\]]*]\((?:<)?([^)\s>]+)(?:>)?(?:\s+['""][^'""]*['""])?\)",
        RegexOptions.Compiled);

    private static readonly Regex HtmlAsset = new(
        @"<(?:img|a)\b[^>]*?(?:src|href)\s*=\s*[""']([^""']+)[""']",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly Regex MarkdownDocumentLink = new(
        @"(?<!!)\[([^\]]*)]\((?:<)?([^)\s>]+\.(?:pdf|docx))(?:>)?(?:\s+['""][^'""]*['""])?\)",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    private static readonly HashSet<string> ImageExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png",
        ".jpg",
        ".jpeg",
        ".webp",
        ".gif"
    };

    private static readonly HashSet<string> DocumentExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".pdf",
        ".docx"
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
        IReadOnlyList<ExamImportReviewIssue>? resultIssues = null,
        IReadOnlyList<ExamImportParsedBlock>? blocks = null)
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
            var sequence = pq.Sequence is > 0 ? pq.Sequence.Value : orderIndex;
            var issues = ResolveQuestionIssues(pq, resultIssues)
                .Select(ToReviewIssueDto)
                .ToList();
            var aiMetadata = MapAiQuestionMetadata(pq);
            var pageNumber = ResolvePageNumber(aiMetadata.SourceBlockIds, blocks);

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

                corrChoices = NormalizeChoiceLabels(corrChoices);

                result.Add(new ExamImportReviewQuestionDto(
                    QuestionId: qId,
                    OrderIndex: corr.OrderIndex > 0 ? corr.OrderIndex : orderIndex,
                    QuestionType: corr.QuestionType,
                    Content: corr.Content,
                    Score: corr.Score,
                    Explanation: corr.Explanation ?? pq.Explanation,
                    Choices: corrChoices,
                    ReviewIssues: issues,
                    Sequence: corr.OrderIndex > 0 ? corr.OrderIndex : sequence,
                    ContentFormat: aiMetadata.ContentFormat,
                    ImageKey: aiMetadata.ImageKey,
                    ImageUrl: null,
                    SourceBlockIds: aiMetadata.SourceBlockIds,
                    PageNumber: pageNumber,
                    Rubric: corr.Rubric ?? pq.Rubric,
                    CurriculumNodeId: MergedNode(corr, pq),
                    CognitiveLevel: MergedLevel(corr, pq),
                    TagSource: MergedSource(corr, pq),
                    TagConfidence: MergedConfidence(corr, pq),
                    TagConfirmed: MergedConfirmed(corr, pq)));
            }
            else
            {
                var choices = pq.ResolvedChoices
                    .Select((c, cIdx) => MapParsedChoice(pq, c, cIdx, qId))
                    .ToList();

                if (choices.GroupBy(choice => choice.OptionId).Any(group => group.Count() > 1))
                {
                    throw new BadRequestException(
                        $"Câu hỏi thứ {orderIndex} có mã phương án bị trùng lặp.",
                        "DUPLICATE_CHOICE_ID");
                }

                result.Add(new ExamImportReviewQuestionDto(
                    QuestionId: qId,
                    OrderIndex: orderIndex,
                    QuestionType: NormalizeQuestionType(pq.QuestionType, choices.Count),
                    Content: pq.ResolvedContent,
                    Score: pq.Score ?? 1.0m,
                    Explanation: pq.Explanation,
                    Choices: choices,
                    ReviewIssues: issues,
                    Sequence: sequence,
                    ContentFormat: aiMetadata.ContentFormat,
                    ImageKey: aiMetadata.ImageKey,
                    ImageUrl: null,
                    SourceBlockIds: aiMetadata.SourceBlockIds,
                    PageNumber: pageNumber,
                    Rubric: pq.Rubric,
                    CurriculumNodeId: pq.CurriculumNodeId,
                    CognitiveLevel: pq.CognitiveLevel,
                    TagSource: pq.TagSource,
                    TagConfidence: pq.TagConfidence,
                    TagConfirmed: pq.TagConfirmed));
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

    private static bool CorrectionHasTags(ExamImportQuestionCorrection correction) =>
        correction.CurriculumNodeId is not null
        || correction.CognitiveLevel is not null
        || correction.TagSource is not null
        || correction.TagConfirmed;

    private static Guid? MergedNode(ExamImportQuestionCorrection correction, ExamImportParsedQuestion parsed) =>
        CorrectionHasTags(correction) ? correction.CurriculumNodeId : parsed.CurriculumNodeId;

    private static string? MergedLevel(ExamImportQuestionCorrection correction, ExamImportParsedQuestion parsed) =>
        CorrectionHasTags(correction) ? correction.CognitiveLevel?.ToString() : parsed.CognitiveLevel;

    private static string? MergedSource(ExamImportQuestionCorrection correction, ExamImportParsedQuestion parsed) =>
        CorrectionHasTags(correction) ? correction.TagSource?.ToString() : parsed.TagSource;

    private static decimal? MergedConfidence(ExamImportQuestionCorrection correction, ExamImportParsedQuestion parsed) =>
        CorrectionHasTags(correction) ? correction.TagConfidence : parsed.TagConfidence;

    private static bool MergedConfirmed(ExamImportQuestionCorrection correction, ExamImportParsedQuestion parsed) =>
        CorrectionHasTags(correction) ? correction.TagConfirmed : parsed.TagConfirmed;

    public static async Task<List<ExamImportReviewQuestionDto>> EnrichQuestionImageUrlsAsync(
        Guid jobId,
        string bucket,
        IObjectStorageService objectStorageService,
        List<ExamImportReviewQuestionDto> questions,
        TimeSpan expiry,
        ILogger? logger = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(bucket) || questions.Count == 0)
        {
            return questions;
        }

        var enriched = new List<ExamImportReviewQuestionDto>(questions.Count);
        foreach (var question in questions)
        {
            if (string.IsNullOrWhiteSpace(question.ImageKey))
            {
                enriched.Add(question);
                continue;
            }

            string? imageUrl = null;
            try
            {
                var figureKey = ExamImportStorageKeyHelper.BuildFigureKey(jobId, question.ImageKey);
                imageUrl = await objectStorageService.GetPresignedUrlAsync(
                    bucket,
                    figureKey,
                    expiry,
                    cancellationToken);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger?.LogWarning(
                    ex,
                    "Could not presign figure for JobId={JobId}, ImageKey={ImageKey}",
                    jobId,
                    question.ImageKey);
            }

            enriched.Add(question with { ImageUrl = imageUrl });
        }

        return enriched;
    }

    public static IReadOnlyList<string> CollectReviewImageFilenames(
        IEnumerable<ExamImportReviewQuestionDto> questions)
    {
        var names = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        void TryAdd(string? filename)
        {
            if (string.IsNullOrWhiteSpace(filename) || !seen.Add(filename))
            {
                return;
            }

            names.Add(filename);
        }

        foreach (var question in questions)
        {
            TryAdd(NormalizeQuestionImageKey(question.ImageKey));
            foreach (var filename in ExtractMarkdownImageFilenames(question.Content))
            {
                TryAdd(filename);
            }

            foreach (var filename in ExtractMarkdownDocumentFilenames(question.Content))
            {
                TryAdd(filename);
            }

            foreach (var filename in ExtractHtmlAssetFilenames(question.Content))
            {
                TryAdd(filename);
            }

            foreach (var filename in ExtractMarkdownImageFilenames(question.Explanation))
            {
                TryAdd(filename);
            }

            foreach (var filename in ExtractMarkdownDocumentFilenames(question.Explanation))
            {
                TryAdd(filename);
            }

            foreach (var filename in ExtractHtmlAssetFilenames(question.Explanation))
            {
                TryAdd(filename);
            }

            foreach (var choice in question.Choices)
            {
                foreach (var filename in ExtractMarkdownImageFilenames(choice.Content))
                {
                    TryAdd(filename);
                }

                foreach (var filename in ExtractMarkdownDocumentFilenames(choice.Content))
                {
                    TryAdd(filename);
                }

                foreach (var filename in ExtractHtmlAssetFilenames(choice.Content))
                {
                    TryAdd(filename);
                }
            }
        }

        return names;
    }

    public static async Task<IReadOnlyDictionary<string, string>> PresignFigureUrlsAsync(
        Guid jobId,
        string bucket,
        IObjectStorageService objectStorageService,
        IEnumerable<ExamImportReviewQuestionDto> questions,
        TimeSpan expiry,
        ILogger? logger = null,
        CancellationToken cancellationToken = default)
    {
        var urls = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (string.IsNullOrWhiteSpace(bucket))
        {
            return urls;
        }

        foreach (var filename in CollectReviewImageFilenames(questions))
        {
            try
            {
                var figureKey = ExamImportStorageKeyHelper.BuildFigureKey(jobId, filename);
                if (await objectStorageService.ExistsAsync(bucket, figureKey, cancellationToken))
                {
                    urls[filename] = await objectStorageService.GetPresignedUrlAsync(
                        bucket, figureKey, expiry, cancellationToken);
                    continue;
                }

                var cropKey = ExamImportStorageKeyHelper.BuildCropKey(jobId, filename);
                if (await objectStorageService.ExistsAsync(bucket, cropKey, cancellationToken))
                {
                    urls[filename] = await objectStorageService.GetPresignedUrlAsync(
                        bucket, cropKey, expiry, cancellationToken);
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger?.LogWarning(
                    ex,
                    "Could not presign markdown figure for JobId={JobId}, Filename={Filename}",
                    jobId,
                    filename);
            }
        }

        AliasDocumentLinkTitles(questions, urls);
        return urls;
    }

    public static void AliasDocumentLinkTitles(
        IEnumerable<ExamImportReviewQuestionDto> questions,
        IDictionary<string, string> urls)
    {
        foreach (var text in questions.SelectMany(QuestionTexts))
        {
            if (string.IsNullOrWhiteSpace(text))
            {
                continue;
            }

            foreach (Match match in MarkdownDocumentLink.Matches(text))
            {
                var title = NormalizeDocumentKey(match.Groups[1].Value);
                var href = NormalizeDocumentKey(match.Groups[2].Value);
                if (title is null || href is null || string.Equals(title, href, StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (urls.TryGetValue(href, out var url) && !urls.ContainsKey(title))
                {
                    urls[title] = url;
                }
            }
        }
    }

    private static IEnumerable<string?> QuestionTexts(ExamImportReviewQuestionDto question)
    {
        yield return question.Content;
        yield return question.Explanation;
        foreach (var choice in question.Choices)
        {
            yield return choice.Content;
        }
    }

    public static void ValidateQuestionsForPublication(
        IReadOnlyList<ExamImportReviewQuestionDto> questions)
    {
        if (questions.Count == 0)
        {
            throw new BadRequestException("Đề thi không có câu hỏi nào để xác nhận.", "NO_QUESTIONS");
        }

        ExamImportScoreRules.EnsureQuestionCountWithinCapacity(questions.Count);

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

            if (string.Equals(question.QuestionType, "ESSAY", StringComparison.Ordinal))
            {
                if (question.Choices.Count > 0)
                {
                    throw new BadRequestException(
                        $"Câu hỏi tự luận thứ {question.OrderIndex} không được có phương án lựa chọn.",
                        "ESSAY_CHOICES_NOT_ALLOWED");
                }
            }
            else if (AssignmentQuestionTypes.IsTrueFalse(question.QuestionType))
            {
                if (question.Choices.Count < 1 || question.Choices.Any(choice => string.IsNullOrWhiteSpace(choice.Content)))
                {
                    throw new BadRequestException(
                        $"Câu đúng/sai thứ {question.OrderIndex} phải có ít nhất 1 mệnh đề hợp lệ.",
                        "INVALID_STATEMENTS");
                }
            }
            else if (string.Equals(question.QuestionType, "MCQ", StringComparison.Ordinal))
            {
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

                if (question.Choices.Count(choice => choice.IsCorrect) < 1)
                {
                    throw new BadRequestException(
                        $"Câu hỏi thứ {question.OrderIndex} phải có ít nhất một đáp án đúng.",
                        "INVALID_CORRECT_ANSWER_COUNT");
                }
            }
            else
            {
                throw new BadRequestException(
                    $"Câu hỏi thứ {question.OrderIndex} có loại chưa được hỗ trợ.",
                    "UNSUPPORTED_QUESTION_TYPE");
            }

            if (!ExamImportScoreRules.IsValidScoreIncrement(question.Score))
            {
                throw new BadRequestException(
                    $"Điểm của câu hỏi thứ {question.OrderIndex} phải lớn hơn 0, không vượt quá {ExamImportScoreRules.RequiredTotalScore:0.00} và là bội số của {ExamImportScoreRules.ScoreIncrement:0.00}.",
                    "INVALID_SCORE_INCREMENT");
            }

            totalScore += question.Score;
        }

        ExamImportScoreRules.EnsureTotalEqualsTen(totalScore);
    }

    /// <summary>
    /// Builds score-seed corrections from the AI snapshot so normalized scores are durable.
    /// </summary>
    public static IReadOnlyList<ExamImportQuestionCorrection> BuildNormalizedScoreCorrections(
        Guid jobId,
        Guid? createdByUserId,
        IReadOnlyList<ExamImportParsedQuestion> parsedQuestions)
    {
        var merged = MergeQuestionsWithCorrections(jobId, parsedQuestions, [], resultIssues: null);
        ExamImportScoreRules.EnsureQuestionCountWithinCapacity(merged.Count);

        var normalizedScores = ExamImportScoreRules.NormalizeScoresToTen(
            merged.Select(q => (q.QuestionId, q.OrderIndex, q.Score)).ToList());

        var now = DateTime.UtcNow;
        var corrections = new List<ExamImportQuestionCorrection>(merged.Count);
        for (var i = 0; i < merged.Count; i++)
        {
            var question = merged[i];
            corrections.Add(new ExamImportQuestionCorrection
            {
                CorrectionId = Guid.NewGuid(),
                JobId = jobId,
                QuestionId = question.QuestionId,
                Content = question.Content,
                QuestionType = question.QuestionType,
                Score = normalizedScores[i],
                OrderIndex = question.OrderIndex,
                ChoicesJson = JsonSerializer.Serialize(question.Choices, JsonOptions),
                Explanation = question.Explanation,
                Rubric = string.Equals(question.QuestionType, "ESSAY", StringComparison.OrdinalIgnoreCase)
                    ? EssayRubricScoreNormalizer.AlignToQuestionScore(question.Rubric, normalizedScores[i])
                    : question.Rubric,
                CreatedAt = now,
                CreatedByUserId = createdByUserId
            });
            QuestionTagFields.CopySuggestion(corrections[^1], question);
        }

        return corrections;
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

    private static ExamImportReviewChoiceDto MapParsedChoice(
        ExamImportParsedQuestion question,
        ExamImportParsedChoice choice,
        int choiceIndex,
        Guid questionId)
    {
        var orderIndex = choice.OrderIndex > 0 ? choice.OrderIndex : choiceIndex + 1;
        var label = ResolveChoiceLabel(choice, choiceIndex);
        return new ExamImportReviewChoiceDto(
            OptionId: choice.OptionId is { } parsedOptionId && parsedOptionId != Guid.Empty
                ? parsedOptionId
                : CreateDeterministicId(questionId, "choice", choiceIndex),
            Content: choice.Content ?? string.Empty,
            IsCorrect: IsCorrectChoice(question, choice),
            OrderIndex: orderIndex,
            Label: label);
    }

    private static int? ResolvePageNumber(
        IReadOnlyList<Guid>? sourceBlockIds,
        IReadOnlyList<ExamImportParsedBlock>? blocks)
    {
        if (sourceBlockIds is not { Count: > 0 } || blocks is not { Count: > 0 })
        {
            return null;
        }

        var pages = blocks
            .Where(block => sourceBlockIds.Contains(block.BlockId) && block.PageNumber > 0)
            .Select(block => block.PageNumber)
            .ToList();
        return pages.Count == 0 ? null : pages.Min();
    }

    private static (string ContentFormat, string? ImageKey, IReadOnlyList<Guid>? SourceBlockIds) MapAiQuestionMetadata(
        ExamImportParsedQuestion question)
    {
        var imageKey = NormalizeImageKey(question.Image)
            ?? NormalizeImageKey(FirstMarkdownImage(question.ResolvedContent));
        var sourceIds = question.SourceBlockIds is { Count: > 0 }
            ? question.SourceBlockIds
            : null;
        return ("markdown", imageKey, sourceIds);
    }

    /// <summary>
    /// Unique image basenames from markdown <c>![]()</c> in the given text, in document order.
    /// </summary>
    public static IReadOnlyList<string> ExtractMarkdownImageFilenames(string? content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return [];
        }

        var names = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match match in MarkdownImage.Matches(content))
        {
            var name = NormalizeImageKey(match.Groups[1].Value);
            if (name is not null && seen.Add(name))
            {
                names.Add(name);
            }
        }

        return names;
    }

    public static IReadOnlyList<string> ExtractMarkdownDocumentFilenames(string? content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return [];
        }

        var names = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match match in MarkdownDocumentLink.Matches(content))
        {
            var name = NormalizeDocumentKey(match.Groups[2].Value);
            if (name is not null && seen.Add(name))
            {
                names.Add(name);
            }
        }

        foreach (Match match in MarkdownImage.Matches(content))
        {
            var name = NormalizeDocumentKey(match.Groups[1].Value);
            if (name is not null && seen.Add(name))
            {
                names.Add(name);
            }
        }

        return names;
    }

    public static IReadOnlyList<string> ExtractHtmlAssetFilenames(string? content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return [];
        }

        var names = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match match in HtmlAsset.Matches(content))
        {
            var raw = match.Groups[1].Value;
            var name = NormalizeImageKey(raw) ?? NormalizeDocumentKey(raw);
            if (name is not null && seen.Add(name))
            {
                names.Add(name);
            }
        }

        return names;
    }

    public static string? NormalizeQuestionImageKey(string? raw) => NormalizeImageKey(raw);

    private static string? FirstMarkdownImage(string? content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return null;
        }

        var match = MarkdownImage.Match(content);
        return match.Success ? match.Groups[1].Value : null;
    }

    private static string? NormalizeImageKey(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var trimmed = raw.Trim().Replace('\\', '/').Trim('<', '>');
        var basename = trimmed.Split('?')[0].Split('/').LastOrDefault() ?? trimmed;
        if (string.IsNullOrWhiteSpace(basename) || basename is "." or "..")
        {
            return null;
        }

        var extension = Path.GetExtension(basename);
        if (ImageExtensions.Contains(extension))
        {
            return basename;
        }

        if (basename.StartsWith("fig_", StringComparison.OrdinalIgnoreCase) ||
            basename.StartsWith("table_", StringComparison.OrdinalIgnoreCase))
        {
            return basename;
        }

        return null;
    }

    private static string? NormalizeDocumentKey(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var trimmed = raw.Trim().Replace('\\', '/');
        var basename = trimmed.Split('?')[0].Split('/').LastOrDefault() ?? trimmed;
        if (string.IsNullOrWhiteSpace(basename) || basename is "." or "..")
        {
            return null;
        }

        return DocumentExtensions.Contains(Path.GetExtension(basename)) ? basename : null;
    }

    private static List<ExamImportReviewChoiceDto> NormalizeChoiceLabels(
        List<ExamImportReviewChoiceDto> choices)
    {
        return choices
            .Select((choice, index) =>
            {
                if (!string.IsNullOrWhiteSpace(choice.Label))
                {
                    return choice with { Label = choice.Label.Trim().ToUpperInvariant() };
                }

                var inferred = InferLabelFromContent(choice.Content);
                return choice with
                {
                    Label = inferred ?? DefaultChoiceLabel(index)
                };
            })
            .ToList();
    }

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

    private static bool IsCorrectChoice(ExamImportParsedQuestion question, ExamImportParsedChoice choice)
    {
        if (choice.IsCorrect)
        {
            return true;
        }

        var answerLabels = ResolveAnswerLabels(question.Answer, question.Answers);
        if (answerLabels.Count == 0)
        {
            return false;
        }

        var choiceLabel = ResolveChoiceLabel(choice, 0);
        if (string.IsNullOrWhiteSpace(choiceLabel))
        {
            return false;
        }

        return answerLabels.Contains(
            NormalizeAnswerLabel(choiceLabel),
            StringComparer.OrdinalIgnoreCase);
    }

    private static HashSet<string> ResolveAnswerLabels(
        string? answer,
        IReadOnlyList<string>? answers)
    {
        var labels = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (answers is not null)
        {
            foreach (var item in answers)
            {
                if (!string.IsNullOrWhiteSpace(item))
                {
                    labels.Add(NormalizeAnswerLabel(item));
                }
            }
        }

        // When Answers is already populated (e.g. AI generation correctLabels),
        // do not also merge Answer — that field may be a conflicting model key.
        if (labels.Count > 0)
        {
            return labels;
        }

        if (!string.IsNullOrWhiteSpace(answer))
        {
            foreach (var part in answer.Split(',', ';', '/', '|', ' '))
            {
                if (!string.IsNullOrWhiteSpace(part))
                {
                    labels.Add(NormalizeAnswerLabel(part));
                }
            }
        }

        return labels;
    }

    private static string ResolveChoiceLabel(ExamImportParsedChoice choice, int index)
    {
        if (!string.IsNullOrWhiteSpace(choice.Label))
        {
            return choice.Label.Trim().ToUpperInvariant();
        }

        var inferred = InferLabelFromContent(choice.Content);
        return inferred ?? DefaultChoiceLabel(index);
    }

    private static string? InferLabelFromContent(string? content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            return null;
        }

        var match = ChoiceLabelPrefixRegex.Match(content.Trim());
        return match.Success ? match.Groups[1].Value.ToUpperInvariant() : null;
    }

    private static string DefaultChoiceLabel(int index) =>
        ((char)('A' + Math.Clamp(index, 0, 25))).ToString();

    private static string NormalizeQuestionType(string? raw, int choiceCount)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return choiceCount > 0 ? "MCQ" : "ESSAY";
        }

        var normalized = raw.Trim().ToLowerInvariant();
        if (normalized is "mcq" or "multiple_choice" or "trac_nghiem")
        {
            return "MCQ";
        }

        if (normalized is "essay" or "tu_luan" or "open" or "open_ended")
        {
            return "ESSAY";
        }

        if (normalized is "true_false" or "truefalse" or "dung_sai")
        {
            return "TRUE_FALSE";
        }

        return raw.Trim().ToUpperInvariant();
    }

    private static string NormalizeAnswerLabel(string value) =>
        value.Trim().TrimEnd('.', ')', ':');
}
