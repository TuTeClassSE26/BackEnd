using FluentValidation;
using TuteClass.Application.Services.Users.Models;

namespace TuteClass.Application.Services.Users.Validators;

public sealed class ChangeAvatarValidator : AbstractValidator<ChangeAvatarInput>
{
    private static readonly HashSet<string> AllowedContentTypes =
    [
        "image/jpeg",
        "image/png",
        "image/webp",
        "image/gif"
    ];

    public ChangeAvatarValidator()
    {
        RuleFor(x => x.FileName)
            .NotEmpty()
            .MaximumLength(255);

        RuleFor(x => x.ContentType)
            .NotEmpty()
            .Must(ct => AllowedContentTypes.Contains(ct.ToLowerInvariant()))
            .WithMessage("Avatar must be jpeg, png, webp, or gif.");

        RuleFor(x => x.Content)
            .NotNull()
            .Must(stream => stream.CanRead)
            .WithMessage("Avatar file is required.");
    }
}
