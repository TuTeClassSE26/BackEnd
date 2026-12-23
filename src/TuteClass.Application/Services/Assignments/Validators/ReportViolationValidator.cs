using FluentValidation;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Assignments.Validators;

public sealed class ReportViolationValidator : AbstractValidator<ReportViolationInput>
{
    public ReportViolationValidator()
    {
        RuleFor(x => x.Type).Must(ExamViolationTypes.IsValid).WithMessage("Unsupported violation type.");
        RuleFor(x => x.IncidentId).NotEmpty();
        RuleFor(x => x.IdempotencyKey).NotEmpty();
    }
}
