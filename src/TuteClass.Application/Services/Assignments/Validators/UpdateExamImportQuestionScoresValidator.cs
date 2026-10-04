using FluentValidation;
using TuteClass.Application.Services.Assignments.Models;

namespace TuteClass.Application.Services.Assignments.Validators;

public sealed class UpdateExamImportQuestionScoresValidator : AbstractValidator<UpdateExamImportQuestionScoresInput>
{
    public UpdateExamImportQuestionScoresValidator()
    {
        RuleFor(x => x.Questions).NotEmpty();
        RuleFor(x => x.Questions).Must(x => x is null || x.Select(q => q.QuestionId).Distinct().Count() == x.Count).WithMessage("Question IDs must be unique.");
    }
}
