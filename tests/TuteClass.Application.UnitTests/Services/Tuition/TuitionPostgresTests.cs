using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Npgsql;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Services.Tuition;
using TuteClass.Application.Services.Tuition.Models;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Schedules;
using TuteClass.Domain.Entities.Users;
using TuteClass.Infrastructure.Persistence;
using TuteClass.Infrastructure.Repositories;

namespace TuteClass.Application.UnitTests.Services.Tuition;

public sealed class TuitionPostgresTests
{
    [TuteClass.Application.UnitTests.Services.Subscriptions.PostgresFact]
    public async Task ConcurrentAutomaticBillingReportingAndCashCollection_ProduceOnlyOneInvoiceAndActivePayment()
    {
        var connection = LocalIntegrationSettings.ApplicationConnection;
        var host = new NpgsqlConnectionStringBuilder(connection).Host;
        // This integration test must never mutate a remote database.
        host.Should().BeOneOf("localhost", "127.0.0.1", "::1");
        var options = new DbContextOptionsBuilder<ApplicationDbContext>().UseNpgsql(connection, o => o.UseVector()).Options;
        await using var db = new ApplicationDbContext(options);
        (await db.Database.CanConnectAsync()).Should().BeTrue("a connection failure must not be reported as a passing test");
        var suffix = Guid.NewGuid().ToString("N");
        var teacher = new TeacherProfile { BankName = "970436", BankAccountNumber = "0012345678", BankAccountHolderName = "TEST TEACHER",
            User = new User { Email = $"tuition-teacher-{suffix}@test.invalid", FullName = "Tuition integration teacher", Provider = "local", Status = "Active",
                RoleId = await db.Roles.Where(r => r.RoleName == "Teacher").Select(r => r.RoleId).SingleAsync() } };
        var student = new StudentProfile { User = new User { Email = $"tuition-student-{suffix}@test.invalid", FullName = "Nguyễn Minh Anh", Provider = "local", Status = "Active",
            RoleId = await db.Roles.Where(r => r.RoleName == "Student").Select(r => r.RoleId).SingleAsync() } };
        var classroom = new ClassEntity { Teacher = teacher, SubjectId = await db.Subjects.Select(s => s.SubjectId).FirstAsync(),
            ClassName = $"Tuition verification {suffix}", NormalizedClassName = $"TUITION VERIFICATION {suffix}",
            GradeLevel = "University", Status = "Active", FeeType = "Monthly", FeeAmount = 500000,
            ClassSettings = new ClassSettings { TuitionCycleMonths = 1, TuitionStartMonth = 1 } };
        classroom.ClassStudents.Add(new ClassStudent { Student = student, Status = "Active", JoinedAt = new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc) });
        db.Classes.Add(classroom);
        await db.SaveChangesAsync();
        try
        {
            var testTime = new DateTime(2026, 10, 6, 0, 0, 0, DateTimeKind.Utc);
            async Task<bool> Execute(Guid userId, Func<TuitionService, Task> operation)
            {
                await using var context = new ApplicationDbContext(options);
                var current = new Mock<ICurrentUser>();
                current.SetupGet(x => x.IsAuthenticated).Returns(true);
                current.SetupGet(x => x.UserId).Returns(userId);
                var clock = new Mock<IDateTime>();
                clock.SetupGet(x => x.UtcNow).Returns(testTime);
                var realtime = new Mock<INotificationRealtimePublisher>();
                realtime.Setup(x => x.PublishTuitionChangedAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
                var service = new TuitionService(new TuitionRepository(context), new UserRepository(context), current.Object,
                    context, clock.Object, realtime.Object, NullLogger<TuitionService>.Instance);
                try { await operation(service); return true; }
                catch (ConflictException) { return false; }
                catch (TransactionConflictException) { return false; }
            }

            var automatic = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Execute(student.UserId,
                async s => { await s.ListAsync(classroom.ClassId, default); })));
            automatic.Count(success => success).Should().BeGreaterThanOrEqualTo(1);
            await Execute(teacher.UserId, async s => { await s.ListAsync(classroom.ClassId, default); });
            var invoice = await db.TuitionInvoices.AsNoTracking().SingleAsync(i => i.ClassId == classroom.ClassId);
            invoice.Amount.Should().Be(500000);
            var report = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Execute(student.UserId,
                s => s.ReportTransferAsync(invoice.InvoiceId, new("970436", "0012345678", "TEST TEACHER"), default))));
            report.Count(success => success).Should().Be(1);
            (await db.TuitionPayments.CountAsync(p => p.InvoiceId == invoice.InvoiceId && p.Status == "Pending")).Should().Be(1);
            await Execute(teacher.UserId, s => s.ReviewAsync(invoice.InvoiceId, false, default));
            var cash = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Execute(teacher.UserId,
                s => s.ReceiveCashAsync(invoice.InvoiceId, default))));
            cash.Count(success => success).Should().Be(1);
            var stored = await db.TuitionInvoices.AsNoTracking().Include(i => i.TuitionPayments).SingleAsync(i => i.InvoiceId == invoice.InvoiceId);
            stored.Status.Should().Be("Paid");
            stored.TuitionPayments.Should().ContainSingle(p => p.Status == "Confirmed" && p.PaymentMethod == "Cash");
            stored.TuitionPayments.Should().ContainSingle(p => p.Status == "Rejected" && p.BankAccountNumber == "0012345678");
            (await Execute(student.UserId, async s => { await s.CheckoutAsync(invoice.InvoiceId, default); })).Should().BeFalse();
            // The new index must permit multiple completed session cycles within the same month.
            classroom.FeeType = "PerSession";
            classroom.ClassSettings!.TuitionCycleSessions = 2;
            classroom.ClassSettings.TuitionPerSessionPricing = true;
            for (var day = 1; day <= 4; day++)
                db.ClassSessions.Add(new ClassSession { ClassId = classroom.ClassId,
                    Status = "Completed", Location = "Test",
                    StartDateTime = new DateTime(2026, 11, day, 2, 0, 0, DateTimeKind.Utc),
                    EndDateTime = new DateTime(2026, 11, day, 3, 0, 0, DateTimeKind.Utc) });
            await db.SaveChangesAsync();
            testTime = new DateTime(2026, 11, 10, 0, 0, 0, DateTimeKind.Utc);
            // Preview newly formed periods and persist exactly the same amounts through EF tracking.
            (await Execute(teacher.UserId, async s => {
                var input = new TuteClass.Application.Services.Tuition.Models.TuitionDatesInput(new DateOnly(2026, 11, 1), null, "Verify actual enrollment date");
                var preview = await s.ChangeDatesAsync(classroom.ClassId, student.StudentId, input, true, default);
                preview.Invoices.Should().HaveCount(2);
                preview.Invoices.Sum(i => i.After).Should().Be(2000000);
                var saved = await s.ChangeDatesAsync(classroom.ClassId, student.StudentId,
                    input with { ExpectedFingerprint = preview.Fingerprint }, false, default);
                saved.Invoices.Sum(i => i.After).Should().Be(preview.Invoices.Sum(i => i.After));
            })).Should().BeTrue();
            (await Execute(student.UserId, async s => { await s.ListAsync(classroom.ClassId, default); })).Should().BeTrue();
            (await Execute(student.UserId, async s => { await s.ListAsync(classroom.ClassId, default); })).Should().BeTrue();
            var cycles = await db.TuitionInvoices.AsNoTracking().Where(i => i.ClassId == classroom.ClassId && i.Month == 11).ToListAsync();
            cycles.Should().HaveCount(2);
            cycles.Should().OnlyContain(i => i.Units == 2 && i.CycleSessions == 2 && i.PeriodMonths == 0);
            cycles.Should().OnlyContain(i => i.Status == "Review" && i.ReviewDeadline == testTime.AddHours(48));
            testTime = testTime.AddHours(48);
            (await Execute(student.UserId, async s => { await s.ListAsync(classroom.ClassId, default); })).Should().BeTrue();
            cycles = await db.TuitionInvoices.AsNoTracking().Where(i => i.ClassId == classroom.ClassId && i.Month == 11).ToListAsync();
            cycles.Should().HaveCount(2);
            cycles.Should().OnlyContain(i => i.Status == "Unpaid" && i.PublishedAt == testTime);
        }
        finally
        {
            // Remove only records created by this fixture, respecting the existing FK order.
            await db.TuitionPayments.Where(p => p.Invoice.ClassId == classroom.ClassId).ExecuteDeleteAsync();
            await db.Set<TuteClass.Domain.Entities.Tuition.TuitionDateChange>().Where(c => c.ClassId == classroom.ClassId).ExecuteDeleteAsync();
            await db.TuitionInvoices.Where(i => i.ClassId == classroom.ClassId).ExecuteDeleteAsync();
            await db.ClassSessions.Where(s => s.ClassId == classroom.ClassId).ExecuteDeleteAsync();
            await db.ClassStudents.Where(s => s.ClassId == classroom.ClassId).ExecuteDeleteAsync();
            await db.ClassSettings.Where(s => s.ClassId == classroom.ClassId).ExecuteDeleteAsync();
            await db.Classes.Where(c => c.ClassId == classroom.ClassId).ExecuteDeleteAsync();
            await db.TeacherProfiles.Where(t => t.TeacherId == teacher.TeacherId).ExecuteDeleteAsync();
            await db.StudentProfiles.Where(s => s.StudentId == student.StudentId).ExecuteDeleteAsync();
            await db.Users.Where(u => u.UserId == teacher.UserId || u.UserId == student.UserId).ExecuteDeleteAsync();
        }
    }
}
