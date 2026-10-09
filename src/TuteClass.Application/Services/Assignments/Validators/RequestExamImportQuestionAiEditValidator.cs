using FluentValidation;
using TuteClass.Application.Services.Assignments.Models;

namespace TuteClass.Application.Services.Assignments.Validators;

public sealed class RequestExamImportQuestionAiEditValidator : AbstractValidator<RequestExamImportQuestionAiEditInput>
{
    public RequestExamImportQuestionAiEditValidator()
    {
        RuleFor(x => x.Prompt).NotEmpty().MaximumLength(2000);
        RuleFor(x => x.Content).NotEmpty();
        RuleFor(x => x.Choices).NotNull();
    }
}
