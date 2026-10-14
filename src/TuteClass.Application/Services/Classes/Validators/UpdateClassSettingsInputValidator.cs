using FluentValidation;
using TuteClass.Application.Services.Classes.Models;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Classes.Validators;

public sealed class UpdateClassSettingsInputValidator : AbstractValidator<UpdateClassSettingsInput>
{
    public UpdateClassSettingsInputValidator()
    {
        RuleFor(x => x.ClassName)
            .NotEmpty()
            .WithMessage("Class name is required.")
            .Must(x => !string.IsNullOrWhiteSpace(x))
            .WithMessage("Class name cannot consist of whitespace only.")
            .MaximumLength(255)
            .WithMessage("Class name must not exceed 255 characters.");

        RuleFor(x => x.GradeLevel)
            .NotEmpty()
            .WithMessage("Grade level is required.")
            .Must(value => ClassGradeLevels.TryParse(value, out _))
            .WithMessage("Grade level must be one of the allowed values.");

        RuleFor(x => x.Description)
            .MaximumLength(2000)
            .WithMessage("Description must not exceed 2000 characters.")
            .When(x => !string.IsNullOrEmpty(x.Description));

        RuleFor(x => x.ImageUrl)
            .MaximumLength(1000)
            .WithMessage("Image URL must not exceed 1000 characters.")
            .When(x => !string.IsNullOrEmpty(x.ImageUrl));

        RuleFor(x => x.FeeType)
            .NotEmpty()
            .WithMessage("Fee type is required.")
            .Must(value => Enum.TryParse<ClassFeeType>(value, ignoreCase: false, out var feeType) && Enum.IsDefined(feeType))
            .WithMessage("Fee type must be Free, Monthly, or PerSession.");

        RuleFor(x => x.FeeAmount)
            .GreaterThanOrEqualTo(0m)
            .WithMessage("Fee amount must be non-negative.");

        RuleFor(x => x.FeeAmount)
            .Equal(0m)
            .WithMessage("Fee amount must be 0 when fee type is Free.")
            .When(x => string.Equals(x.FeeType, ClassFeeType.Free.ToString(), StringComparison.Ordinal));

        RuleFor(x => x.FeeAmount)
            .GreaterThan(0m)
            .WithMessage("Fee amount must be greater than 0 when fee type is Monthly or PerSession.")
            .When(x => string.Equals(x.FeeType, ClassFeeType.Monthly.ToString(), StringComparison.Ordinal) ||
                       string.Equals(x.FeeType, ClassFeeType.PerSession.ToString(), StringComparison.Ordinal));

        RuleFor(x => x.Status)
            .NotEmpty()
            .WithMessage("Status is required.")
            .Must(value => string.Equals(value, ClassStatus.Active.ToString(), StringComparison.Ordinal) ||
                           string.Equals(value, ClassStatus.Completed.ToString(), StringComparison.Ordinal))
            .WithMessage("Status must be Active or Completed.");

        RuleFor(x => x.Settings)
            .NotNull()
            .WithMessage("Settings are required.");

        RuleFor(x => x.Settings.TuitionCycleMonths).InclusiveBetween(1, 120).When(x => x.Settings is not null);
        RuleFor(x => x.Settings.TuitionCycleSessions).InclusiveBetween(1, 10000).When(x => x.Settings is not null);
        RuleFor(x => x.Settings.TuitionStartMonth).InclusiveBetween(1, 12).When(x => x.Settings is not null);
        RuleFor(x => x.Settings.TuitionStartDate)
            .NotNull().When(x => x.FeeType == ClassFeeType.Monthly.ToString() && x.Settings.TuitionEndDate.HasValue);
        RuleFor(x => x.Settings.TuitionEndDate)
            .NotNull().When(x => x.FeeType == ClassFeeType.Monthly.ToString() && x.Settings.TuitionStartDate.HasValue);
        RuleFor(x => x.Settings.TuitionEndDate)
            .GreaterThanOrEqualTo(x => x.Settings.TuitionStartDate)
            .When(x => x.FeeType == ClassFeeType.Monthly.ToString() && x.Settings.TuitionStartDate.HasValue && x.Settings.TuitionEndDate.HasValue);
        RuleFor(x => x.FeeAmount).Must(x => decimal.Truncate(x) == x && x <= 9999999999m);

        RuleFor(x => x.Settings.SessionDurationMinutes)
            .InclusiveBetween(
                TeachingScheduleDefaults.MinSessionDurationMinutes,
                TeachingScheduleDefaults.MaxSessionDurationMinutes)
            .WithMessage(
                $"Session duration must be between {TeachingScheduleDefaults.MinSessionDurationMinutes} and {TeachingScheduleDefaults.MaxSessionDurationMinutes} minutes.")
            .When(x => x.Settings is not null);
    }
}
