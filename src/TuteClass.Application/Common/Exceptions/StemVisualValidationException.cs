using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.Services.Assignments;
namespace TuteClass.Application.Common.Exceptions;

public sealed class StemVisualValidationException(string code, string message) : Exception(message)
{
    public string Code { get; } = code;
    public IReadOnlyList<VisualIssueDto> Issues { get; } = [new(code, message)];
}
