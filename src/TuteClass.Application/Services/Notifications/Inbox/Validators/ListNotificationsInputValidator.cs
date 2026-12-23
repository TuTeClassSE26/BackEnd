using FluentValidation;
using TuteClass.Application.Services.Notifications.Inbox.Models;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Notifications.Inbox.Validators;

public sealed class ListNotificationsInputValidator : AbstractValidator<ListNotificationsInput>
{
    public ListNotificationsInputValidator()
    {
        RuleFor(x => x.Page)
            .GreaterThanOrEqualTo(1)
            .WithMessage("page must be at least 1.");

        RuleFor(x => x.PageSize)
            .InclusiveBetween(1, 50)
            .WithMessage("pageSize must be between 1 and 50.");

        RuleFor(x => x.Category)
            .Must(value => string.IsNullOrWhiteSpace(value) || NotificationCategory.IsKnown(value))
            .WithMessage("category must be one of membership, schedule, assignment, submission, result, chat.");

        RuleFor(x => x.ReadStatus)
            .Must(value => string.IsNullOrWhiteSpace(value) ||
                           value is "all" or "read" or "unread")
            .WithMessage("readStatus must be all, read, or unread.");
    }
}
