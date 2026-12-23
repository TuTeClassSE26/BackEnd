using FluentValidation;
using TuteClass.Application.Services.Tuition.Models;

namespace TuteClass.Application.Services.Tuition.Validators;

public sealed class TuitionDatesInputValidator : AbstractValidator<TuitionDatesInput>
{
    public TuitionDatesInputValidator()
    {
        RuleFor(x => x.StartDate).NotEmpty();
        RuleFor(x => x.EndDate).Must((input, end) => !end.HasValue || end.Value >= input.StartDate)
            .WithMessage("Ngày cuối không được trước ngày bắt đầu.");
        RuleFor(x => x.Reason).NotEmpty().MaximumLength(1000);
    }
}
