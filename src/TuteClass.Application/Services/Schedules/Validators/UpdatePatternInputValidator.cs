using FluentValidation;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.Time;
using TuteClass.Application.Services.Schedules.Models;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Schedules.Validators;

public sealed class UpdatePatternInputValidator : AbstractValidator<UpdatePatternInput>
{
    private readonly IDateTime _dateTime;

    public UpdatePatternInputValidator(IDateTime dateTime)
    {
        _dateTime = dateTime;

        RuleFor(x => x.DaysOfWeek)
            .NotEmpty()
            .WithMessage("At least one weekday is required.");

        RuleFor(x => x.StartTime)
            .NotEmpty()
            .Must(time => TeachingTimeParser.TryParse(time, out _))
            .WithMessage("StartTime must be in HH:mm format (e.g. 08:00).");

        RuleFor(x => x.EndTime)
            .NotEmpty()
            .Must(time => TeachingTimeParser.TryParse(time, out _))
            .WithMessage("EndTime must be in HH:mm format (e.g. 09:30).");

        RuleFor(x => x)
            .Must(x => IsEndTimeAfterStartTime(x.StartTime, x.EndTime))
            .WithMessage("EndTime must be after StartTime.");

        RuleFor(x => x.RepeatType)
            .NotEmpty()
            .Must(type => type is "Occurrences" or "AfterOccurrences" or "UntilDate")
            .WithMessage("RepeatType must be 'Occurrences', 'AfterOccurrences', or 'UntilDate'.");

        When(x => RepeatEndTypeNormalizer.Normalize(x.RepeatType) == RepeatEndType.AfterOccurrences, () =>
        {
            RuleFor(x => x.Occurrences)
                .NotNull()
                .WithMessage("Occurrences is required when RepeatType is Occurrences.")
                .InclusiveBetween(1, 50)
                .WithMessage("Occurrences must be between 1 and 50.");
        });

        When(x => RepeatEndTypeNormalizer.Normalize(x.RepeatType) == RepeatEndType.UntilDate, () =>
        {
            RuleFor(x => x.EndDate)
                .NotNull()
                .WithMessage("EndDate is required when RepeatType is UntilDate.");

            RuleFor(x => x)
                .Must(x => x.EndDate!.Value.Date > ResolveGenerationStart(x).Date)
                .WithMessage("EndDate must be after StartDate.")
                .Must(x => x.EndDate!.Value.Date <= ResolveGenerationStart(x).Date.AddMonths(6))
                .WithMessage("EndDate must not exceed 6 months from StartDate.")
                .When(x => x.EndDate.HasValue);
        });

        RuleFor(x => x.Location)
            .MaximumLength(255);

        RuleFor(x => x.MeetingLink)
            .MaximumLength(500)
            .Must(BeValidHttpUrl)
            .WithMessage("MeetingLink must be a valid HTTP or HTTPS URL.");
    }

    private DateTime ResolveGenerationStart(UpdatePatternInput input)
        => (input.StartDate ??
            input.EffectiveFrom ??
            VietnamDateTime.ToLocalDateTime(_dateTime.UtcNow)).Date;

    private static bool IsEndTimeAfterStartTime(string startTime, string endTime)
    {
        if (TeachingTimeParser.TryParse(startTime, out var start) &&
            TeachingTimeParser.TryParse(endTime, out var end))
        {
            return end > start;
        }

        return false;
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
}
