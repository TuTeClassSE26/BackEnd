using FluentValidation;
using TuteClass.Application.Common.Time;
using TuteClass.Application.Services.Schedules.Models;

namespace TuteClass.Application.Services.Schedules.Validators;

public sealed class CreateScheduleInputValidator : AbstractValidator<CreateScheduleInput>
{
    public CreateScheduleInputValidator()
    {
        RuleFor(x => x.ClassId)
            .NotEmpty()
            .WithMessage("ClassId is required.");

        RuleFor(x => x.DailySchedules)
            .NotEmpty()
            .WithMessage("At least one day schedule is required.");

        RuleForEach(x => x.DailySchedules).ChildRules(day =>
        {
            day.RuleFor(d => d.TimeSlots)
                .NotEmpty()
                .WithMessage("At least one time slot is required for each selected day.");

            day.RuleForEach(d => d.TimeSlots).ChildRules(slot =>
            {
                slot.RuleFor(s => s.StartTime)
                    .NotEmpty()
                    .WithMessage("StartTime is required.")
                    .Must(time => TeachingTimeParser.TryParse(time, out _))
                    .WithMessage("StartTime must be in HH:mm format (e.g. 12:30).");

                slot.RuleFor(s => s.EndTime)
                    .NotEmpty()
                    .WithMessage("EndTime is required.")
                    .Must(time => TeachingTimeParser.TryParse(time, out _))
                    .WithMessage("EndTime must be in HH:mm format (e.g. 14:00).");

                slot.RuleFor(s => s)
                    .Must(s => IsEndTimeAfterStartTime(s.StartTime, s.EndTime))
                    .WithMessage("EndTime must be after StartTime.");
            });
        });

        RuleFor(x => x.Location)
            .MaximumLength(255)
            .WithMessage("Location must not exceed 255 characters.")
            .When(x => !string.IsNullOrEmpty(x.Location));

        RuleFor(x => x.MeetingLink)
            .MaximumLength(500)
            .WithMessage("MeetingLink must not exceed 500 characters.")
            .Must(BeValidHttpUrl)
            .WithMessage("MeetingLink must be a valid HTTP or HTTPS URL.")
            .When(x => !string.IsNullOrEmpty(x.MeetingLink));

        When(x => x.IsRecurring, () =>
        {
            RuleFor(x => x.RepeatType)
                .NotEmpty()
                .WithMessage("RepeatType is required when IsRecurring is true.")
                .Must(type => type is "Occurrences" or "UntilDate")
                .WithMessage("RepeatType must be either 'Occurrences' or 'UntilDate'.");

            When(x => x.RepeatType == "Occurrences", () =>
            {
                RuleFor(x => x.Occurrences)
                    .NotNull()
                    .WithMessage("Occurrences is required when RepeatType is 'Occurrences'.")
                    .InclusiveBetween(1, 50)
                    .WithMessage("Occurrences must be between 1 and 50.");
            });

            When(x => x.RepeatType == "UntilDate", () =>
            {
                RuleFor(x => x.EndDate)
                    .NotNull()
                    .WithMessage("EndDate is required when RepeatType is 'UntilDate'.")
                    .Must((input, endDate) => endDate > input.StartDate)
                    .WithMessage("EndDate must be after StartDate.")
                    .Must((input, endDate) => endDate <= input.StartDate.AddMonths(6))
                    .WithMessage("EndDate must not exceed 6 months from StartDate.");
            });
        });
    }

    private static bool BeValidHttpUrl(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return true;
        }

        return Uri.TryCreate(value, UriKind.Absolute, out var uri) &&
               (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);
    }

    private static bool IsEndTimeAfterStartTime(string startTime, string endTime)
    {
        if (TeachingTimeParser.TryParse(startTime, out var start) &&
            TeachingTimeParser.TryParse(endTime, out var end))
        {
            return end > start;
        }

        return false;
    }
}
