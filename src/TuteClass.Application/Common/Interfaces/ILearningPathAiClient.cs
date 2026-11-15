using TuteClass.Application.Services.LearningPaths.Models;

namespace TuteClass.Application.Common.Interfaces;

/// <summary>AI-Services port for learning paths. Every method throws ServiceUnavailableException when AI fails.</summary>
public interface ILearningPathAiClient
{
    /// <summary>Flashcards per lesson stage + session texts + teacher rationale.</summary>
    Task<LearningPathAiResponse> GenerateContentAsync(
        LearningPathAiRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Step-by-step hints that must not reveal the answer.</summary>
    Task<LearningPathAiHintResponse> GenerateHintsAsync(
        LearningPathAiHintRequest request,
        CancellationToken cancellationToken = default);

    /// <summary>Verified MCQs for activities that lack bank questions (reuses the assignment generation pipeline).</summary>
    Task<LearningPathAiQuestionResponse> GenerateQuestionsAsync(
        LearningPathAiQuestionRequest request,
        CancellationToken cancellationToken = default);
}
