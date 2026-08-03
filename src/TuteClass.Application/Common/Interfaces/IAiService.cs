namespace TuteClass.Application.Common.Interfaces;

/// <summary>
/// Abstraction for the external AI service (separate Git repository).
/// Implementation lives in Infrastructure and calls the AI API over HTTP.
/// </summary>
public interface IAiService
{
    Task<string> GenerateFeedbackAsync(
        string studentContext,
        CancellationToken cancellationToken = default);

    Task<string> SummarizeContentAsync(
        string content,
        CancellationToken cancellationToken = default);

    Task<string> GenerateAssignmentAsync(
        string topic,
        CancellationToken cancellationToken = default);

    Task<string> QueryWithNaturalLanguageAsync(
        string question,
        CancellationToken cancellationToken = default);
}
