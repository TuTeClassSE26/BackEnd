using Microsoft.Extensions.Logging;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Tuition.Models;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Schedules;
using TuteClass.Domain.Entities.Tuition;
using TuteClass.Domain.Enums;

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
            i.StudentId, i.Student.User.FullName, i.Month, i.Year, i.PeriodMonths, i.Amount, i.DueDate,
            i.Status, i.Status != "Paid" && i.DueDate < clock.UtcNow, i.FeeType, i.UnitAmount, i.Units,
            i.TuitionPayments.OrderByDescending(p => p.CreatedAt).Select(p => new TuitionPaymentDto(
                p.PaymentId, p.PaymentMethod, p.Status, p.CreatedAt, p.ReviewedAt,
                p.ReportedByUserId, p.ReviewedByUserId, p.BankBin, p.BankAccountNumber,
                p.BankAccountHolderName, p.TransferContent)).ToList(), i.PeriodStart, i.PeriodEnd,
            i.PeriodNumber, i.CycleSessions)).ToList();
    }

    private async Task EnsureAutomaticInvoicesAsync(Guid classId, CancellationToken ct)
    {
        await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            await repository.LockClassAsync(classId, token);
            var classroom = await repository.GetClassAsync(classId, token);
            if (classroom is null || classroom.FeeType == "Free" || classroom.FeeAmount <= 0) return;
            // Recheck access after taking the lock: membership may have changed since the list query.
            if (classroom.Teacher.UserId != UserId && !classroom.ClassStudents.Any(s =>
                s.Student.UserId == UserId && s.Status == "Active")) return;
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
                var completed = classroom.ClassSessions.Where(s => s.Status == "Completed" && s.EndDateTime <= clock.UtcNow)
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

    public async Task<TuitionCheckoutDto> CheckoutAsync(Guid invoiceId, CancellationToken ct)
    {
        var invoice = await StudentInvoiceAsync(invoiceId, false, ct);
        EnsureUnpaid(invoice);
        return BuildCheckout(invoice);
    }

    public async Task ReportTransferAsync(Guid invoiceId, ReportTransferInput input, CancellationToken ct)
    {
        await unitOfWork.ExecuteInTransactionAsync(async token =>
        {
            var invoice = await StudentInvoiceAsync(invoiceId, true, token);
            EnsureUnpaid(invoice);
            var checkout = BuildCheckout(invoice);
            if (checkout.BankBin != input.BankBin || checkout.AccountNumber != input.AccountNumber || checkout.AccountHolder != input.AccountHolder)
                throw new ConflictException("Giáo viên đã thay đổi tài khoản nhận tiền. Vui lòng đóng và mở lại QR, kiểm tra với giáo viên nếu đã chuyển tiền.");
            invoice.Status = "Pending";
            var payment = new TuitionPayment { InvoiceId = invoiceId, Amount = invoice.Amount,
                PaymentMethod = "VietQR", Status = "Pending", ReportedByUserId = UserId,
                CreatedAt = clock.UtcNow, BankBin = checkout.BankBin, BankAccountNumber = checkout.AccountNumber,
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
            var payment = new TuitionPayment { InvoiceId = invoiceId, Amount = invoice.Amount,
                PaymentMethod = "Cash", Status = "Confirmed", PaidAt = clock.UtcNow, CreatedAt = clock.UtcNow,
                ReportedByUserId = UserId, ReviewedByUserId = UserId, ReviewedAt = clock.UtcNow };
            invoice.TuitionPayments.Add(payment);
            await repository.AddPaymentAsync(payment, token);
            invoice.Status = "Paid";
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
        var invoice = await repository.GetInvoiceAsync(id, true, ct) ?? throw new NotFoundException("Không tìm thấy khoản thu.");
        if (invoice.Class.Teacher.UserId != UserId) throw new ForbiddenException("Bạn không quản lý khoản thu này.");
        return invoice;
    }

    private async Task<TuitionInvoice> StudentInvoiceAsync(Guid id, bool forUpdate, CancellationToken ct)
    {
        var invoice = await repository.GetInvoiceAsync(id, forUpdate, ct) ?? throw new NotFoundException("Không tìm thấy khoản thu.");
        var user = await users.GetByIdWithProfilesAsync(UserId, true, ct);
        if (user?.Role.RoleName != RoleNames.Student || user.StudentProfile?.StudentId != invoice.StudentId)
            throw new ForbiddenException("Bạn không có quyền thanh toán khoản thu này.");
        var classroom = await repository.GetClassAsync(invoice.ClassId, ct) ?? throw new NotFoundException("Không tìm thấy lớp.");
        if (!classroom.ClassStudents.Any(s => s.StudentId == invoice.StudentId && s.Status == ClassStudentStatus.Active.ToString()))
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
        var url = $"https://img.vietqr.io/image/{bank.Bin}-{teacher.BankAccountNumber}-compact2.png?amount={invoice.Amount.ToString("0", CultureInfo.InvariantCulture)}&addInfo={Uri.EscapeDataString(content)}&accountName={Uri.EscapeDataString(holder)}";
        return new TuitionCheckoutDto(invoice.InvoiceId, bank.Bin, bank.Name, teacher.BankAccountNumber,
            teacher.BankAccountHolderName, invoice.Amount, content, url, content);
    }

    private static string Compact(string value) => Regex.Replace(new string(value.Replace('đ', 'd').Replace('Đ', 'D')
        .Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray()),
        "[^A-Za-z0-9]", "");

    private static string Ascii(string value) => Regex.Replace(new string(value.Replace('đ', 'd').Replace('Đ', 'D')
        .Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark).ToArray())
        .ToUpperInvariant(), "[^A-Z0-9 ]", "");
}
