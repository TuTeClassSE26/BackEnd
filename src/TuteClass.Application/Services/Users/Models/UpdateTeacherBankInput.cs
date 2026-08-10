namespace TuteClass.Application.Services.Users.Models;

public sealed record UpdateTeacherBankInput(
    string? BankAccountNumber,
    string? BankName,
    string? BankAccountHolderName);
