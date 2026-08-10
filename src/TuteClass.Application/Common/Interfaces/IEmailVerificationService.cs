using TuteClass.Domain.Entities.Users;

namespace TuteClass.Application.Common.Interfaces;

public interface IEmailVerificationService
{
    Task SendVerificationEmailAsync(User user, CancellationToken cancellationToken = default);
}
