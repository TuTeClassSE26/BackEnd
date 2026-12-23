using FluentValidation;
using TuteClass.Application.Services.Subscriptions.Helpers;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.Validation;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Subscriptions.Models;
using TuteClass.Domain.Entities.Subscriptions;

namespace TuteClass.Application.Services.Subscriptions;

public sealed class SubscriptionService(IServicePlanRepository plans, ITeacherSubscriptionRepository subscriptions,
    IUserRepository users, ICurrentUser currentUser, IDateTime clock, IUnitOfWork uow,
    IValidator<UpdateServicePlanInput> validator) : ISubscriptionService
{
    public async Task<IReadOnlyList<PlanDto>> GetPlansAsync(CancellationToken ct)
        => (await plans.ListAsync(ct)).Select(Map).ToList();

    public async Task<MySubscriptionDto> GetMineAsync(CancellationToken ct)
        => await ReadAsync(await SubscriptionAuthorization.TeacherAsync(users, currentUser, ct), ct);

    public async Task<MySubscriptionDto> GetTeacherAsync(Guid teacherId, CancellationToken ct)
    {
        await SubscriptionAuthorization.AdminAsync(users, currentUser, ct);
        return await ReadAsync(teacherId, ct);
    }

    private async Task<MySubscriptionDto> ReadAsync(Guid teacherId, CancellationToken ct)
    {
        var now = clock.UtcNow;
        var periods = await subscriptions.GetUpcomingAsync(teacherId, now, ct);
        var active = periods.FirstOrDefault(x => x.StartsAt <= now && x.EndsAt > now);
        return new(active?.PlanCode.ToString() ?? "Free", active?.AllowsAi ?? false, active?.EndsAt,
            periods.Where(x => x.StartsAt > now).Select(x => new SubscriptionPeriodDto(x.PlanCode.ToString(), x.StartsAt, x.EndsAt)).ToList());
    }

    public async Task RequireAiAsync(Guid teacherId, CancellationToken ct)
    {
        if (!(await ReadAsync(teacherId, ct)).AllowsAi)
            throw new ForbiddenException("Cần gói Tháng hoặc Năm còn hiệu lực để sử dụng AI.");
    }

    public async Task<PlanDto> UpdatePlanAsync(UpdateServicePlanInput input, CancellationToken ct)
    {
        await SubscriptionAuthorization.AdminAsync(users, currentUser, ct);
        await validator.ValidateAndThrowAppAsync(input, ct);
        var plan = await plans.GetAsync(input.PlanCode, ct) ?? throw new BadRequestException("Gói không tồn tại.");
        plan.PriceVnd = input.PriceVnd;
        plan.IsAvailable = input.IsAvailable;
        // Applies to orders created from now on; paid periods keep the quota they were sold with.
        if (input.AiCreditQuota is { } quota) plan.AiCreditQuota = quota;
        await uow.SaveChangesAsync(ct);
        return Map(plan);
    }

    private static PlanDto Map(ServicePlan p) => new(p.Code.ToString(), p.Name, p.PriceVnd, p.DurationMonths, p.AllowsAi, p.IsAvailable, p.AiCreditQuota);
}
