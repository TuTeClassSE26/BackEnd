using TuteClass.Domain.Entities.Subscriptions;

namespace TuteClass.Application.IRepository;

public interface ITeacherSubscriptionRepository
{
    Task LockTeacherAsync(Guid teacherId, CancellationToken ct);
    Task<IReadOnlyList<TeacherSubscription>> GetUpcomingAsync(Guid teacherId, DateTime now, CancellationToken ct);
    Task<IReadOnlyList<TeacherSubscription>> GetByOrderIdsAsync(IReadOnlyCollection<Guid> orderIds, CancellationToken ct);
    void Add(TeacherSubscription subscription);
}
