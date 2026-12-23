using FluentValidation;
using TuteClass.Application.Services.Assignments.Models;

namespace TuteClass.Application.Services.Assignments.Validators;

public sealed class PublishExamValidator : AbstractValidator<PublishExamInput>
{
    public PublishExamValidator()
    {
        RuleFor(x => x.ExamName).MaximumLength(255);
    }
}
