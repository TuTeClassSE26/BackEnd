using FluentValidation;
using TuteClass.Application.Services.Schedules.Models;

namespace TuteClass.Application.Services.Schedules.Validators;

public static class SessionLessonCommentLimits
{
    public const int TitleMaxLength = 255;
    public const int ContentSummaryMaxLength = 5000;
    public const int TeacherNoteMaxLength = 2000;
    public const int CommentMaxLength = 2000;
}

public sealed class UpdateSessionLessonInputValidator : AbstractValidator<UpdateSessionLessonInput>
{
    public UpdateSessionLessonInputValidator()
    {
        RuleFor(x => x.Title)
            .Must(value => (value?.Trim().Length ?? 0) <= SessionLessonCommentLimits.TitleMaxLength)
            .WithMessage($"Tên buổi học tối đa {SessionLessonCommentLimits.TitleMaxLength} ký tự.");

        RuleFor(x => x.ContentSummary)
            .Must(value => (value?.Trim().Length ?? 0) <= SessionLessonCommentLimits.ContentSummaryMaxLength)
            .WithMessage($"Nội dung buổi học tối đa {SessionLessonCommentLimits.ContentSummaryMaxLength} ký tự.");

        RuleFor(x => x.TeacherNote)
            .Must(value => (value?.Trim().Length ?? 0) <= SessionLessonCommentLimits.TeacherNoteMaxLength)
            .WithMessage($"Ghi chú giáo viên tối đa {SessionLessonCommentLimits.TeacherNoteMaxLength} ký tự.");
    }
}

public sealed class CreateSessionCommentInputValidator : AbstractValidator<CreateSessionCommentInput>
{
    public CreateSessionCommentInputValidator()
    {
        RuleFor(x => x.Content).SetValidator(new CommentContentValidator());
    }
}

public sealed class UpdateSessionCommentInputValidator : AbstractValidator<UpdateSessionCommentInput>
{
    public UpdateSessionCommentInputValidator()
    {
        RuleFor(x => x.Content).SetValidator(new CommentContentValidator());
    }
}

internal sealed class CommentContentValidator : AbstractValidator<string?>
{
    public CommentContentValidator()
    {
        RuleFor(value => value)
            .Must(value => !string.IsNullOrWhiteSpace(value))
            .WithMessage("Nội dung bình luận không được để trống.")
            .Must(value => (value?.Trim().Length ?? 0) <= SessionLessonCommentLimits.CommentMaxLength)
            .WithMessage($"Bình luận tối đa {SessionLessonCommentLimits.CommentMaxLength} ký tự.");
    }
}
