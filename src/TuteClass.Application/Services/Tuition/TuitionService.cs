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
                var result = SynchronizeCycles(classroom, invoices, clock.UtcNow);
                await repository.RemoveDraftInvoicesAsync(result.Removed, token);
                await repository.AddInvoicesAsync(result.Added, token);
                await unitOfWork.SaveChangesAsync(token);
                return;
            }
            if (classroom.FeeType == "Free" || classroom.FeeAmount <= 0) return;
            if (classroom.FeeType == "Monthly")
            {
                var invoices = await repository.GetClassInvoicesAsync(classId, token);
                var result = SynchronizeMonthlyCycles(classroom, invoices, clock.UtcNow);
                await repository.RemoveDraftInvoicesAsync(result.Removed, token);
                await repository.AddInvoicesAsync(result.Added, token);
                await unitOfWork.SaveChangesAsync(token);
                return;
            }
            var memberships = classroom.ClassStudents.Where(s => s.Status == "Active").ToList();
            if (memberships.Count == 0) return;
            var months = classroom.ClassSettings?.TuitionCycleMonths ?? 1;
            var anchor = classroom.ClassSettings?.TuitionStartMonth ?? 1;
            var sessionsPerCycle = classroom.ClassSettings?.TuitionCycleSessions ?? 8;
            if (months is < 1 or > 120 ||
                sessionsPerCycle is < 1 or > 10000 || anchor is < 1 or > 12)
                throw new BadRequestException("Chu kỳ học phí không hợp lệ.");
            var existing = (await repository.GetClassInvoicesAsync(classId, token)).ToList();
            var added = new List<TuitionInvoice>();

            void Issue(DateTime start, DateTime end, int number, IReadOnlyCollection<ClassSession>? cycle = null)
            {
                foreach (var member in memberships.Where(s => s.JoinedAt < end && s.JoinedAt <= clock.UtcNow))
                {
                    if (existing.Concat(added).Any(i => i.StudentId == member.StudentId &&
                        InvoiceStart(i) < end && InvoiceEnd(i) > start)) continue;
                    var units = 0;
                    if (classroom.FeeType == "PerSession")
                        units = cycle!.Count(s => s.StartDateTime >= member.JoinedAt);
                    else
                    {
                        var cursor = start.AddHours(7);
                        for (var remaining = months; remaining > 0;)
                        {
                            var step = Math.Min(1, remaining);
                            cursor = AdvanceMonths(cursor, step);
                            if (cursor.AddHours(-7) > member.JoinedAt) units += step;
                            remaining -= step;
                        }
                    }
                    if (units <= 0) continue;
                    var amount = decimal.Round(classroom.FeeAmount * units, 0, MidpointRounding.AwayFromZero);
                    if (amount > 9999999999m) throw new BadRequestException("Số tiền học phí vượt giới hạn.");
                    var localEnd = end.AddHours(7);
                    var due = classroom.FeeType == "PerSession"
                        ? DateTime.SpecifyKind(localEnd.Date.AddDays(8).AddHours(-7).AddTicks(-1), DateTimeKind.Utc)
                        : end.AddTicks(-1);
                    added.Add(new TuitionInvoice { ClassId = classId, StudentId = member.StudentId,
                        Month = start.AddHours(7).Month, Year = start.AddHours(7).Year,
                        PeriodMonths = classroom.FeeType == "PerSession" ? 0 : months,
                        PeriodStart = start, PeriodEnd = end, PeriodNumber = number,
                        CycleSessions = classroom.FeeType == "PerSession" ? sessionsPerCycle : 0,
                        FeeType = classroom.FeeType, UnitAmount = classroom.FeeAmount, Units = units,
                        Amount = amount, DueDate = due, Status = "Unpaid" });
                }
            }

            if (classroom.FeeType == "PerSession")
            {
                var completed = classroom.ClassSessions.Where(s => IsCompletedSession(s, clock.UtcNow))
                    .OrderBy(s => s.StartDateTime).ThenBy(s => s.SessionId).ToList();
                for (var offset = 0; offset + sessionsPerCycle <= completed.Count; offset += sessionsPerCycle)
                {
                    var first = completed[offset];
                    var last = completed.Skip(offset).Take(sessionsPerCycle).Max(s => s.EndDateTime);
                    Issue(first.StartDateTime, last, offset / sessionsPerCycle + 1,
                        completed.Skip(offset).Take(sessionsPerCycle).ToList());
                }
            }
            else
            {
                var earliest = memberships.Min(s => s.JoinedAt).AddHours(7);
                var origin = classroom.CreatedAt.AddHours(7);
                // Stable class anchor, rather than shifting cycles when an older student leaves.
                var year = Math.Max(2000, Math.Min(origin.Year, earliest.Year));
                var start = new DateTime(year, anchor, 1);
                if (start > earliest) start = start.AddYears(-1);
                var number = 1;
                for (; start.AddHours(-7) <= clock.UtcNow; number++)
                {
                    var end = AdvanceMonths(start, months);
                    if (end > earliest) Issue(ToUtc(start), ToUtc(end), number);
                    start = end;
                }
            }
            if (added.Count == 0) return;
            await repository.AddInvoicesAsync(added, token);
            await unitOfWork.SaveChangesAsync(token);
        }, ct);
    }

    private static DateTime AdvanceMonths(DateTime start, int months) =>
        start.AddMonths(months);
    private static DateTime ToUtc(DateTime local) => DateTime.SpecifyKind(local.AddHours(-7), DateTimeKind.Utc);
    private static DateTime InvoiceStart(TuitionInvoice invoice) => invoice.PeriodStart == default
        ? ToUtc(new DateTime(invoice.Year, invoice.Month, 1)) : invoice.PeriodStart;
    private static DateTime InvoiceEnd(TuitionInvoice invoice) => invoice.PeriodEnd == default
        ? ToUtc(AdvanceMonths(new DateTime(invoice.Year, invoice.Month, 1), invoice.PeriodMonths)) : invoice.PeriodEnd;

    internal static (List<TuitionInvoice> Added, List<TuitionInvoice> Removed) SynchronizeMonthlyCycles(
        ClassEntity classroom, IReadOnlyList<TuitionInvoice> existing, DateTime now)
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

            var periods = new List<(DateTime Start, DateTime End, List<ClassSession> Sessions)>();
            var cycleIndex = 0;
            for (var start = firstStart; start < memberEnd && start <= LocalDate(now);
                 cycleIndex++, start = firstStart.AddMonths(cycleIndex * cycleMonths))
            {
                var end = cycleIndex == 0 ? firstEnd : firstEnd.AddMonths(cycleIndex * cycleMonths);
                var boundedStart = start > memberStart ? start : memberStart;
                var boundedEnd = end < memberEnd ? end : memberEnd;
                var sessions = classroom.ClassSessions.Where(s => IsCompletedSession(s, now)
                    && LocalDate(s.StartDateTime) >= boundedStart && LocalDate(s.StartDateTime) < boundedEnd
                    && !published.Any(i => i.Sessions.Any(x => x.SessionId == s.SessionId)
                        || (i.Sessions.Count == 0 && s.StartDateTime >= i.PeriodStart && s.StartDateTime < i.PeriodEnd)))
                    .OrderBy(s => s.StartDateTime).ThenBy(s => s.SessionId).ToList();
                if (sessions.Count > 0) periods.Add((boundedStart, boundedEnd, sessions));
            }

            var ordinal = published.Select(i => i.PeriodNumber).DefaultIfEmpty(0).Max();
            for (var index = 0; index < periods.Count; index++)
            {
                var (periodStart, periodEnd, sessions) = periods[index];
                var invoice = index < drafts.Count ? drafts[index] : new TuitionInvoice
                {
                    ClassId = classroom.ClassId, Class = classroom, StudentId = member.StudentId,
                    Student = member.Student, Status = TuitionInvoiceStatus.Draft
                };
                if (index >= drafts.Count) added.Add(invoice);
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
                if (!final && periodEnd > LocalDate(now))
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
            removed.AddRange(drafts.Skip(periods.Count));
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

    public async Task<TuitionDatesDto> GetDatesAsync(Guid classId, Guid studentId, CancellationToken ct)
    {
        var classroom = await TeacherClassAsync(classId, ct);
        var member = classroom.ClassStudents.SingleOrDefault(s => s.StudentId == studentId)
            ?? throw new NotFoundException("Không tìm thấy học sinh trong lớp.");
        return new(member.TuitionStartDate ?? DateOnly.FromDateTime(LocalDate(member.JoinedAt)), member.TuitionEndDate);
    }

    public async Task<TuitionDatesPreview> ChangeDatesAsync(Guid classId, Guid studentId, TuitionDatesInput input, bool preview, CancellationToken ct)
    {
        await new TuitionDatesInputValidator().ValidateAndThrowAppAsync(input, ct);
        TuitionDatesPreview result = null!;
        await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            await repository.LockClassAsync(classId, token);
            var classroom = await TeacherClassAsync(classId, token);
            if (classroom.FeeType != "PerSession")
                throw new ConflictException("Cần cấu hình học phí mỗi buổi trước khi sửa ngày tính tiền.");
            var member = classroom.ClassStudents.SingleOrDefault(s => s.StudentId == studentId)
                ?? throw new NotFoundException("Không tìm thấy học sinh trong lớp.");
            var oldStart = member.TuitionStartDate ?? DateOnly.FromDateTime(LocalDate(member.JoinedAt));
            var firstClassDate = classroom.ClassSessions.Where(s => IsCompletedSession(s, clock.UtcNow))
                .Select(s => DateOnly.FromDateTime(LocalDate(s.StartDateTime))).DefaultIfEmpty(oldStart).Min();
            var invoices = (await repository.GetClassInvoicesAsync(classId, token)).Where(i => i.StudentId == studentId).ToList();
            var originals = invoices;
            invoices = originals.Select(CloneInvoice).ToList();
            var previous = originals.ToDictionary(i => i.InvoiceId, i => new { Amount = i.AdjustedAmount ?? i.Amount, Ids = i.Sessions.Select(s => s.SessionId).ToHashSet() });
            var firstInvoice = invoices.OrderBy(i => i.PeriodStart).FirstOrDefault();
            var changes = new List<TuitionDateInvoicePreview>();
            var snapshots = new List<object>();
            foreach (var invoice in invoices.Where(i => !TuitionInvoiceStatus.IsUnpublished(i.Status)))
            {
                var sessions = classroom.ClassSessions.Where(s => IsCompletedSession(s, clock.UtcNow)
                    && (s.StartDateTime >= invoice.PeriodStart || invoice == firstInvoice)
                    && s.StartDateTime < invoice.PeriodEnd.AddTicks(invoice.FeeType == "Monthly" ? 0 : 1)
                    && (classroom.ClassSettings?.TuitionEffectiveFrom is not DateTime effectiveFrom || s.StartDateTime >= effectiveFrom)
                    && DateOnly.FromDateTime(LocalDate(s.StartDateTime)) >= input.StartDate
                    && (!input.EndDate.HasValue || DateOnly.FromDateTime(LocalDate(s.StartDateTime)) <= input.EndDate))
                    .OrderBy(s => s.StartDateTime).ThenBy(s => s.SessionId).ToList();
                var beforeIds = invoice.Sessions.Select(s => s.SessionId).ToHashSet();
                var afterIds = sessions.Select(s => s.SessionId).ToHashSet();
                var after = decimal.Round(invoice.UnitAmount * sessions.Count, 0, MidpointRounding.AwayFromZero);
                if (beforeIds.SetEquals(afterIds)) continue;
                if (!TuitionInvoiceStatus.IsUnpublished(invoice.Status)
                    && (oldStart <= firstClassDate || invoice.Status is "Paid" or "Pending" || invoice.Sessions.Count == 0))
                    throw new ConflictException("Khoản đã phát hành chỉ được điều chỉnh cho học sinh vào muộn, chưa thanh toán và chưa báo chuyển khoản.");
                changes.Add(new(invoice.InvoiceId, invoice.AdjustedAmount ?? invoice.Amount, after,
                    afterIds.Except(beforeIds).Count(), beforeIds.Except(afterIds).Count()));
                snapshots.Add(new { invoice.InvoiceId, Before = invoice.AdjustedAmount ?? invoice.Amount, After = after,
                    invoice.PeriodStart, invoice.PeriodEnd, BeforeSessions = beforeIds.Order(), AfterSessions = afterIds.Order() });
                if (!TuitionInvoiceStatus.IsUnpublished(invoice.Status))
                {
                    invoice.AdjustedAmount = after;
                    invoice.Units = sessions.Count;
                    if (after == 0) invoice.Status = "Paid";
                    if (sessions.Count > 0 && sessions[0].StartDateTime < invoice.PeriodStart) invoice.PeriodStart = sessions[0].StartDateTime;
                    foreach (var detail in invoice.Sessions.Where(s => !afterIds.Contains(s.SessionId)).ToList()) invoice.Sessions.Remove(detail);
                    foreach (var session in sessions.Where(s => !beforeIds.Contains(s.SessionId)))
                        invoice.Sessions.Add(new TuitionInvoiceSession { InvoiceId = invoice.InvoiceId, SessionId = session.SessionId,
                            StartDateTime = session.StartDateTime, UnitAmount = invoice.UnitAmount });
                }
            }
            var simulatedClass = new ClassEntity {
                ClassId = classroom.ClassId, FeeType = classroom.FeeType, FeeAmount = classroom.FeeAmount,
                Status = classroom.Status, ClassSettings = classroom.ClassSettings, ClassSessions = classroom.ClassSessions,
                ClassStudents = [new ClassStudent { StudentId = member.StudentId, Student = member.Student,
                    Status = member.Status, JoinedAt = member.JoinedAt, UpdatedAt = member.UpdatedAt,
                    TuitionStartDate = input.StartDate, TuitionEndDate = input.EndDate }]
            };
            var synchronized = SynchronizeCycles(simulatedClass, invoices, clock.UtcNow);
            var planned = invoices.Except(synchronized.Removed).Concat(synchronized.Added).OrderBy(i => i.PeriodNumber).ToList();
            changes.Clear();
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
            var serialized = JsonSerializer.Serialize(new { input.StartDate, input.EndDate, input.Reason, oldStart, member.TuitionEndDate,
                Snapshots = snapshots,
                Before = originals.OrderBy(i => i.PeriodNumber).Select(i => new { i.InvoiceId, i.Status, i.Amount, i.AdjustedAmount, i.ReviewDeadline,
                    Sessions = i.Sessions.Select(s => s.SessionId).Order() }),
                After = planned.Select(i => new { i.PeriodNumber, i.Status, i.Amount, i.AdjustedAmount, i.PeriodStart, i.PeriodEnd,
                    Sessions = i.Sessions.Select(s => s.SessionId).Order() }) });
            var fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(serialized)));
            result = new(fingerprint, changes);
            if (preview) return;
            if (input.ExpectedFingerprint != fingerprint) throw new ConflictException("Dữ liệu đã thay đổi. Vui lòng xem trước lại.");
            await repository.AddDateChangeAsync(new TuitionDateChange { ClassId = classId, StudentId = studentId,
                ChangedByUserId = UserId, ChangedAt = clock.UtcNow, Reason = input.Reason.Trim(), PreviousStartDate = oldStart,
                PreviousEndDate = member.TuitionEndDate, StartDate = input.StartDate, EndDate = input.EndDate,
                InvoiceChangesJson = serialized }, token);
            member.TuitionStartDate = input.StartDate; member.TuitionEndDate = input.EndDate;
            foreach (var target in originals.Where(i => !synchronized.Removed.Any(r => r.InvoiceId == i.InvoiceId)))
                ApplyInvoice(target, planned.Single(i => i.InvoiceId == target.InvoiceId));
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
        ClassEntity classroom, IReadOnlyList<TuitionInvoice> existing, DateTime now)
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
            var completed = classroom.ClassSessions.Where(s => IsCompletedSession(s, now)
                && LocalDate(s.StartDateTime) >= firstDate
                && LocalDate(s.StartDateTime) <= lastDate
                && (!effective.HasValue || s.StartDateTime >= effective.Value)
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

            var ordinal = published.Select(i => i.PeriodNumber).DefaultIfEmpty(0).Max();
            for (var index = 0; index < batches.Count; index++)
            {
                var batch = batches[index];
                var invoice = index < drafts.Count ? drafts[index] : new TuitionInvoice
                {
                    ClassId = classroom.ClassId, Class = classroom, StudentId = member.StudentId,
                    Student = member.Student, Status = TuitionInvoiceStatus.Draft
                };
                if (index >= drafts.Count) added.Add(invoice);
                var oldSize = invoice.CycleSessions;
                var oldType = invoice.FeeType;
                var oldSessions = invoice.Sessions.Select(s => s.SessionId).ToHashSet();
                var localStart = LocalDate(batch[0].StartDateTime);
                // First billed session distinguishes a final partial period from a later re-enrollment in the same month.
                invoice.PeriodStart = batch[0].StartDateTime;
                invoice.PeriodEnd = classroom.FeeType == "Monthly"
                    ? ToUtc(new DateTime(localStart.Year, localStart.Month, 1).AddMonths(1)) : batch.Max(s => s.EndDateTime);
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
            removed.AddRange(drafts.Skip(batches.Count));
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
