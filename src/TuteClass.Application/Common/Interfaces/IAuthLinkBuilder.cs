namespace TuteClass.Application.Common.Interfaces;

public interface IAuthLinkBuilder
{
    string BuildEmailVerificationLink(string token);

    string BuildPasswordResetLink(string token);

    string BuildClassInvitationLink(string token);
}
