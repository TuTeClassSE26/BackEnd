namespace TuteClass.API.Contracts.Users;

public sealed record UpdateTeacherBankRequest(
    string? BankAccountNumber,
    string? BankName,
    string? BankAccountHolderName);
