using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Assignments.Models;

namespace TuteClass.Application.Services.Assignments.Helpers;

/// <summary>
/// Shared PATCH / LLM-proposal rules for one exam-import question.
/// Score and order index stay with the original question.
/// </summary>
public static class ExamImportQuestionPatchSanitizer
{
    public static ExamImportQuestionPatch Sanitize(
        string content,
        string? questionType,
        string? explanation,
        IReadOnlyList<UpdateExamImportChoiceInput>? choices,
        string fallbackQuestionType)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            throw new BadRequestException("Nội dung câu hỏi không được để trống.", "EMPTY_QUESTION_CONTENT");
        }

        var resolvedType = string.IsNullOrWhiteSpace(questionType)
            ? fallbackQuestionType.Trim().ToUpperInvariant()
            : questionType.Trim().ToUpperInvariant();
        if (resolvedType is not ("MCQ" or "TRUE_FALSE" or "ESSAY"))
        {
            throw new BadRequestException(
                "Chỉ hỗ trợ câu hỏi MCQ, TRUE_FALSE hoặc ESSAY.",
                "UNSUPPORTED_QUESTION_TYPE");
        }

        List<ExamImportReviewChoiceDto> sanitizedChoices;
        string? sanitizedExplanation;
        if (string.Equals(resolvedType, "ESSAY", StringComparison.Ordinal))
        {
            if (choices is { Count: > 0 })
            {
                throw new BadRequestException(
                    "Câu hỏi tự luận không được có phương án lựa chọn.",
                    "ESSAY_CHOICES_NOT_ALLOWED");
            }

            sanitizedChoices = [];
            sanitizedExplanation = string.IsNullOrWhiteSpace(explanation) ? null : explanation.Trim();
        }
        else
        {
            var isTrueFalse = resolvedType == "TRUE_FALSE";
            if (choices is null || choices.Count < (isTrueFalse ? 1 : 2))
            {
                throw new BadRequestException(
                    "Câu hỏi trắc nghiệm phải có ít nhất 2 phương án lựa chọn.",
                    "INVALID_CHOICES_COUNT");
            }

            if (choices.Any(choice => string.IsNullOrWhiteSpace(choice.Content)))
            {
                throw new BadRequestException(
                    "Nội dung các phương án lựa chọn không được để trống.",
                    "EMPTY_CHOICE_CONTENT");
            }

            var correctAnswerCount = choices.Count(choice => choice.IsCorrect);
            if (!isTrueFalse && correctAnswerCount == 0)
            {
                throw new BadRequestException(
                    "Câu hỏi MCQ phải có ít nhất một đáp án đúng.",
                    "NO_CORRECT_ANSWER");
            }

            sanitizedChoices = choices
                .Select((c, idx) => new ExamImportReviewChoiceDto(
                    OptionId: c.OptionId ?? Guid.NewGuid(),
                    Content: c.Content.Trim(),
                    IsCorrect: c.IsCorrect,
                    OrderIndex: idx + 1,
                    Label: string.IsNullOrWhiteSpace(c.Label)
                        ? ((char)((isTrueFalse ? 'a' : 'A') + Math.Clamp(idx, 0, 25))).ToString()
                        : isTrueFalse ? c.Label.Trim().ToLowerInvariant() : c.Label.Trim().ToUpperInvariant()))
                .ToList();

            if (sanitizedChoices.GroupBy(choice => choice.OptionId).Any(group => group.Count() > 1))
            {
                throw new BadRequestException(
                    "Mã phương án không được trùng lặp.",
                    "DUPLICATE_CHOICE_ID");
            }

            sanitizedExplanation = string.IsNullOrWhiteSpace(explanation) ? null : explanation.Trim();
        }

        return new ExamImportQuestionPatch(
            Content: content.Trim(),
            QuestionType: resolvedType,
            Explanation: sanitizedExplanation,
            Choices: sanitizedChoices);
    }
}

public sealed record ExamImportQuestionPatch(
    string Content,
    string QuestionType,
    string? Explanation,
    IReadOnlyList<ExamImportReviewChoiceDto> Choices);
