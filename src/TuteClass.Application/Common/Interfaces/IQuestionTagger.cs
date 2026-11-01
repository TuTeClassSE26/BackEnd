using TuteClass.Application.Services.Assignments.Models;

namespace TuteClass.Application.Common.Interfaces;

public interface IQuestionTagger
{
    Task<QuestionTaggingResult> TagAsync(
        QuestionTaggingRequest request,
        CancellationToken cancellationToken = default);
}
