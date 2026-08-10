namespace TuteClass.Application.Common.Interfaces;

public interface IAuthLinkBuilder
{
    string BuildEmailVerificationLink(string token);

    string BuildPasswordResetLink(string token);
}
