using FluentValidation;
using TuteClass.Application.Services.Classes.Models;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Classes.Validators;

public sealed class CreateClassInputValidator : AbstractValidator<CreateClassInput>
{
    public CreateClassInputValidator()
    {
        RuleFor(x => x.ClassName)
            .NotEmpty()
            .WithMessage("Class name is required.")
            .Must(x => !string.IsNullOrWhiteSpace(x))
            .WithMessage("Class name cannot consist of whitespace only.")
            .MaximumLength(255)
            .WithMessage("Class name must not exceed 255 characters.");

        RuleFor(x => x.SubjectId)
            .NotEmpty()
            .WithMessage("SubjectId is required.");

        RuleFor(x => x.GradeLevel)
            .NotEmpty()
            .WithMessage("Grade level is required.")
            .Must(value => ClassGradeLevels.TryParse(value, out _))
            .WithMessage(
                "Grade level must be one of the allowed values: Grade1 through Grade12, " +
                "University, College, or Other.");

        RuleFor(x => x.Description)
            .MaximumLength(2000)
            .WithMessage("Description must not exceed 2000 characters.")
            .When(x => !string.IsNullOrEmpty(x.Description));

        RuleFor(x => x.ImageUrl)
            .MaximumLength(1000)
            .WithMessage("Image URL must not exceed 1000 characters.")
            .When(x => !string.IsNullOrEmpty(x.ImageUrl));

        When(x => x.Settings is not null, () =>
        {
            RuleFor(x => x.Settings!.TuitionCycleMonths).InclusiveBetween(1, 120);
            RuleFor(x => x.Settings!.TuitionCycleSessions).InclusiveBetween(1, 10000);
            RuleFor(x => x.Settings!.TuitionStartMonth).InclusiveBetween(1, 12);
            RuleFor(x => x.Settings!.TuitionStartDate)
                .NotNull().When(x => x.Settings!.TuitionEndDate.HasValue);
            RuleFor(x => x.Settings!.TuitionEndDate)
                .NotNull().When(x => x.Settings!.TuitionStartDate.HasValue);
            RuleFor(x => x.Settings!.TuitionEndDate)
                .GreaterThanOrEqualTo(x => x.Settings!.TuitionStartDate)
                .When(x => x.Settings!.TuitionStartDate.HasValue && x.Settings!.TuitionEndDate.HasValue);
            RuleFor(x => x.Settings!.SessionDurationMinutes)
                .InclusiveBetween(
                    TeachingScheduleDefaults.MinSessionDurationMinutes,
                    TeachingScheduleDefaults.MaxSessionDurationMinutes)
                .WithMessage(
                    $"Session duration must be between {TeachingScheduleDefaults.MinSessionDurationMinutes} and {TeachingScheduleDefaults.MaxSessionDurationMinutes} minutes.");
        });
    }
}
