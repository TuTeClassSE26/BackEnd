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

using TuteClass.Application.UnitTests.Services.Assignments;

namespace TuteClass.Application.UnitTests.Services.Tuition;

[Collection("anticheat_test")]
public sealed class TuitionPostgresTests(AntiCheatPostgresFixture fixture)
{
    [PostgresFact]
    public async Task ConcurrentAutomaticBillingReportingAndCashCollection_ProduceOnlyOneInvoiceAndActivePayment()
    {
        await using var db = fixture.Context();
        (await db.Database.CanConnectAsync()).Should().BeTrue("a connection failure must not be reported as a passing test");
        var suffix = Guid.NewGuid().ToString("N");
        var teacher = new TeacherProfile { BankName = "970436", BankAccountNumber = "0012345678", BankAccountHolderName = "TEST TEACHER",
            User = new User { Email = $"tuition-teacher-{suffix}@test.invalid", FullName = "Tuition integration teacher", Provider = "local", Status = "Active",
                RoleId = await db.Roles.Where(r => r.RoleName == "Teacher").Select(r => r.RoleId).SingleAsync() } };
        var student = new StudentProfile { User = new User { Email = $"tuition-student-{suffix}@test.invalid", FullName = "Nguyễn Minh Anh", Provider = "local", Status = "Active",
            RoleId = await db.Roles.Where(r => r.RoleName == "Student").Select(r => r.RoleId).SingleAsync() } };
        var subject = await db.Subjects.FirstOrDefaultAsync();
        if (subject is null)
        {
            subject = new TuteClass.Domain.Entities.Subjects.Subject { SubjectName = "Test", NormalizedName = $"test-{suffix}", Status = "Active" };
            db.Subjects.Add(subject);
            await db.SaveChangesAsync();
        }
        var classroom = new ClassEntity { Teacher = teacher, SubjectId = subject.SubjectId,
            ClassName = $"Tuition verification {suffix}", NormalizedClassName = $"TUITION VERIFICATION {suffix}",
            GradeLevel = "University", Status = "Active", FeeType = "Monthly", FeeAmount = 500000,
            ClassSettings = new ClassSettings { TuitionCycleMonths = 1, TuitionStartMonth = 10,
                TuitionStartDate = new DateOnly(2026, 10, 1), TuitionEndDate = new DateOnly(2026, 10, 5) } };
        classroom.ClassStudents.Add(new ClassStudent { Student = student, Status = "Active", JoinedAt = new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc) });
        classroom.ClassSessions.Add(new ClassSession { Status = "Completed", Location = "Test",
            StartDateTime = new DateTime(2026, 10, 2, 2, 0, 0, DateTimeKind.Utc),
            EndDateTime = new DateTime(2026, 10, 2, 3, 0, 0, DateTimeKind.Utc) });
        db.Classes.Add(classroom);
        await db.SaveChangesAsync();
        try
        {
            var testTime = new DateTime(2026, 10, 6, 0, 0, 0, DateTimeKind.Utc);
            async Task<bool> Execute(Guid userId, Func<TuitionService, Task> operation)
            {
                await using var context = fixture.Context();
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

    [PostgresFact]
    public Task DraftDateAdjustment_IsPersisted_AndSurvivesLaterReconciliation() =>
        AdjustDraftScenario(sessionDays: 2, expectedBefore: [2], newStart: 2, expectedAfter: [1]);

    // The student also holds an earlier invoice whose cycle is already full: adjusting the later one must not touch it.
    [PostgresFact]
    public Task AdjustingLaterDraft_KeepsEarlierOpenInvoice_AndPeriodOrder() =>
        AdjustDraftScenario(sessionDays: 5, expectedBefore: [3, 2], newStart: 5, expectedAfter: [3, 1]);

    private async Task AdjustDraftScenario(int sessionDays, int[] expectedBefore, int newStart, int[] expectedAfter)
    {
        await using var db = fixture.Context();
        var suffix = Guid.NewGuid().ToString("N");
        var teacher = new TeacherProfile { BankName = "970436", BankAccountNumber = "0012345678", BankAccountHolderName = "TEST TEACHER",
            User = new User { Email = $"tuition-teacher-{suffix}@test.invalid", FullName = "Tuition adjust teacher", Provider = "local", Status = "Active",
                RoleId = await db.Roles.Where(r => r.RoleName == "Teacher").Select(r => r.RoleId).SingleAsync() } };
        var students = new List<StudentProfile>();
        foreach (var name in new[] { "Bảo Khang", "Đức Anh" })
            students.Add(new StudentProfile { User = new User { Email = $"tuition-student-{Guid.NewGuid():N}@test.invalid", FullName = name, Provider = "local", Status = "Active",
                RoleId = await db.Roles.Where(r => r.RoleName == "Student").Select(r => r.RoleId).SingleAsync() } });
        var subject = await db.Subjects.FirstOrDefaultAsync();
        if (subject is null)
        {
            subject = new TuteClass.Domain.Entities.Subjects.Subject { SubjectName = "Test", NormalizedName = $"test-{suffix}", Status = "Active" };
            db.Subjects.Add(subject);
            await db.SaveChangesAsync();
        }
        var classroom = new ClassEntity { Teacher = teacher, SubjectId = subject.SubjectId,
            ClassName = $"Tuition adjust {suffix}", NormalizedClassName = $"TUITION ADJUST {suffix}",
            GradeLevel = "University", Status = "Active", FeeType = "PerSession", FeeAmount = 1000,
            ClassSettings = new ClassSettings { TuitionCycleSessions = 3, TuitionPerSessionPricing = true } };
        foreach (var student in students)
            classroom.ClassStudents.Add(new ClassStudent { Student = student, Status = "Active", JoinedAt = new DateTime(2026, 10, 30, 0, 0, 0, DateTimeKind.Utc) });
        for (var day = 1; day <= sessionDays; day++)
            classroom.ClassSessions.Add(new ClassSession { Status = "Completed", Location = "Test",
                StartDateTime = new DateTime(2026, 11, day, 2, 0, 0, DateTimeKind.Utc),
                EndDateTime = new DateTime(2026, 11, day, 3, 0, 0, DateTimeKind.Utc) });
        db.Classes.Add(classroom);
        await db.SaveChangesAsync();
        try
        {
            var now = new DateTime(2026, 11, 10, 0, 0, 0, DateTimeKind.Utc);
            async Task<T> Run<T>(Guid userId, Func<TuitionService, Task<T>> operation)
            {
                await using var context = fixture.Context();
                var current = new Mock<ICurrentUser>();
                current.SetupGet(x => x.IsAuthenticated).Returns(true);
                current.SetupGet(x => x.UserId).Returns(userId);
                var clock = new Mock<IDateTime>();
                clock.SetupGet(x => x.UtcNow).Returns(now);
                var realtime = new Mock<INotificationRealtimePublisher>();
                realtime.Setup(x => x.PublishTuitionChangedAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
                var service = new TuitionService(new TuitionRepository(context), new UserRepository(context), current.Object,
                    context, clock.Object, realtime.Object, NullLogger<TuitionService>.Instance);
                return await operation(service);
            }
            Task<IReadOnlyList<TuteClass.Domain.Entities.Tuition.TuitionInvoice>> Invoices() => db.TuitionInvoices.AsNoTracking().Include(i => i.Sessions)
                .Where(i => i.ClassId == classroom.ClassId).OrderBy(i => i.StudentId).ThenBy(i => i.PeriodNumber).ToListAsync()
                .ContinueWith(t => (IReadOnlyList<TuteClass.Domain.Entities.Tuition.TuitionInvoice>)t.Result);

            await Run(teacher.UserId, s => s.ListAsync(classroom.ClassId, default));
            var target = students[0];
            var before = (await Invoices()).Where(i => i.StudentId == target.StudentId).OrderBy(i => i.PeriodNumber).ToList();
            before.Select(i => i.Units).Should().Equal(expectedBefore);
            var draft = before.Last();

            var input = new TuitionDatesInput(new DateOnly(2026, 11, newStart), null, "Hoc sinh nghi", InvoiceId: draft.InvoiceId);
            var preview = await Run(teacher.UserId, s => s.ChangeDatesAsync(classroom.ClassId, target.StudentId, input, true, default));
            await Run(teacher.UserId, s => s.ChangeDatesAsync(classroom.ClassId, target.StudentId, input with { ExpectedFingerprint = preview.Fingerprint }, false, default));

            async Task AssertAdjusted()
            {
                var mine = (await Invoices()).Where(i => i.StudentId == target.StudentId).OrderBy(i => i.PeriodNumber).ToList();
                mine.Select(i => i.PeriodNumber).Should().Equal(Enumerable.Range(1, expectedAfter.Length));
                mine.Select(i => i.Units).Should().Equal(expectedAfter);
                mine.Last().Amount.Should().Be(1000 * expectedAfter.Last());
                var dates = await Run(teacher.UserId, s => s.GetDatesAsync(classroom.ClassId, target.StudentId, default, mine.Last().InvoiceId));
                dates.StartDate.Should().Be(new DateOnly(2026, 11, newStart));
            }
            await AssertAdjusted();
            await Run(teacher.UserId, s => s.ListAsync(classroom.ClassId, default));
            await AssertAdjusted();
            now = now.AddMinutes(10);
            await Run(teacher.UserId, s => s.ListAsync(classroom.ClassId, default));
            await AssertAdjusted();
        }
        finally
        {
            await db.TuitionPayments.Where(p => p.Invoice.ClassId == classroom.ClassId).ExecuteDeleteAsync();
            await db.Set<TuteClass.Domain.Entities.Tuition.TuitionDateChange>().Where(c => c.ClassId == classroom.ClassId).ExecuteDeleteAsync();
            await db.TuitionInvoices.Where(i => i.ClassId == classroom.ClassId).ExecuteDeleteAsync();
            await db.ClassSessions.Where(s => s.ClassId == classroom.ClassId).ExecuteDeleteAsync();
            await db.ClassStudents.Where(s => s.ClassId == classroom.ClassId).ExecuteDeleteAsync();
            await db.ClassSettings.Where(s => s.ClassId == classroom.ClassId).ExecuteDeleteAsync();
            await db.Classes.Where(c => c.ClassId == classroom.ClassId).ExecuteDeleteAsync();
            await db.TeacherProfiles.Where(t => t.TeacherId == teacher.TeacherId).ExecuteDeleteAsync();
            await db.StudentProfiles.Where(s => students.Select(x => x.StudentId).Contains(s.StudentId)).ExecuteDeleteAsync();
            await db.Users.Where(u => u.UserId == teacher.UserId || students.Select(x => x.UserId).Contains(u.UserId)).ExecuteDeleteAsync();
        }
    }
}
