using FluentValidation;
using TuteClass.Application.Services.Assignments.Models;

namespace TuteClass.Application.Services.Assignments.Validators;

public sealed class UploadExamImportValidator : AbstractValidator<UploadExamImportInput>
{
    public UploadExamImportValidator()
    {
        RuleFor(x => x.Content).NotNull();
        RuleFor(x => x.ExamName).NotEmpty().MaximumLength(255);
        RuleFor(x => x.SubjectId).NotEmpty();
        RuleFor(x => x.GradeId).NotEmpty();
        RuleFor(x => x.SessionId).NotEmpty();
    }
}
