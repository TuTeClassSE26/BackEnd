using TuteClass.Application.Services.Subscriptions.Models;

namespace TuteClass.Application.Services.Subscriptions;

public interface ISubscriptionService
{
    Task<IReadOnlyList<PlanDto>> GetPlansAsync(CancellationToken ct);
    Task<MySubscriptionDto> GetMineAsync(CancellationToken ct);
    Task<MySubscriptionDto> GetTeacherAsync(Guid teacherId, CancellationToken ct);
    Task<PlanDto> UpdatePlanAsync(UpdateServicePlanInput input, CancellationToken ct);
    Task RequireAiAsync(Guid teacherId, CancellationToken ct);
}
