namespace TuteClass.Application.Common.Interfaces;

public interface IStudentAssessmentCommentAiClient
{
    Task<object> GenerateCommentAsync(
        object assessmentInput,
        CancellationToken cancellationToken = default);
}
