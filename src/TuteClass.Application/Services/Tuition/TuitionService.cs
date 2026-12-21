using Microsoft.Extensions.Logging;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.Validation;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Tuition.Models;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Schedules;
using TuteClass.Domain.Entities.Tuition;
using TuteClass.Domain.Enums;
using System.Security.Cryptography;
using System.Text.Json;
using TuteClass.Application.Services.Tuition.Validators;

namespace TuteClass.Application.Services.Tuition;

public sealed class TuitionService(ITuitionRepository repository, IUserRepository users,
    ICurrentUser currentUser, IUnitOfWork unitOfWork, IDateTime clock,
    INotificationRealtimePublisher realtime, ILogger<TuitionService> logger) : ITuitionService
{
    private Guid UserId => currentUser.IsAuthenticated && currentUser.UserId.HasValue
        ? currentUser.UserId.Value : throw new UnauthorizedException();

    public async Task<IReadOnlyList<TuitionInvoiceDto>> ListAsync(Guid? classId, CancellationToken ct)
    {
        foreach (var id in await repository.GetAccessibleClassIdsAsync(UserId, classId, ct))
            await EnsureAutomaticInvoicesAsync(id, ct);
        var invoices = await repository.ListAsync(UserId, classId, ct);
        return invoices.Select(i => new TuitionInvoiceDto(i.InvoiceId, i.ClassId, i.Class.ClassName,
            i.StudentId, i.Student.User.FullName, i.Month, i.Year, i.PeriodMonths, i.AdjustedAmount ?? i.Amount, i.DueDate,
            i.Status, i.Status is "Unpaid" or "Pending" && i.DueDate < clock.UtcNow, i.FeeType, i.UnitAmount, i.Units,
            i.TuitionPayments.OrderByDescending(p => p.CreatedAt).Select(p => new TuitionPaymentDto(
                p.PaymentId, p.PaymentMethod, p.Status, p.CreatedAt, p.ReviewedAt,
                p.ReportedByUserId, p.ReviewedByUserId, p.BankBin, p.BankAccountNumber,
                p.BankAccountHolderName, p.TransferContent)).ToList(), i.PeriodStart, i.PeriodEnd,
            i.PeriodNumber, i.CycleSessions, i.ReviewDeadline, i.PublishedAt,
            i.Sessions.OrderBy(s => s.StartDateTime).Select(s => new TuitionSessionDto(s.SessionId, s.StartDateTime, s.UnitAmount)).ToList())).ToList();
    }

    public async Task ReconcileAsync(CancellationToken ct)
    {
        foreach (var id in await repository.GetBillingClassIdsAsync(ct))
        {
            unitOfWork.ClearTrackedChanges();
            try { await EnsureAutomaticInvoicesAsync(id, ct, true); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex) { logger.LogWarning(ex, "Tuition reconciliation failed for ClassId={ClassId}", id); }
        }
    }

    private async Task EnsureAutomaticInvoicesAsync(Guid classId, CancellationToken ct, bool background = false)
    {
        await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            await repository.LockClassAsync(classId, token);
            var classroom = await repository.GetClassAsync(classId, token);
            if (classroom is null) return;
            // Recheck access after taking the lock: membership may have changed since the list query.
            if (!background && classroom.Teacher.UserId != UserId && !classroom.ClassStudents.Any(s =>
                s.Student.UserId == UserId && s.Status is "Active" or "Left" or "Removed")) return;
            if (classroom.FeeType == "PerSession")
            {
                // Older per-session classes may predate review cycles. Start tracking
                // from today so already issued sessions are not billed a second time.
                if (classroom.ClassSettings is { TuitionPerSessionPricing: false } settings)
                {
                    settings.TuitionPerSessionPricing = true;
                    settings.TuitionEffectiveFrom ??= DateTime.SpecifyKind(clock.UtcNow.AddHours(7).Date.AddHours(-7), DateTimeKind.Utc);
                }
                var invoices = await repository.GetClassInvoicesAsync(classId, token);
                var overrides = BuildOverrides(await repository.GetDateChangesAsync(classId, token));
                var result = SynchronizeCycles(classroom, invoices, clock.UtcNow, overrides);
                await repository.RemoveDraftInvoicesAsync(result.Removed, token);
                await repository.AddInvoicesAsync(result.Added, token);
                await unitOfWork.SaveChangesAsync(token);
                return;
            }
            if (classroom.FeeType == "Free" || classroom.FeeAmount <= 0) return;
            // Fee types are only Free, PerSession and Monthly (ClassFeeType).
            if (classroom.FeeType == "Monthly")
            {
                var invoices = await repository.GetClassInvoicesAsync(classId, token);
                var overrides = BuildOverrides(await repository.GetDateChangesAsync(classId, token));
                var result = SynchronizeMonthlyCycles(classroom, invoices, clock.UtcNow, overrides);
                await repository.RemoveDraftInvoicesAsync(result.Removed, token);
                await repository.AddInvoicesAsync(result.Added, token);
                await unitOfWork.SaveChangesAsync(token);
            }
        }, ct);
    }

    private static DateTime AdvanceMonths(DateTime start, int months) =>
        start.AddMonths(months);
    private static DateTime ToUtc(DateTime local) => DateTime.SpecifyKind(local.AddHours(-7), DateTimeKind.Utc);
    private static DateTime InvoiceEnd(TuitionInvoice invoice) => invoice.PeriodEnd == default
        ? ToUtc(AdvanceMonths(new DateTime(invoice.Year, invoice.Month, 1), invoice.PeriodMonths)) : invoice.PeriodEnd;

    internal sealed record PeriodDateOverride(Guid StudentId, Guid? InvoiceId, int? PeriodNumber, DateOnly StartDate, DateOnly? EndDate);

    private static IReadOnlyList<PeriodDateOverride> BuildOverrides(IReadOnlyList<TuitionDateChange>? changes)
    {
        if (changes is null || changes.Count == 0) return [];
        var list = new List<PeriodDateOverride>();
        var seenInvoices = new HashSet<(Guid StudentId, Guid InvoiceId)>();
        var seenPeriods = new HashSet<(Guid StudentId, int PeriodNumber)>();
        foreach (var change in changes.OrderByDescending(c => c.ChangedAt))
        {
            if (string.IsNullOrWhiteSpace(change.InvoiceChangesJson)) continue;
            try
            {
                using var doc = JsonDocument.Parse(change.InvoiceChangesJson);
                var root = doc.RootElement;
                if (root.ValueKind != JsonValueKind.Object) continue;
                if (!root.TryGetProperty("Scope", out var scopeEl) || scopeEl.GetString() != "Period") continue;
                Guid? invoiceId = root.TryGetProperty("TargetInvoiceId", out var invEl) && invEl.ValueKind == JsonValueKind.String
                    && Guid.TryParse(invEl.GetString(), out var parsedId) ? parsedId : null;
                int? periodNumber = root.TryGetProperty("PeriodNumber", out var numEl) && numEl.ValueKind == JsonValueKind.Number
                    && numEl.TryGetInt32(out var parsedNum) ? parsedNum : null;
                if (invoiceId.HasValue && !seenInvoices.Add((change.StudentId, invoiceId.Value))) continue;
                if (!invoiceId.HasValue && periodNumber.HasValue && !seenPeriods.Add((change.StudentId, periodNumber.Value))) continue;
                if (invoiceId.HasValue && periodNumber.HasValue) seenPeriods.Add((change.StudentId, periodNumber.Value));
                list.Add(new PeriodDateOverride(change.StudentId, invoiceId, periodNumber, change.StartDate, change.EndDate));
            }
            catch (JsonException)
            {
                // Ignore legacy/non-period audit records.
            }
        }
        return list;
    }

    private static PeriodDateOverride? FindOverride(IReadOnlyList<PeriodDateOverride>? overrides, Guid studentId, Guid? invoiceId, int periodNumber)
    {
        if (overrides is null || overrides.Count == 0) return null;
        if (invoiceId.HasValue)
        {
            var byId = overrides.FirstOrDefault(o => o.StudentId == studentId && o.InvoiceId == invoiceId.Value);
            if (byId is not null) return byId;
        }
        return overrides.FirstOrDefault(o => o.StudentId == studentId && o.PeriodNumber == periodNumber);
    }

    private static bool IsOpenInvoice(TuitionInvoice invoice, DateTime now) =>
        TuitionInvoiceStatus.IsUnpublished(invoice.Status)
        && !(invoice.Status == TuitionInvoiceStatus.Review && invoice.ReviewDeadline.HasValue && invoice.ReviewDeadline.Value <= now);

    private static DateOnly InclusivePeriodEnd(TuitionInvoice invoice) =>
        invoice.FeeType == "Monthly"
            ? DateOnly.FromDateTime(LocalDate(invoice.PeriodEnd.AddTicks(-1)))
            : DateOnly.FromDateTime(LocalDate(invoice.PeriodEnd));

    private static DateOnly? LatestPublishedDate(IEnumerable<TuitionInvoice> published)
    {
        var list = published.ToList();
        if (list.Count == 0) return null;
        return list.Select(i => i.Sessions.Count > 0
            ? DateOnly.FromDateTime(LocalDate(i.Sessions.Max(s => s.StartDateTime)))
            : InclusivePeriodEnd(i)).Max();
    }

    internal static (List<TuitionInvoice> Added, List<TuitionInvoice> Removed) SynchronizeMonthlyCycles(
        ClassEntity classroom, IReadOnlyList<TuitionInvoice> existing, DateTime now,
        IReadOnlyList<PeriodDateOverride>? overrides = null)
    {
        var added = new List<TuitionInvoice>();
        var removed = new List<TuitionInvoice>();
        if (classroom.FeeType != "Monthly" || classroom.FeeAmount <= 0)
            return (added, existing.Where(i => TuitionInvoiceStatus.IsUnpublished(i.Status)).ToList());

        var settings = classroom.ClassSettings;
        var firstStart = settings?.TuitionStartDate?.ToDateTime(TimeOnly.MinValue)
            ?? new DateTime(Math.Max(2000, classroom.CreatedAt.AddHours(7).Year), settings?.TuitionStartMonth ?? 1, 1);
        var cycleMonths = Math.Clamp(settings?.TuitionCycleMonths ?? 1, 1, 120);
        var firstEnd = settings?.TuitionEndDate?.ToDateTime(TimeOnly.MinValue).AddDays(1)
            ?? firstStart.AddMonths(cycleMonths);
        if (firstEnd <= firstStart) return (added, existing.Where(i => TuitionInvoiceStatus.IsUnpublished(i.Status)).ToList());

        foreach (var member in classroom.ClassStudents.Where(m => m.Status is "Active" or "Left" or "Removed"))
        {
            var studentInvoices = existing.Where(i => i.StudentId == member.StudentId).ToList();
            var published = studentInvoices.Where(i => !TuitionInvoiceStatus.IsUnpublished(i.Status)).ToList();
            var drafts = studentInvoices.Where(i => TuitionInvoiceStatus.IsUnpublished(i.Status))
                .OrderBy(i => i.PeriodNumber).ToList();
            var final = member.Status != "Active" || classroom.Status is "Completed" or "Cancelled";
            var memberStart = member.TuitionStartDate?.ToDateTime(TimeOnly.MinValue) ?? LocalDate(member.JoinedAt);
            var memberEnd = member.TuitionEndDate?.ToDateTime(TimeOnly.MinValue).AddDays(1)
                ?? (member.Status != "Active" ? LocalDate(member.UpdatedAt ?? now).AddDays(1) : DateTime.MaxValue);
            final |= member.TuitionEndDate.HasValue && memberEnd <= LocalDate(now).AddDays(1);

            var periods = new List<(DateTime Start, DateTime End, List<ClassSession> Sessions, bool HasOverride, TuitionInvoice? BoundDraft)>();
            var ordinal = published.Select(i => i.PeriodNumber).DefaultIfEmpty(0).Max();
            var consumedSessionIds = new HashSet<Guid>();
            var usedDrafts = new HashSet<TuitionInvoice>();

            // First handle any existing drafts that carry an explicit teacher date override.
            foreach (var draft in drafts)
            {
                var ov = FindOverride(overrides, member.StudentId, draft.InvoiceId, draft.PeriodNumber);
                if (ov is null) continue;
                var ovStart = ov.StartDate.ToDateTime(TimeOnly.MinValue);
                var ovEnd = ov.EndDate?.ToDateTime(TimeOnly.MinValue).AddDays(1)
                    ?? (draft.PeriodEnd != default ? LocalDate(draft.PeriodEnd) : ovStart.AddMonths(cycleMonths));
                if (ovEnd <= ovStart) ovEnd = ovStart.AddDays(1);
                var sessions = classroom.ClassSessions.Where(s => IsCompletedSession(s, now)
                    && LocalDate(s.StartDateTime) >= ovStart && LocalDate(s.StartDateTime) < ovEnd
                    && !consumedSessionIds.Contains(s.SessionId)
                    && !published.Any(i => i.Sessions.Any(x => x.SessionId == s.SessionId)
                        || (i.Sessions.Count == 0 && s.StartDateTime >= i.PeriodStart && s.StartDateTime < i.PeriodEnd)))
                    .OrderBy(s => s.StartDateTime).ThenBy(s => s.SessionId).ToList();
                foreach (var s in sessions) consumedSessionIds.Add(s.SessionId);
                usedDrafts.Add(draft);
                periods.Add((ovStart, ovEnd, sessions, true, draft));
            }

            // Check if a new override exists for the next period without an existing draft.
            var nextOrdinalPreview = ordinal + 1;
            var newPeriodOv = FindOverride(overrides, member.StudentId, null, nextOrdinalPreview);
            if (newPeriodOv is not null && !usedDrafts.Any(d => d.PeriodNumber == nextOrdinalPreview))
            {
                var ovStart = newPeriodOv.StartDate.ToDateTime(TimeOnly.MinValue);
                var ovEnd = newPeriodOv.EndDate?.ToDateTime(TimeOnly.MinValue).AddDays(1) ?? ovStart.AddMonths(cycleMonths);
                if (ovEnd <= ovStart) ovEnd = ovStart.AddDays(1);
                var sessions = classroom.ClassSessions.Where(s => IsCompletedSession(s, now)
                    && LocalDate(s.StartDateTime) >= ovStart && LocalDate(s.StartDateTime) < ovEnd
                    && !consumedSessionIds.Contains(s.SessionId)
                    && !published.Any(i => i.Sessions.Any(x => x.SessionId == s.SessionId)
                        || (i.Sessions.Count == 0 && s.StartDateTime >= i.PeriodStart && s.StartDateTime < i.PeriodEnd)))
                    .OrderBy(s => s.StartDateTime).ThenBy(s => s.SessionId).ToList();
                foreach (var s in sessions) consumedSessionIds.Add(s.SessionId);
                periods.Add((ovStart, ovEnd, sessions, true, null));
            }

            var remainingDrafts = drafts.Where(d => !usedDrafts.Contains(d)).ToList();
            var overrideWindows = periods.Where(p => p.HasOverride).Select(p => (p.Start, p.End)).ToList();
            var defaultPeriods = new List<(DateTime Start, DateTime End, List<ClassSession> Sessions)>();
            // The first period is the teacher's chosen range; every later period starts exactly where
            // the previous one ended and lasts one cycle, so periods never leave gaps or overlap.
            for (var cycleIndex = 0; ; cycleIndex++)
            {
                var start = cycleIndex == 0 ? firstStart : firstEnd.AddMonths((cycleIndex - 1) * cycleMonths);
                if (start >= memberEnd || start > LocalDate(now)) break;
                var end = firstEnd.AddMonths(cycleIndex * cycleMonths);
                var boundedStart = start > memberStart ? start : memberStart;
                var boundedEnd = end < memberEnd ? end : memberEnd;
                // Do not recreate a default draft for a cycle already customized by the teacher.
                if (overrideWindows.Any(w => w.Start < boundedEnd && boundedStart < w.End)) continue;
                var sessions = classroom.ClassSessions.Where(s => IsCompletedSession(s, now)
                    && LocalDate(s.StartDateTime) >= boundedStart && LocalDate(s.StartDateTime) < boundedEnd
                    && !consumedSessionIds.Contains(s.SessionId)
                    && !published.Any(i => i.Sessions.Any(x => x.SessionId == s.SessionId)
                        || (i.Sessions.Count == 0 && s.StartDateTime >= i.PeriodStart && s.StartDateTime < i.PeriodEnd)))
                    .OrderBy(s => s.StartDateTime).ThenBy(s => s.SessionId).ToList();
                if (sessions.Count > 0) defaultPeriods.Add((boundedStart, boundedEnd, sessions));
            }

            for (var index = 0; index < defaultPeriods.Count; index++)
            {
                var dp = defaultPeriods[index];
                var draft = index < remainingDrafts.Count ? remainingDrafts[index] : null;
                if (draft is not null) usedDrafts.Add(draft);
                periods.Add((dp.Start, dp.End, dp.Sessions, false, draft));
            }

            foreach (var (periodStart, periodEnd, sessions, hasOverride, boundDraft) in periods.OrderBy(p => p.Start))
            {
                var invoice = boundDraft ?? new TuitionInvoice
                {
                    ClassId = classroom.ClassId, Class = classroom, StudentId = member.StudentId,
                    Student = member.Student, Status = TuitionInvoiceStatus.Draft
                };
                if (boundDraft is null) added.Add(invoice);
                var ids = sessions.Select(s => s.SessionId).ToHashSet();
                foreach (var obsolete in invoice.Sessions.Where(s => !ids.Contains(s.SessionId)).ToList())
                    invoice.Sessions.Remove(obsolete);
                foreach (var session in sessions)
                {
                    var detail = invoice.Sessions.SingleOrDefault(s => s.SessionId == session.SessionId);
                    if (detail is null)
                    {
                        detail = new TuitionInvoiceSession { InvoiceId = invoice.InvoiceId, SessionId = session.SessionId };
                        invoice.Sessions.Add(detail);
                    }
                    detail.StartDateTime = session.StartDateTime;
                    detail.UnitAmount = classroom.FeeAmount;
                }
                invoice.PeriodStart = ToUtc(periodStart);
                invoice.PeriodEnd = ToUtc(periodEnd);
                invoice.Month = periodStart.Month; invoice.Year = periodStart.Year;
                invoice.PeriodNumber = ++ordinal; invoice.PeriodMonths = cycleMonths;
                invoice.CycleSessions = 0; invoice.FeeType = classroom.FeeType;
                invoice.UnitAmount = classroom.FeeAmount; invoice.Units = sessions.Count;
                invoice.Amount = decimal.Round(classroom.FeeAmount * sessions.Count, 0, MidpointRounding.AwayFromZero);
                if (invoice.Amount > 9999999999m) throw new BadRequestException("Số tiền học phí vượt giới hạn.");
                // Teacher-adjusted cycles remain unpublished (Draft / Review) for review instead of auto-publishing.
                if (hasOverride)
                {
                    if (invoice.Status == TuitionInvoiceStatus.Review && invoice.ReviewDeadline.HasValue && invoice.ReviewDeadline.Value > now)
                    {
                        // Keep active Review countdown.
                    }
                    else
                    {
                        invoice.Status = TuitionInvoiceStatus.Draft;
                        invoice.ReviewDeadline = null;
                    }
                }
                else if (!final && periodEnd > LocalDate(now))
                {
                    invoice.Status = TuitionInvoiceStatus.Draft;
                    invoice.ReviewDeadline = null;
                }
                else
                {
                    invoice.Status = TuitionInvoiceStatus.Unpaid;
                    invoice.PublishedAt ??= now;
                    invoice.DueDate = ToUtc(periodEnd).AddDays(7);
                }
            }
            removed.AddRange(drafts.Where(d => !usedDrafts.Contains(d)));
        }
        return (added, removed);
    }

    public async Task<TuitionCheckoutDto> CheckoutAsync(Guid invoiceId, CancellationToken ct)
    {
        var invoice = await StudentInvoiceAsync(invoiceId, false, ct);
        EnsureUnpaid(invoice);
        return BuildCheckout(invoice);
    }

    public async Task ReportTransferAsync(Guid invoiceId, ReportTransferInput input, CancellationToken ct)
    {
        await new Validators.ReportTransferInputValidator().ValidateAndThrowAppAsync(input, ct);
        await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var invoice = await StudentInvoiceAsync(invoiceId, true, token);
            EnsureUnpaid(invoice);
            var checkout = BuildCheckout(invoice);
            if (checkout.BankBin != input.BankBin || checkout.AccountNumber != input.AccountNumber || checkout.AccountHolder != input.AccountHolder)
                throw new ConflictException("Giáo viên đã thay đổi tài khoản nhận tiền. Vui lòng đóng và mở lại QR, kiểm tra với giáo viên nếu đã chuyển tiền.");
            invoice.Status = "Pending";
            var payment = new TuitionPayment { InvoiceId = invoiceId, Amount = invoice.AdjustedAmount ?? invoice.Amount,
                PaymentMethod = "VietQR", Status = "Pending", ReportedByUserId = UserId,
                BankBin = checkout.BankBin, BankAccountNumber = checkout.AccountNumber,
                BankAccountHolderName = checkout.AccountHolder, TransferContent = checkout.QrTransferContent,
                Note = checkout.TransferContent };
            invoice.TuitionPayments.Add(payment);
            await repository.AddPaymentAsync(payment, token);
            await unitOfWork.SaveChangesAsync(token);
        }, ct);
        var updated = await repository.GetInvoiceAsync(invoiceId, false, ct);
        if (updated is not null) await NotifyAsync(updated.ClassId, [updated.Student.UserId, updated.Class.Teacher.UserId]);
    }

    public async Task ReviewAsync(Guid invoiceId, bool received, CancellationToken ct)
    {
        await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var invoice = await TeacherInvoiceAsync(invoiceId, token);
            var payment = invoice.TuitionPayments.SingleOrDefault(p => p.Status == "Pending");
            if (invoice.Status != "Pending" || payment is null)
                throw new ConflictException("Khoản thu không còn chờ xác nhận. Vui lòng tải lại.");
            payment.Status = received ? "Confirmed" : "Rejected";
            payment.ReviewedByUserId = UserId;
            payment.ReviewedAt = clock.UtcNow;
            if (received) payment.PaidAt = clock.UtcNow;
            invoice.Status = received ? "Paid" : "Unpaid";
            await unitOfWork.SaveChangesAsync(token);
        }, ct);
        var updated = await repository.GetInvoiceAsync(invoiceId, false, ct);
        if (updated is not null) await NotifyAsync(updated.ClassId, [updated.Student.UserId, updated.Class.Teacher.UserId]);
    }

    public async Task ReceiveCashAsync(Guid invoiceId, CancellationToken ct)
    {
        await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var invoice = await TeacherInvoiceAsync(invoiceId, token);
            EnsureUnpaid(invoice);
            var payment = new TuitionPayment { InvoiceId = invoiceId, Amount = invoice.AdjustedAmount ?? invoice.Amount,
                PaymentMethod = "Cash", Status = "Confirmed", PaidAt = clock.UtcNow,
                ReportedByUserId = UserId, ReviewedByUserId = UserId, ReviewedAt = clock.UtcNow };
            invoice.TuitionPayments.Add(payment);
            await repository.AddPaymentAsync(payment, token);
            invoice.Status = "Paid";
            await unitOfWork.SaveChangesAsync(token);
        }, ct);
        var updated = await repository.GetInvoiceAsync(invoiceId, false, ct);
        if (updated is not null) await NotifyAsync(updated.ClassId, [updated.Student.UserId, updated.Class.Teacher.UserId]);
    }

    public async Task ChangeDueDateAsync(Guid invoiceId, DateOnly dueDate, CancellationToken ct)
    {
        await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var invoice = await TeacherInvoiceAsync(invoiceId, token);
            if (invoice.Status != "Unpaid")
                throw new ConflictException("Chỉ sửa hạn nộp khi khoản đã phát hành và học sinh chưa nộp.");
            var endOfDay = dueDate.ToDateTime(TimeOnly.MinValue).AddDays(1).AddTicks(-1);
            invoice.DueDate = DateTime.SpecifyKind(endOfDay.AddHours(-7), DateTimeKind.Utc);
            await unitOfWork.SaveChangesAsync(token);
        }, ct);
        var updated = await repository.GetInvoiceAsync(invoiceId, false, ct);
        if (updated is not null) await NotifyAsync(updated.ClassId, [updated.Student.UserId, updated.Class.Teacher.UserId]);
    }

    private async Task<ClassEntity> TeacherClassAsync(Guid classId, CancellationToken ct)
    {
        var classroom = await repository.GetClassAsync(classId, ct) ?? throw new NotFoundException("Không tìm thấy lớp.");
        if (classroom.Teacher.UserId != UserId) throw new ForbiddenException("Bạn không quản lý lớp này.");
        return classroom;
    }

    private async Task<TuitionInvoice> TeacherInvoiceAsync(Guid id, CancellationToken ct)
    {
        var snapshot = await repository.GetInvoiceAsync(id, false, ct) ?? throw new NotFoundException("Không tìm thấy khoản thu.");
        await repository.LockClassAsync(snapshot.ClassId, ct);
        var invoice = await repository.GetInvoiceAsync(id, true, ct) ?? throw new NotFoundException("Không tìm thấy khoản thu.");
        if (invoice.Class.Teacher.UserId != UserId) throw new ForbiddenException("Bạn không quản lý khoản thu này.");
        return invoice;
    }

    private async Task<TuitionInvoice> StudentInvoiceAsync(Guid id, bool forUpdate, CancellationToken ct)
    {
        if (forUpdate)
        {
            var snapshot = await repository.GetInvoiceAsync(id, false, ct) ?? throw new NotFoundException("Không tìm thấy khoản thu.");
            await repository.LockClassAsync(snapshot.ClassId, ct);
        }
        var invoice = await repository.GetInvoiceAsync(id, forUpdate, ct) ?? throw new NotFoundException("Không tìm thấy khoản thu.");
        var user = await users.GetByIdWithProfilesAsync(UserId, true, ct);
        if (user?.Role.RoleName != RoleNames.Student || user.StudentProfile?.StudentId != invoice.StudentId)
            throw new ForbiddenException("Bạn không có quyền thanh toán khoản thu này.");
        var classroom = await repository.GetClassAsync(invoice.ClassId, ct) ?? throw new NotFoundException("Không tìm thấy lớp.");
        if (!classroom.ClassStudents.Any(s => s.StudentId == invoice.StudentId && s.Status is "Active" or "Left" or "Removed"))
            throw new ForbiddenException("Bạn không còn là học sinh đang học trong lớp.");
        return invoice;
    }

    private async Task NotifyAsync(Guid classId, IEnumerable<Guid> recipients)
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            await Task.WhenAll(recipients.Distinct().Select(id => realtime.PublishTuitionChangedAsync(id, classId, timeout.Token)));
        }
        catch (Exception exception)
        {
            logger.LogWarning(exception, "Tuition realtime refresh failed for ClassId={ClassId}; clients will refresh by polling", classId);
        }
    }

    private void EnsureUnpaid(TuitionInvoice invoice)
    {
        if (invoice.Status != "Unpaid")
            throw new ConflictException("Khoản thu đang chờ xác nhận hoặc đã nộp. Vui lòng tải lại.");
        if (invoice.FeeType == "PerSession" && InvoiceEnd(invoice) > clock.UtcNow)
            throw new ConflictException("Học phí theo buổi chỉ thanh toán khi tháng/kỳ đã kết thúc.");
    }

    private static TuitionCheckoutDto BuildCheckout(TuitionInvoice invoice)
    {
        var teacher = invoice.Class.Teacher;
        var bank = TuitionBanks.Find(teacher.BankName);
        if (bank is null || string.IsNullOrWhiteSpace(teacher.BankAccountNumber) || string.IsNullOrWhiteSpace(teacher.BankAccountHolderName))
            throw new BadRequestException("Giáo viên chưa cấu hình đầy đủ tài khoản ngân hàng nhận học phí.");
        var classCode = Compact(invoice.Class.ClassName);
        if (classCode.Length == 0) classCode = "Lop";
        var studentName = Compact(string.Join("", invoice.Student.User.FullName
            .Split(' ', StringSplitOptions.RemoveEmptyEntries).TakeLast(2)));
        if (studentName.Length == 0) studentName = "HS";
        var period = invoice.FeeType != "PerSession" && invoice.PeriodMonths == 1
            ? $"T{invoice.Month}/{invoice.Year}" : $"Ky{invoice.PeriodNumber}/{invoice.Year}";
        // Reserve the period and both separators; shorten names only when required by VietQR.
        var available = 25 - period.Length - 2;
        var nameLength = Math.Min(studentName.Length, Math.Max(2, available - Math.Min(classCode.Length, available / 2)));
        var classLength = Math.Min(classCode.Length, available - nameLength);
        classCode = classCode.Length <= classLength ? classCode
            : classCode[..(classLength - 2)] + classCode[^2..];
        studentName = studentName[..nameLength];
        var content = $"{classCode}-{period}-{studentName}";
        var holder = Ascii(teacher.BankAccountHolderName);
        var amount = invoice.AdjustedAmount ?? invoice.Amount;
        var url = $"https://img.vietqr.io/image/{bank.Bin}-{teacher.BankAccountNumber}-compact2.png?amount={amount.ToString("0", CultureInfo.InvariantCulture)}&addInfo={Uri.EscapeDataString(content)}&accountName={Uri.EscapeDataString(holder)}";
        return new TuitionCheckoutDto(invoice.InvoiceId, bank.Bin, bank.Name, teacher.BankAccountNumber,
            teacher.BankAccountHolderName, amount, content, url, content);
    }

    private static string Compact(string value) => Regex.Replace(new string(value.Replace('đ', 'd').Replace('Đ', 'D')
        .Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray()),
        "[^A-Za-z0-9]", "");

    private static string Ascii(string value) => Regex.Replace(new string(value.Replace('đ', 'd').Replace('Đ', 'D')
        .Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray())
        .ToUpperInvariant(), "[^A-Z0-9 ]", "");

    public async Task<TuitionDatesDto> GetDatesAsync(Guid classId, Guid studentId, CancellationToken ct, Guid? invoiceId = null)
    {
        var classroom = await TeacherClassAsync(classId, ct);
        var member = classroom.ClassStudents.SingleOrDefault(s => s.StudentId == studentId)
            ?? throw new NotFoundException("Không tìm thấy học sinh trong lớp.");
        if (classroom.FeeType == "Free")
        {
            var fallbackStart = member.TuitionStartDate ?? DateOnly.FromDateTime(LocalDate(member.JoinedAt));
            return new(fallbackStart, member.TuitionEndDate, fallbackStart, fallbackStart, 1, false,
                "Lớp miễn phí không phát sinh học phí để điều chỉnh.", null, null, null, null, classroom.FeeType);
        }

        var now = clock.UtcNow;
        var mine = (await repository.GetClassInvoicesAsync(classId, ct))
            .Where(i => i.StudentId == studentId)
            .OrderBy(i => i.PeriodNumber)
            .ToList();
        var overrides = BuildOverrides(await repository.GetDateChangesAsync(classId, ct));

        TuitionInvoice? target = invoiceId.HasValue
            ? (mine.SingleOrDefault(i => i.InvoiceId == invoiceId.Value)
                ?? throw new NotFoundException("Không tìm thấy khoản học phí của học sinh trong lớp."))
            : mine.LastOrDefault(i => IsOpenInvoice(i, now));

        if (target is not null)
        {
            var editable = IsOpenInvoice(target, now);
            var priorPublished = mine.Where(i => !IsOpenInvoice(i, now) && i.PeriodNumber < target.PeriodNumber);
            var minStartDate = LatestPublishedDate(priorPublished)?.AddDays(1);
            var ov = FindOverride(overrides, studentId, target.InvoiceId, target.PeriodNumber);
            var start = ov?.StartDate ?? (target.PeriodStart != default
                ? DateOnly.FromDateTime(LocalDate(target.PeriodStart))
                : (member.TuitionStartDate ?? DateOnly.FromDateTime(LocalDate(member.JoinedAt))));
            DateOnly? end = ov is not null
                ? ov.EndDate
                : (target.PeriodEnd != default ? InclusivePeriodEnd(target) : member.TuitionEndDate);
            return new(start, end, start, minStartDate ?? start, target.PeriodNumber, editable,
                editable ? null : "Chỉ được điều chỉnh ngày tính học phí khi khoản thu chưa phát hành.",
                end, minStartDate, target.InvoiceId, target.Status, classroom.FeeType);
        }

        var cycle = CurrentCycle(classroom, member, mine, now);
        var lastPublished = LatestPublishedDate(mine.Where(i => !IsOpenInvoice(i, now)));
        var nextMinStart = lastPublished?.AddDays(1);
        return new(cycle.StartDate, member.TuitionEndDate, cycle.StartDate, nextMinStart ?? cycle.StartDate,
            cycle.Number, true, null, member.TuitionEndDate, nextMinStart, null, null, classroom.FeeType);
    }

    private sealed record CycleInfo(DateOnly StartDate, DateOnly MinEndDate, int Number, bool IsOpen);

    /// <summary>
    /// The student's current billing cycle: the invoice still open to changes (Draft, or Review with time left),
    /// otherwise the cycle that starts after the last published invoice.
    /// </summary>
    private static CycleInfo CurrentCycle(ClassEntity classroom, ClassStudent member, IEnumerable<TuitionInvoice> invoices, DateTime now)
    {
        var memberStart = member.TuitionStartDate ?? DateOnly.FromDateTime(LocalDate(member.JoinedAt));
        var mine = invoices.Where(i => i.StudentId == member.StudentId).OrderBy(i => i.PeriodNumber).ToList();
        var open = mine.LastOrDefault(i => TuitionInvoiceStatus.IsUnpublished(i.Status)
            && !(i.Status == TuitionInvoiceStatus.Review && i.ReviewDeadline.HasValue && i.ReviewDeadline.Value <= now));
        if (open is not null)
        {
            var start = DateOnly.FromDateTime(LocalDate(open.PeriodStart));
            return new(start, start, open.PeriodNumber, true);
        }

        var published = mine.Where(i => !TuitionInvoiceStatus.IsUnpublished(i.Status)
            || i.Status == TuitionInvoiceStatus.Review).ToList();
        DateOnly? lastBilled = published.Count == 0 ? null : published
            .Select(i => i.Sessions.Count > 0
                ? DateOnly.FromDateTime(LocalDate(i.Sessions.Max(s => s.StartDateTime)))
                : DateOnly.FromDateTime(LocalDate(i.PeriodEnd)))
            .Max();
        var after = lastBilled?.AddDays(1) ?? memberStart;
        var next = classroom.ClassSessions.Where(s => s.Status != "Cancelled")
            .Select(s => DateOnly.FromDateTime(LocalDate(s.StartDateTime)))
            .Where(d => d >= after && d >= memberStart).DefaultIfEmpty(after).Min();
        var number = published.Select(i => i.PeriodNumber).DefaultIfEmpty(0).Max() + 1;
        return new(next, lastBilled ?? memberStart, number, false);
    }

    public async Task<TuitionDatesPreview> ChangeDatesAsync(Guid classId, Guid studentId, TuitionDatesInput input, bool preview, CancellationToken ct)
    {
        await new TuitionDatesInputValidator().ValidateAndThrowAppAsync(input, ct);
        TuitionDatesPreview result = null!;
        await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            await repository.LockClassAsync(classId, token);
            var classroom = await TeacherClassAsync(classId, token);
            if (classroom.FeeType == "Free")
                throw new ConflictException("Lớp miễn phí không phát sinh học phí để điều chỉnh.");
            var member = classroom.ClassStudents.SingleOrDefault(s => s.StudentId == studentId)
                ?? throw new NotFoundException("Không tìm thấy học sinh trong lớp.");
            var now = clock.UtcNow;
            var originals = (await repository.GetClassInvoicesAsync(classId, token))
                .Where(i => i.StudentId == studentId)
                .OrderBy(i => i.PeriodNumber)
                .ToList();
            var existingOverrides = BuildOverrides(await repository.GetDateChangesAsync(classId, token));

            TuitionInvoice? target = input.InvoiceId.HasValue
                ? (originals.SingleOrDefault(i => i.InvoiceId == input.InvoiceId.Value)
                    ?? throw new NotFoundException("Không tìm thấy khoản học phí của học sinh trong lớp."))
                : originals.LastOrDefault(i => IsOpenInvoice(i, now));

            if (target is not null && !IsOpenInvoice(target, now))
                throw new ConflictException("Chỉ được điều chỉnh ngày tính học phí khi khoản thu chưa phát hành.");

            var targetPeriodNumber = target?.PeriodNumber
                ?? (originals.Where(i => !IsOpenInvoice(i, now)).Select(i => i.PeriodNumber).DefaultIfEmpty(0).Max() + 1);
            var priorPublished = originals.Where(i => !IsOpenInvoice(i, now) && i.PeriodNumber < targetPeriodNumber);
            var minStartDate = LatestPublishedDate(priorPublished)?.AddDays(1);
            if (minStartDate.HasValue && input.StartDate < minStartDate.Value)
                throw new BadRequestException($"Ngày bắt đầu không được trước ngày kế tiếp của kỳ đã phát hành ({minStartDate.Value:dd/MM/yyyy}).");
            if (input.EndDate.HasValue && input.EndDate.Value < input.StartDate)
                throw new BadRequestException("Ngày học cuối không được trước ngày bắt đầu.");

            var previousStart = target is not null && target.PeriodStart != default
                ? DateOnly.FromDateTime(LocalDate(target.PeriodStart))
                : (member.TuitionStartDate ?? DateOnly.FromDateTime(LocalDate(member.JoinedAt)));
            var previousEnd = target is not null && target.PeriodEnd != default
                ? InclusivePeriodEnd(target)
                : member.TuitionEndDate;

            var invoices = originals.Select(CloneInvoice).ToList();
            var previous = originals.ToDictionary(i => i.InvoiceId, i => new { Amount = i.AdjustedAmount ?? i.Amount, Ids = i.Sessions.Select(s => s.SessionId).ToHashSet() });

            // Apply override strictly for this student's target unpublished cycle without mutating ClassStudent or published invoices.
            var newOverride = new PeriodDateOverride(studentId, target?.InvoiceId, targetPeriodNumber, input.StartDate, input.EndDate);
            var simOverrides = existingOverrides
                .Where(o => !(o.StudentId == studentId && ((target is not null && o.InvoiceId == target.InvoiceId) || o.PeriodNumber == targetPeriodNumber)))
                .Prepend(newOverride)
                .ToList();

            var simulatedClass = new ClassEntity
            {
                ClassId = classroom.ClassId, FeeType = classroom.FeeType, FeeAmount = classroom.FeeAmount,
                Status = classroom.Status, ClassSettings = classroom.ClassSettings, ClassSessions = classroom.ClassSessions,
                CreatedAt = classroom.CreatedAt,
                ClassStudents = [new ClassStudent
                {
                    StudentId = member.StudentId, Student = member.Student,
                    Status = member.Status, JoinedAt = member.JoinedAt, UpdatedAt = member.UpdatedAt,
                    TuitionStartDate = member.TuitionStartDate, TuitionEndDate = member.TuitionEndDate
                }]
            };
            var synchronized = classroom.FeeType == "Monthly"
                ? SynchronizeMonthlyCycles(simulatedClass, invoices, now, simOverrides)
                : SynchronizeCycles(simulatedClass, invoices, now, simOverrides);
            var planned = invoices.Except(synchronized.Removed).Concat(synchronized.Added).OrderBy(i => i.PeriodNumber).ToList();

            var changes = new List<TuitionDateInvoicePreview>();
            foreach (var item in planned.Concat(synchronized.Removed))
            {
                var before = previous.GetValueOrDefault(item.InvoiceId);
                HashSet<Guid> afterIds = synchronized.Removed.Contains(item) ? [] : item.Sessions.Select(s => s.SessionId).ToHashSet();
                HashSet<Guid> beforeIds = before?.Ids ?? [];
                var amount = synchronized.Removed.Contains(item) ? 0 : item.AdjustedAmount ?? item.Amount;
                if (before?.Amount == amount && beforeIds.SetEquals(afterIds)) continue;
                changes.Add(new(item.InvoiceId, before?.Amount ?? 0, amount, afterIds.Except(beforeIds).Count(), beforeIds.Except(afterIds).Count()));
            }
            // New invoice IDs are generated at persistence time; hash stable period and session data instead.
            var serialized = JsonSerializer.Serialize(new
            {
                Scope = "Period",
                TargetInvoiceId = target?.InvoiceId,
                PeriodNumber = targetPeriodNumber,
                input.StartDate,
                input.EndDate,
                input.Reason,
                Before = originals.OrderBy(i => i.PeriodNumber).Select(i => new { i.InvoiceId, i.Status, i.Amount, i.AdjustedAmount, i.ReviewDeadline,
                    Sessions = i.Sessions.Select(s => s.SessionId).Order() }),
                After = planned.Select(i => new { i.PeriodNumber, i.Status, i.Amount, i.AdjustedAmount, i.PeriodStart, i.PeriodEnd,
                    Sessions = i.Sessions.Select(s => s.SessionId).Order() })
            });
            var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(serialized)));
            result = new(fingerprint, changes);
            if (preview) return;
            if (input.ExpectedFingerprint != fingerprint) throw new ConflictException("Dữ liệu đã thay đổi. Vui lòng xem trước lại.");
            await repository.AddDateChangeAsync(new TuitionDateChange
            {
                ClassId = classId, StudentId = studentId,
                ChangedByUserId = UserId, ChangedAt = now, Reason = input.Reason.Trim(),
                PreviousStartDate = previousStart, PreviousEndDate = previousEnd,
                StartDate = input.StartDate, EndDate = input.EndDate,
                InvoiceChangesJson = serialized
            }, token);
            foreach (var orig in originals.Where(i => !synchronized.Removed.Any(r => r.InvoiceId == i.InvoiceId)))
                ApplyInvoice(orig, planned.Single(i => i.InvoiceId == orig.InvoiceId));
            await repository.RemoveDraftInvoicesAsync(originals.Where(i => synchronized.Removed.Any(r => r.InvoiceId == i.InvoiceId)).ToList(), token);
            foreach (var added in synchronized.Added) added.Class = classroom;
            await repository.AddInvoicesAsync(synchronized.Added, token);
            await unitOfWork.SaveChangesAsync(token);
        }, ct);
        return result;
    }

    public async Task<IReadOnlyList<TuitionSettingsPreviewRow>> PreviewSettingsAsync(Guid classId, TuitionSettingsPreviewInput input, CancellationToken ct)
    {
        await new TuitionSettingsPreviewInputValidator().ValidateAndThrowAppAsync(input, ct);
        var classroom = await TeacherClassAsync(classId, ct);
        var invoices = await repository.GetClassInvoicesAsync(classId, ct);
        var before = invoices.Where(i => TuitionInvoiceStatus.IsUnpublished(i.Status))
            .GroupBy(i => i.StudentId).ToDictionary(g => g.Key, g => g.Sum(i => i.Amount));
        classroom.FeeType = input.FeeType; classroom.FeeAmount = input.FeeAmount;
        classroom.ClassSettings ??= new TuteClass.Domain.Entities.Classes.ClassSettings { ClassId = classId };
        if (!classroom.ClassSettings.TuitionPerSessionPricing) classroom.ClassSettings.TuitionEffectiveFrom =
            DateTime.SpecifyKind(clock.UtcNow.AddHours(7).Date.AddHours(-7), DateTimeKind.Utc);
        classroom.ClassSettings.TuitionCycleSessions = input.CycleSessions;
        var result = SynchronizeCycles(classroom, invoices, clock.UtcNow);
        return invoices.Except(result.Removed).Where(i => TuitionInvoiceStatus.IsUnpublished(i.Status)).Concat(result.Added)
            .GroupBy(i => i.StudentId).Select(g => new TuitionSettingsPreviewRow(g.First().Student.User.FullName,
                before.GetValueOrDefault(g.Key), g.Sum(i => i.Amount), g.Sum(i => i.Units), g.First().Status)).ToList();
    }
    private static TuitionInvoice CloneInvoice(TuitionInvoice source)
    {
        var clone = new TuitionInvoice { InvoiceId = source.InvoiceId, ClassId = source.ClassId,
            StudentId = source.StudentId, Student = source.Student, Class = source.Class };
        ApplyInvoice(clone, source);
        return clone;
    }

    private static void ApplyInvoice(TuitionInvoice target, TuitionInvoice source)
    {
        target.Month = source.Month; target.Year = source.Year; target.PeriodMonths = source.PeriodMonths;
        target.PeriodStart = source.PeriodStart; target.PeriodEnd = source.PeriodEnd;
        target.PeriodNumber = source.PeriodNumber; target.CycleSessions = source.CycleSessions;
        target.FeeType = source.FeeType; target.UnitAmount = source.UnitAmount; target.Units = source.Units;
        target.Amount = source.Amount; target.AdjustedAmount = source.AdjustedAmount; target.Status = source.Status;
        target.DueDate = source.DueDate; target.ReviewDeadline = source.ReviewDeadline; target.PublishedAt = source.PublishedAt;
        var ids = source.Sessions.Select(s => s.SessionId).ToHashSet();
        foreach (var detail in target.Sessions.Where(s => !ids.Contains(s.SessionId)).ToList()) target.Sessions.Remove(detail);
        foreach (var detail in source.Sessions)
        {
            var existing = target.Sessions.SingleOrDefault(s => s.SessionId == detail.SessionId);
            if (existing is null) { existing = new TuitionInvoiceSession { InvoiceId = target.InvoiceId, SessionId = detail.SessionId }; target.Sessions.Add(existing); }
            existing.StartDateTime = detail.StartDateTime; existing.UnitAmount = detail.UnitAmount;
        }
    }

    private static DateTime LocalDate(DateTime utc) => utc.AddHours(7).Date;

    private static bool IsCompletedSession(ClassSession session, DateTime now) =>
        session.EndDateTime <= now && (session.Status is "Completed" or "Scheduled");


    internal static (List<TuitionInvoice> Added, List<TuitionInvoice> Removed) SynchronizeCycles(
        ClassEntity classroom, IReadOnlyList<TuitionInvoice> existing, DateTime now,
        IReadOnlyList<PeriodDateOverride>? overrides = null)
    {
        var added = new List<TuitionInvoice>();
        var removed = new List<TuitionInvoice>();
        if (classroom.FeeType == "Free" || classroom.FeeAmount <= 0)
            return (added, existing.Where(i => TuitionInvoiceStatus.IsUnpublished(i.Status)).ToList());
        var cycleSize = classroom.ClassSettings?.TuitionCycleSessions ?? 8;
        if (cycleSize is < 1 or > 10000) throw new BadRequestException("Chu kỳ phải từ 1 đến 10.000 buổi.");
        var effective = classroom.ClassSettings?.TuitionEffectiveFrom;
        foreach (var member in classroom.ClassStudents.Where(m => m.Status is "Active" or "Left" or "Removed"))
        {
            var studentInvoices = existing.Where(i => i.StudentId == member.StudentId).ToList();
            var published = studentInvoices.Where(i => !TuitionInvoiceStatus.IsUnpublished(i.Status)).ToList();
            var drafts = studentInvoices.Where(i => TuitionInvoiceStatus.IsUnpublished(i.Status))
                .OrderBy(i => i.PeriodNumber).ToList();
            var final = member.Status != "Active" || classroom.Status is "Completed" or "Cancelled";
            var firstDate = member.TuitionStartDate?.ToDateTime(TimeOnly.MinValue) ?? LocalDate(member.JoinedAt);
            var lastDate = member.TuitionEndDate?.ToDateTime(TimeOnly.MinValue)
                ?? (member.Status != "Active" ? LocalDate(member.UpdatedAt ?? now) : LocalDate(now));
            final |= member.TuitionEndDate.HasValue && lastDate <= LocalDate(now);

            var ordinal = published.Select(i => i.PeriodNumber).DefaultIfEmpty(0).Max();
            var consumedSessionIds = new HashSet<Guid>();
            var usedDrafts = new HashSet<TuitionInvoice>();
            var entries = new List<(TuitionInvoice? BoundDraft, List<ClassSession> Batch, PeriodDateOverride? Override)>();

            // First handle any existing drafts that carry an explicit teacher date override.
            foreach (var draft in drafts)
            {
                var ov = FindOverride(overrides, member.StudentId, draft.InvoiceId, draft.PeriodNumber);
                if (ov is null) continue;
                var ovStart = ov.StartDate.ToDateTime(TimeOnly.MinValue);
                var ovEnd = ov.EndDate?.ToDateTime(TimeOnly.MinValue) ?? LocalDate(now);
                var batch = classroom.ClassSessions.Where(s => IsCompletedSession(s, now)
                    && LocalDate(s.StartDateTime) >= ovStart
                    && LocalDate(s.StartDateTime) <= ovEnd
                    && (!effective.HasValue || s.StartDateTime >= effective.Value)
                    && !consumedSessionIds.Contains(s.SessionId)
                    && !published.Any(i => i.Sessions.Any(x => x.SessionId == s.SessionId)
                        || (i.Sessions.Count == 0 && s.StartDateTime >= i.PeriodStart && s.StartDateTime < i.PeriodEnd)))
                    .OrderBy(s => s.StartDateTime).ThenBy(s => s.SessionId).ToList();
                foreach (var s in batch) consumedSessionIds.Add(s.SessionId);
                usedDrafts.Add(draft);
                entries.Add((draft, batch, ov));
            }

            // Check if a new override exists for the next period without an existing draft.
            var nextOrdinalPreview = ordinal + 1;
            var newPeriodOv = FindOverride(overrides, member.StudentId, null, nextOrdinalPreview);
            if (newPeriodOv is not null && !usedDrafts.Any(d => d.PeriodNumber == nextOrdinalPreview))
            {
                var ovStart = newPeriodOv.StartDate.ToDateTime(TimeOnly.MinValue);
                var ovEnd = newPeriodOv.EndDate?.ToDateTime(TimeOnly.MinValue) ?? LocalDate(now);
                var batch = classroom.ClassSessions.Where(s => IsCompletedSession(s, now)
                    && LocalDate(s.StartDateTime) >= ovStart
                    && LocalDate(s.StartDateTime) <= ovEnd
                    && (!effective.HasValue || s.StartDateTime >= effective.Value)
                    && !consumedSessionIds.Contains(s.SessionId)
                    && !published.Any(i => i.Sessions.Any(x => x.SessionId == s.SessionId)
                        || (i.Sessions.Count == 0 && s.StartDateTime >= i.PeriodStart && s.StartDateTime < i.PeriodEnd)))
                    .OrderBy(s => s.StartDateTime).ThenBy(s => s.SessionId).ToList();
                foreach (var s in batch) consumedSessionIds.Add(s.SessionId);
                entries.Add((null, batch, newPeriodOv));
            }

            var remainingDrafts = drafts.Where(d => !usedDrafts.Contains(d)).ToList();
            var overrideRanges = entries.Where(e => e.Override is not null).Select(e => e.Override!).ToList();
            DateTime? maxOverrideEnd = overrideRanges.Count == 0 ? null
                : overrideRanges.Max(o => o.EndDate?.ToDateTime(TimeOnly.MinValue) ?? LocalDate(now));
            // Sessions up to the end of an adjusted range are normally left out (the teacher moved the start date past
            // them), except those an earlier open invoice of the same student already holds: those stay billed there.
            var keptByOtherDrafts = remainingDrafts.SelectMany(d => d.Sessions.Select(x => x.SessionId)).ToHashSet();
            var completed = classroom.ClassSessions.Where(s => IsCompletedSession(s, now)
                && LocalDate(s.StartDateTime) >= firstDate
                && LocalDate(s.StartDateTime) <= lastDate
                && (!maxOverrideEnd.HasValue || LocalDate(s.StartDateTime) > maxOverrideEnd.Value || keptByOtherDrafts.Contains(s.SessionId))
                && (!effective.HasValue || s.StartDateTime >= effective.Value)
                && !consumedSessionIds.Contains(s.SessionId)
                && !published.Any(i => i.Sessions.Any(x => x.SessionId == s.SessionId)
                    || (i.Sessions.Count == 0 && s.StartDateTime >= i.PeriodStart && s.StartDateTime < i.PeriodEnd)))
                .OrderBy(s => s.StartDateTime).ThenBy(s => s.SessionId).ToList();
            var batches = new List<List<ClassSession>>();
            if (classroom.FeeType == "Monthly")
                batches.AddRange(completed.GroupBy(s => (LocalDate(s.StartDateTime).Year, LocalDate(s.StartDateTime).Month))
                    .Select(g => g.ToList()));
            else
                for (var offset = 0; offset < completed.Count; offset += cycleSize)
                    batches.Add(completed.Skip(offset).Take(cycleSize).ToList());

            for (var index = 0; index < batches.Count; index++)
            {
                var draft = index < remainingDrafts.Count ? remainingDrafts[index] : null;
                if (draft is not null) usedDrafts.Add(draft);
                entries.Add((draft, batches[index], null));
            }

            // Number the periods in date order, like the monthly path, so an adjusted invoice keeps its place
            // instead of jumping ahead of the earlier ones.
            entries = entries.OrderBy(e => e.Override is not null
                ? e.Override.StartDate.ToDateTime(TimeOnly.MinValue)
                : (e.Batch.Count > 0 ? LocalDate(e.Batch[0].StartDateTime) : DateTime.MaxValue)).ToList();
            foreach (var (boundDraft, batch, ov) in entries)
            {
                var invoice = boundDraft ?? new TuitionInvoice
                {
                    ClassId = classroom.ClassId, Class = classroom, StudentId = member.StudentId,
                    Student = member.Student, Status = TuitionInvoiceStatus.Draft
                };
                if (boundDraft is null) added.Add(invoice);
                var oldSize = invoice.CycleSessions;
                var oldType = invoice.FeeType;
                var oldSessions = invoice.Sessions.Select(s => s.SessionId).ToHashSet();
                DateTime localStart;
                if (ov is not null)
                {
                    localStart = ov.StartDate.ToDateTime(TimeOnly.MinValue);
                    invoice.PeriodStart = ToUtc(localStart);
                    invoice.PeriodEnd = ov.EndDate.HasValue
                        ? ToUtc(ov.EndDate.Value.ToDateTime(TimeOnly.MinValue)).AddDays(1).AddTicks(-1)
                        : (batch.Count > 0 ? batch.Max(s => s.EndDateTime) : ToUtc(localStart).AddDays(1).AddTicks(-1));
                }
                else
                {
                    localStart = LocalDate(batch[0].StartDateTime);
                    // First billed session distinguishes a final partial period from a later re-enrollment in the same month.
                    invoice.PeriodStart = batch[0].StartDateTime;
                    invoice.PeriodEnd = classroom.FeeType == "Monthly"
                        ? ToUtc(new DateTime(localStart.Year, localStart.Month, 1).AddMonths(1)) : batch.Max(s => s.EndDateTime);
                }
                invoice.Month = localStart.Month; invoice.Year = localStart.Year;
                invoice.PeriodNumber = ++ordinal;
                invoice.PeriodMonths = classroom.FeeType == "Monthly" ? 1 : 0;
                invoice.CycleSessions = classroom.FeeType == "Monthly" ? 0 : cycleSize;
                invoice.FeeType = classroom.FeeType;
                invoice.UnitAmount = classroom.FeeAmount;
                invoice.Units = batch.Count;
                invoice.Amount = decimal.Round(invoice.UnitAmount * invoice.Units, 0, MidpointRounding.AwayFromZero);
                if (invoice.Amount > 9999999999m) throw new BadRequestException("Số tiền học phí vượt giới hạn.");
                var ids = batch.Select(s => s.SessionId).ToHashSet();
                foreach (var obsolete in invoice.Sessions.Where(s => !ids.Contains(s.SessionId)).ToList())
                    invoice.Sessions.Remove(obsolete);
                foreach (var session in batch)
                {
                    var detail = invoice.Sessions.SingleOrDefault(s => s.SessionId == session.SessionId);
                    if (detail is null)
                    {
                        detail = new TuitionInvoiceSession { InvoiceId = invoice.InvoiceId, SessionId = session.SessionId };
                        invoice.Sessions.Add(detail);
                    }
                    detail.StartDateTime = session.StartDateTime; detail.UnitAmount = invoice.UnitAmount;
                }
                // Teacher-adjusted cycles remain unpublished (Draft / Review) for review instead of auto-publishing.
                if (ov is not null)
                {
                    if (invoice.Status == TuitionInvoiceStatus.Review && invoice.ReviewDeadline.HasValue && invoice.ReviewDeadline.Value > now)
                    {
                        if (oldSize != cycleSize || oldType != classroom.FeeType || !oldSessions.SetEquals(ids))
                            invoice.ReviewDeadline = now.AddHours(48);
                    }
                    else
                    {
                        invoice.Status = TuitionInvoiceStatus.Draft;
                        invoice.ReviewDeadline = null;
                    }
                }
                else
                {
                    var ready = final || (classroom.FeeType == "Monthly" ? invoice.PeriodEnd <= now : batch.Count == cycleSize);
                    if (!ready)
                    {
                        invoice.Status = TuitionInvoiceStatus.Draft; invoice.ReviewDeadline = null;
                    }
                    else if (final || classroom.FeeType == "Monthly") Publish(invoice, now);
                    else
                    {
                        if (!invoice.ReviewDeadline.HasValue || oldSize != cycleSize || oldType != classroom.FeeType
                            || !oldSessions.SetEquals(ids)) invoice.ReviewDeadline = now.AddHours(48);
                        invoice.Status = TuitionInvoiceStatus.Review;
                        if (invoice.ReviewDeadline <= now) Publish(invoice, now);
                    }
                }
            }
            removed.AddRange(drafts.Where(d => !usedDrafts.Contains(d)));
        }
        return (added, removed);
    }

    private static void Publish(TuitionInvoice invoice, DateTime now)
    {
        invoice.Status = TuitionInvoiceStatus.Unpaid;
        invoice.PublishedAt = now;
        invoice.DueDate = now.AddDays(7);
    }
}
