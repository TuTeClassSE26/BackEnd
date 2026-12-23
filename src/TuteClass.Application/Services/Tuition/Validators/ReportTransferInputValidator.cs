using FluentValidation;
using TuteClass.Application.Services.Tuition.Models;

namespace TuteClass.Application.Services.Tuition.Validators;

public sealed class ReportTransferInputValidator : AbstractValidator<ReportTransferInput>
{
    public ReportTransferInputValidator()
    {
        RuleFor(x => x.BankBin).NotEmpty().Matches("^[0-9]{6}$");
        RuleFor(x => x.AccountNumber).NotEmpty().MaximumLength(50);
        RuleFor(x => x.AccountHolder).NotEmpty().MaximumLength(255);
    }
}
