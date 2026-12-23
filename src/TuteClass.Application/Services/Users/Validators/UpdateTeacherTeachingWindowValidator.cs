using FluentValidation;
using TuteClass.Application.Common.Time;
using TuteClass.Application.Services.Users.Models;

namespace TuteClass.Application.Services.Users.Validators;

public sealed class UpdateTeacherTeachingWindowValidator : AbstractValidator<UpdateTeacherTeachingWindowInput>
{
    public UpdateTeacherTeachingWindowValidator()
    {
        RuleFor(x => x.Start)
            .NotEmpty()
            .WithMessage("Teaching window start is required.")
            .Must(value => TeachingTimeParser.TryParse(value, out _))
            .WithMessage("Teaching window start must be HH:mm.");

        RuleFor(x => x.End)
            .NotEmpty()
            .WithMessage("Teaching window end is required.")
            .Must(value => TeachingTimeParser.TryParse(value, out _))
            .WithMessage("Teaching window end must be HH:mm.");

        RuleFor(x => x)
            .Must(input =>
                TeachingTimeParser.TryParse(input.Start, out var start) &&
                TeachingTimeParser.TryParse(input.End, out var end) &&
                start < end)
            .WithMessage("Teaching window start must be before end.")
            .When(input =>
                TeachingTimeParser.TryParse(input.Start, out _) &&
                TeachingTimeParser.TryParse(input.End, out _));
    }
}
