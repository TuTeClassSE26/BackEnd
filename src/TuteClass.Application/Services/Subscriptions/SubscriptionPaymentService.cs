using FluentValidation;
using TuteClass.Application.Services.Subscriptions.Helpers;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.Models.Payments;
using TuteClass.Application.Common.Validation;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Subscriptions.Models;
using TuteClass.Domain.Entities.Subscriptions;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Subscriptions;

public sealed class SubscriptionPaymentService(IServicePlanRepository plans, ISubscriptionOrderRepository orders,
    ITeacherSubscriptionRepository subscriptions, IUserRepository users, ICurrentUser currentUser,
    IUnitOfWork uow, IDateTime clock, IPaymentGateway gateway,
    IValidator<CreateSubscriptionOrderInput> validator, ILogger<SubscriptionPaymentService> logger) : ISubscriptionPaymentService
{
    public async Task<OrderDto> CreateAsync(CreateSubscriptionOrderInput input, CancellationToken ct)
    {
        await validator.ValidateAndThrowAppAsync(input, ct);
        var teacherId = await SubscriptionAuthorization.TeacherAsync(users, currentUser, ct);
        if (!gateway.IsEnabled) throw new ConflictException("Thanh toán chưa được cấu hình.", "PAYMENT_UNAVAILABLE");
        SubscriptionOrder order;
        await using (var transaction = await uow.BeginTransactionAsync(ct))
        {
            await subscriptions.LockTeacherAsync(teacherId, ct);
            var existing = await orders.FindByRequestAsync(teacherId, input.RequestId, ct);
            if (existing is not null)
            {
                if (existing.PlanCode != input.PlanCode) throw new ConflictException("RequestId đã dùng cho gói khác.");
                order = existing;
            }
            else
            {
                if (await orders.FindOpenAsync(teacherId, ct) is not null)
                    throw new ConflictException("Bạn có đơn chưa hoàn tất. Hãy kiểm tra hoặc hủy đơn đó trước.", "OPEN_SUBSCRIPTION_ORDER");
                var plan = await plans.GetAsync(input.PlanCode, ct);
                if (plan is null || !plan.IsAvailable || plan.PriceVnd <= 0)
                    throw new BadRequestException("Gói chưa mở bán.");
                if (plan.Code == ServicePlanCode.CreditPack
                    && (await subscriptions.GetActiveAiPeriodsAsync([teacherId], clock.UtcNow, ct)).Count == 0)
                    throw new ConflictException("Cần có gói Tháng hoặc Năm đang hiệu lực để mua thêm điểm AI.", "NO_ACTIVE_PLAN");
                order = new SubscriptionOrder
                {
                    TeacherId = teacherId, ServicePlanId = plan.ServicePlanId, RequestId = input.RequestId,
                    OrderCode = await orders.NextOrderCodeAsync(ct), PlanCode = plan.Code,
                    AmountVnd = plan.PriceVnd, DurationMonths = plan.DurationMonths, AllowsAi = plan.AllowsAi,
                    AiCredits = plan.AiCreditQuota,
                    ExpiresAt = clock.UtcNow.AddMinutes(15)
                };
                orders.Add(order);
                await uow.SaveChangesAsync(ct);
            }
            await transaction.CommitAsync(ct);
        }
        if (order.Status != SubscriptionOrderStatus.Creating) return await MapAsync(order, ct);
        // The order is durable before contacting PayOS. Retrying the same RequestId reuses its OrderCode.
        var link = await gateway.GetAsync(order.OrderCode, ct);
        if (link is null && order.ExpiresAt <= clock.UtcNow)
            return await MapAsync(await MarkExpiredAsync(order, ct), ct);
        link ??= await gateway.CreateAsync(new(order.OrderCode, order.AmountVnd, order.ExpiresAt), ct);
        return await MapAsync(await ApplyAsync(order.SubscriptionOrderId, link, ct), ct);
    }

    public async Task<OrderDto> GetAsync(Guid id, CancellationToken ct) => await MapAsync(await OwnedAsync(id, ct), ct);

    public async Task<IReadOnlyList<OrderDto>> ListAsync(int page, int pageSize, bool admin, Guid? teacherId, CancellationToken ct)
    {
        if (page < 1 || page > 100000 || pageSize < 1 || pageSize > 100) throw new BadRequestException("Phân trang không hợp lệ.");
        if (admin) await SubscriptionAuthorization.AdminAsync(users, currentUser, ct);
        else teacherId = await SubscriptionAuthorization.TeacherAsync(users, currentUser, ct);
        var pageOrders = await orders.ListAsync(teacherId, (page - 1) * pageSize, pageSize, ct);
        var periods = await subscriptions.GetByOrderIdsAsync(pageOrders.Select(x => x.SubscriptionOrderId).ToArray(), ct);
        var byOrder = periods.ToDictionary(x => x.SubscriptionOrderId);
        return pageOrders.Select(x => Map(x, byOrder.GetValueOrDefault(x.SubscriptionOrderId))).ToList();
    }

    public async Task<OrderDto> RefreshAsync(Guid id, bool admin, CancellationToken ct)
    {
        if (admin) await SubscriptionAuthorization.AdminAsync(users, currentUser, ct);
        else await OwnedAsync(id, ct);
        return await MapAsync(await SynchronizeAsync(id, ct), ct);
    }

    public async Task<OrderDto> CancelAsync(Guid id, CancellationToken ct)
    {
        var order = await OwnedAsync(id, ct);
        if (order.Status is SubscriptionOrderStatus.Paid or SubscriptionOrderStatus.NeedsReview or SubscriptionOrderStatus.Rejected)
            throw new ConflictException("Đơn đã nhận tiền hoặc cần đối soát, không thể hủy.");
        var link = await gateway.GetAsync(order.OrderCode, ct);
        if (link is null)
        {
            // An in-flight create may still succeed. Keep the order recoverable until its deadline.
            if (order.ExpiresAt > clock.UtcNow) throw new ConflictException("Đang xác minh đơn, vui lòng thử lại.");
            return await MapAsync(await MarkExpiredAsync(order, ct), ct);
        }
        if (link.Status is "PENDING" or "PROCESSING") link = await gateway.CancelAsync(order.OrderCode, ct);
        return await MapAsync(await ApplyAsync(id, link, ct), ct);
    }

    public async Task HandleWebhookAsync(string json, CancellationToken ct)
    {
        var webhook = await gateway.VerifyWebhookAsync(json, ct);
        if (!webhook.Success) return;
        var order = await orders.FindByCodeAsync(webhook.OrderCode, ct);
        // PayOS registration probes and unrelated valid events must never grant a subscription.
        if (order is null) { logger.LogInformation("Ignored unmatched PayOS event {OrderCode}", webhook.OrderCode); return; }
        if (order.PaymentLinkId is not null && order.PaymentLinkId != webhook.PaymentLinkId)
            throw new BadRequestException("Mã link thanh toán không khớp.");
        await SynchronizeAsync(order.SubscriptionOrderId, ct);
    }

    public async Task ReconcileAsync(CancellationToken ct)
    {
        if (!gateway.IsEnabled) return;
        foreach (var id in await orders.ListForReconciliationAsync(clock.UtcNow, ct))
        {
            try { await SynchronizeAsync(id, ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                uow.ClearTrackedChanges();
                await orders.MarkCheckedAsync(id, clock.UtcNow, ct);
                logger.LogWarning("Subscription reconciliation failed for {OrderId}: {ErrorType}", id, ex.GetType().Name);
            }
        }
    }

    private async Task<SubscriptionOrder> OwnedAsync(Guid id, CancellationToken ct)
    {
        var teacher = await SubscriptionAuthorization.TeacherAsync(users, currentUser, ct);
        var order = await orders.GetAsync(id, ct) ?? throw new NotFoundException("SubscriptionOrder", id);
        if (order.TeacherId != teacher) throw new ForbiddenException("Bạn không có quyền xem đơn này.");
        return order;
    }

    private async Task<SubscriptionOrder> SynchronizeAsync(Guid id, CancellationToken ct)
    {
        var order = await orders.GetAsync(id, ct) ?? throw new NotFoundException("SubscriptionOrder", id);
        var link = await gateway.GetAsync(order.OrderCode, ct);
        if (link is null)
        {
            if (order.Status == SubscriptionOrderStatus.Creating && order.ExpiresAt <= clock.UtcNow)
                return await MarkExpiredAsync(order, ct);
            throw new ConflictException("Chưa xác minh được link thanh toán.", "PAYMENT_NOT_READY");
        }
        return await ApplyAsync(id, link, ct);
    }

    private async Task<SubscriptionOrder> MarkExpiredAsync(SubscriptionOrder original, CancellationToken ct)
    {
        uow.ClearTrackedChanges();
        await using var tx = await uow.BeginTransactionAsync(ct);
        await subscriptions.LockTeacherAsync(original.TeacherId, ct);
        var order = (await orders.GetAsync(original.SubscriptionOrderId, ct))!;
        if (order.Status == SubscriptionOrderStatus.Creating) order.Status = SubscriptionOrderStatus.Expired;
        order.LastCheckedAt = clock.UtcNow;
        await uow.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return order;
    }

    private async Task<SubscriptionOrder> ApplyAsync(Guid id, PaymentLinkResult link, CancellationToken ct)
    {
        var original = await orders.GetAsync(id, ct) ?? throw new NotFoundException("SubscriptionOrder", id);
        uow.ClearTrackedChanges();
        await using var tx = await uow.BeginTransactionAsync(ct);
        // Read committed transaction + teacher row lock serializes all grants and order updates for this teacher.
        await subscriptions.LockTeacherAsync(original.TeacherId, ct);
        var order = (await orders.GetAsync(id, ct))!;
        if (link.OrderCode != order.OrderCode || link.AmountVnd != order.AmountVnd ||
            (order.PaymentLinkId is not null && order.PaymentLinkId != link.PaymentLinkId))
            throw new BadRequestException("Thông tin PayOS không khớp đơn hàng.");
        order.PaymentLinkId = link.PaymentLinkId;
        order.CheckoutUrl ??= link.CheckoutUrl;
        order.LastCheckedAt = clock.UtcNow;
        foreach (var payment in link.Transactions)
        {
            if (order.Payments.Any(x => x.Reference == payment.Reference)) continue;
            var row = new SubscriptionPayment { SubscriptionOrderId = id, Reference = payment.Reference,
                AmountVnd = payment.AmountVnd, Currency = payment.Currency, PaidAt = payment.PaidAt };
            order.Payments.Add(row);
            orders.AddPayment(row);
        }
        // Paid and admin-rejected orders are final: later PayOS syncs only record payment rows.
        if (order.Status is not (SubscriptionOrderStatus.Paid or SubscriptionOrderStatus.Rejected))
        {
            if (link.Status == "PAID")
            {
                var valid = link.AmountPaid == order.AmountVnd && link.Transactions.Count > 0 &&
                    link.Transactions.All(x => x.Currency == "VND" && x.AmountVnd > 0) &&
                    link.Transactions.Sum(x => x.AmountVnd) == order.AmountVnd;
                var paidAt = link.Transactions.Count > 0 ? link.Transactions.Max(x => x.PaidAt) : clock.UtcNow;
                if (!valid || paidAt > order.ExpiresAt)
                {
                    order.Status = SubscriptionOrderStatus.NeedsReview;
                    order.ReviewReason = valid ? "LATE_PAYMENT" : "PAYMENT_AMOUNT_MISMATCH";
                }
                else
                {
                    if (await SubscriptionGrant.ApplyAsync(order, subscriptions, clock.UtcNow, ct))
                    {
                        order.Status = SubscriptionOrderStatus.Paid;
                        order.PaidAt = paidAt;
                        order.ReviewReason = null;
                    }
                    else
                    {
                        // Money arrived but the plan the credits belong to ended meanwhile: an admin decides.
                        order.Status = SubscriptionOrderStatus.NeedsReview;
                        order.ReviewReason = "NO_ACTIVE_PLAN";
                    }
                }
            }
            else if (link.AmountPaid > 0)
            {
                order.Status = SubscriptionOrderStatus.NeedsReview;
                order.ReviewReason = "PARTIAL_OR_UNSETTLED_PAYMENT";
            }
            else if (order.Status != SubscriptionOrderStatus.NeedsReview)
            {
                order.Status = link.Status switch
                {
                    "CANCELLED" => SubscriptionOrderStatus.Cancelled,
                    "EXPIRED" => SubscriptionOrderStatus.Expired,
                    _ when order.Status is SubscriptionOrderStatus.Cancelled or SubscriptionOrderStatus.Expired => order.Status,
                    _ => SubscriptionOrderStatus.Pending
                };
            }
        }
        await uow.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return order;
    }

    private async Task<OrderDto> MapAsync(SubscriptionOrder order, CancellationToken ct)
    {
        var periods = await subscriptions.GetByOrderIdsAsync([order.SubscriptionOrderId], ct);
        return Map(order, periods.SingleOrDefault());
    }

    private static OrderDto Map(SubscriptionOrder x, TeacherSubscription? period) => new(x.SubscriptionOrderId, x.TeacherId, x.PlanCode.ToString(),
        x.AmountVnd, x.DurationMonths, x.Status.ToString(), x.OrderCode, x.CheckoutUrl, x.CreatedAt, x.ExpiresAt, x.PaidAt, x.ReviewReason,
        x.Payments.Select(p => new SubscriptionPaymentDto(p.Reference, p.AmountVnd, p.Currency, p.PaidAt)).ToList(),
        period?.StartsAt, period?.EndsAt);
}
