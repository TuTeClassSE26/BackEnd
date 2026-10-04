using FluentValidation;
using TuteClass.Application.Services.Assignments.Models;

namespace TuteClass.Application.Services.Assignments.Validators;

public sealed class UpdateExamImportQuestionValidator : AbstractValidator<UpdateExamImportQuestionInput>
{
    public UpdateExamImportQuestionValidator()
    {
        RuleFor(x => x.Content).NotEmpty();
        RuleFor(x => x.Choices).NotNull();
    }
}
