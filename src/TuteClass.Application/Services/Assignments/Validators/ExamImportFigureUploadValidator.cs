using FluentValidation;
using TuteClass.Application.Services.Assignments.Models;

namespace TuteClass.Application.Services.Assignments.Validators;

public sealed class ExamImportFigureUploadValidator : AbstractValidator<ExamImportFigureUploadInput>
{
    public ExamImportFigureUploadValidator()
    {
        RuleFor(x => x.Content).NotNull();
        RuleFor(x => x.Content).Must(stream => stream is null || stream.CanRead)
            .WithMessage("The uploaded stream must be readable.");
    }
}
