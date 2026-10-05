using FluentValidation;
using TuteClass.Application.Services.EssayGrading.Models;

namespace TuteClass.Application.Services.EssayGrading.Validators;

public sealed class UpdateTeacherReferenceValidator : AbstractValidator<UpdateTeacherReferenceInput>
{
    public UpdateTeacherReferenceValidator()
    {
        RuleFor(x => x.ExpectedVersion).GreaterThanOrEqualTo(0);
        RuleFor(x => x.Text).NotNull();
        RuleFor(x => x.AttachmentIds).NotNull();
    }
}
