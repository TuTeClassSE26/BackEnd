using FluentValidation;
using TuteClass.Domain.Enums;
using TuteClass.Application.Services.Users.Models;

namespace TuteClass.Application.Services.Users.Validators;

public sealed class UpdateTeacherBankValidator : AbstractValidator<UpdateTeacherBankInput>
{
    public UpdateTeacherBankValidator()
    {
        RuleFor(x => x.BankName).Must(x => TuitionBanks.Find(x) is not null)
            .When(x => !string.IsNullOrWhiteSpace(x.BankName)).WithMessage("Vui lòng chọn ngân hàng trong danh sách.");
        RuleFor(x => x.BankAccountNumber).Matches("^[0-9]{6,19}$")
            .When(x => !string.IsNullOrWhiteSpace(x.BankAccountNumber));
        RuleFor(x => x).Must(x =>
            (string.IsNullOrWhiteSpace(x.BankName) && string.IsNullOrWhiteSpace(x.BankAccountNumber) && string.IsNullOrWhiteSpace(x.BankAccountHolderName)) ||
            (!string.IsNullOrWhiteSpace(x.BankName) && !string.IsNullOrWhiteSpace(x.BankAccountNumber) && !string.IsNullOrWhiteSpace(x.BankAccountHolderName)))
            .WithMessage("Vui lòng nhập đầy đủ ngân hàng, số tài khoản và tên chủ tài khoản.");

        RuleFor(x => x.BankAccountNumber)
            .MaximumLength(50)
            .When(x => !string.IsNullOrWhiteSpace(x.BankAccountNumber));

        RuleFor(x => x.BankName)
            .MaximumLength(100)
            .When(x => !string.IsNullOrWhiteSpace(x.BankName));

        RuleFor(x => x.BankAccountHolderName)
            .MaximumLength(255)
            .When(x => !string.IsNullOrWhiteSpace(x.BankAccountHolderName));
    }
}
