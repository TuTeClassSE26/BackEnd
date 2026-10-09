using FluentValidation;
using TuteClass.Application.Services.EssayGrading.Models;

namespace TuteClass.Application.Services.EssayGrading.Validators;

public sealed class PublishGradesValidator : AbstractValidator<PublishGradesInput>
{
    public PublishGradesValidator()
    {
        RuleFor(x => x.AssignmentId).NotEmpty();
    }
}
