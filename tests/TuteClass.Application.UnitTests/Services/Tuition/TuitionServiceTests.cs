using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Tuition;
using TuteClass.Application.Services.Tuition.Models;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Schedules;
using TuteClass.Domain.Entities.Tuition;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Application.UnitTests.Services.Tuition;

public sealed class TuitionServiceTests
{
    private readonly Mock<ITuitionRepository> repository = new();
    private readonly Mock<IUserRepository> users = new();
    private readonly Mock<ICurrentUser> current = new();
    private readonly Mock<IUnitOfWork> uow = new();
    private readonly Mock<IDateTime> clock = new();
    private readonly Mock<INotificationRealtimePublisher> realtime = new();
    private readonly Guid teacherUserId = Guid.NewGuid();
    private readonly Guid studentUserId = Guid.NewGuid();
    private readonly ClassEntity classroom;
    private readonly TuitionInvoice invoice;
    private readonly TuitionService service;

    public TuitionServiceTests()
    {
        clock.SetupGet(x => x.UtcNow).Returns(new DateTime(2027, 1, 2, 5, 0, 0, DateTimeKind.Utc));
        current.SetupGet(x => x.IsAuthenticated).Returns(true);
        current.SetupGet(x => x.UserId).Returns(teacherUserId);
        var student = new StudentProfile { UserId = studentUserId, User = new User { UserId = studentUserId, FullName = "Nguyễn Minh Anh" } };
        classroom = new ClassEntity { ClassName = "Anh giao tiếp ĐH", FeeType = "PerSession", FeeAmount = 100000,
            Teacher = new TeacherProfile { UserId = teacherUserId, BankName = "970436", BankAccountNumber = "0012345678", BankAccountHolderName = "NGUYEN VAN A" },
            ClassSettings = new ClassSettings { TuitionCycleMonths = 3, TuitionStartMonth = 10, TuitionCycleSessions = 2 } };
        classroom.ClassStudents.Add(new ClassStudent { StudentId = student.StudentId, Student = student,
            Status = "Active", JoinedAt = new DateTime(2026, 10, 2, 0, 0, 0, DateTimeKind.Utc) });
        invoice = new TuitionInvoice { ClassId = classroom.ClassId, Class = classroom, StudentId = student.StudentId,
            Student = student, Status = "Unpaid", Month = 10, Year = 2026, PeriodMonths = 3, Amount = 200000 };
        repository.Setup(x => x.GetClassAsync(classroom.ClassId, It.IsAny<CancellationToken>())).ReturnsAsync(classroom);
        repository.Setup(x => x.GetInvoiceAsync(invoice.InvoiceId, It.IsAny<bool>(), It.IsAny<CancellationToken>())).ReturnsAsync(invoice);
        repository.Setup(x => x.GetClassInvoicesAsync(classroom.ClassId, It.IsAny<CancellationToken>())).ReturnsAsync(Array.Empty<TuitionInvoice>());
        repository.Setup(x => x.GetDateChangesAsync(classroom.ClassId, It.IsAny<CancellationToken>())).ReturnsAsync(Array.Empty<TuitionDateChange>());
        repository.Setup(x => x.ListAsync(It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>())).ReturnsAsync(new[] { invoice });
        repository.Setup(x => x.GetAccessibleClassIdsAsync(It.IsAny<Guid>(), It.IsAny<Guid?>(), It.IsAny<CancellationToken>())).ReturnsAsync(Array.Empty<Guid>());
        users.Setup(x => x.GetByIdWithProfilesAsync(studentUserId, true, It.IsAny<CancellationToken>())).ReturnsAsync(
            new User { UserId = studentUserId, Role = new Role { RoleName = "Student" }, StudentProfile = student });
        uow.Setup(x => x.ExecuteInTransactionAsync(It.IsAny<Func<CancellationToken, Task>>(), It.IsAny<CancellationToken>()))
            .Returns((Func<CancellationToken, Task> operation, CancellationToken ct) => operation(ct));
        uow.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        realtime.Setup(x => x.PublishTuitionChangedAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        service = new TuitionService(repository.Object, users.Object, current.Object, uow.Object, clock.Object, realtime.Object, NullLogger<TuitionService>.Instance);
    }

    private void AsStudent() => current.SetupGet(x => x.UserId).Returns(studentUserId);
    private ReportTransferInput BankInput() => new(classroom.Teacher.BankName!, classroom.Teacher.BankAccountNumber!, classroom.Teacher.BankAccountHolderName!);
    private void Session(int month, int day, string status = "Completed") => classroom.ClassSessions.Add(new ClassSession {
        StartDateTime = new DateTime(2026, month, day, 2, 0, 0, DateTimeKind.Utc),
        EndDateTime = new DateTime(2026, month, day, 3, 0, 0, DateTimeKind.Utc), Status = status });
    private void Pending() { invoice.Status = "Pending"; invoice.TuitionPayments.Add(new TuitionPayment { Status = "Pending", PaymentMethod = "VietQR" }); }

    [Fact]
    public async Task ListingAsStudent_AutomaticallyCreatesMonthlyFeesWithoutTeacherClosing()
    {
        AsStudent(); classroom.FeeType = "Monthly";
        classroom.ClassSettings!.TuitionCycleMonths = 1;
        classroom.ClassSettings.TuitionStartDate = new DateOnly(2026, 10, 1);
        classroom.ClassSettings.TuitionEndDate = new DateOnly(2026, 10, 31);
        clock.SetupGet(x => x.UtcNow).Returns(new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc));
        Session(10, 3); Session(10, 4); Session(10, 5);
        repository.Setup(x => x.GetAccessibleClassIdsAsync(studentUserId, classroom.ClassId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { classroom.ClassId });
        await service.ListAsync(classroom.ClassId, default);
        repository.Verify(x => x.AddInvoicesAsync(It.Is<IEnumerable<TuitionInvoice>>(items =>
            items.Single().Month == 10 && items.Single().Units == 3 && items.Single().Amount == 300000 && items.Single().Status == "Unpaid"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AutomaticFees_PreservePastDeadlineAndDoNotCreateDuplicatePeriods()
    {
        classroom.FeeType = "Monthly";
        classroom.ClassSettings!.TuitionCycleMonths = 1;
        classroom.ClassSettings.TuitionStartDate = new DateOnly(2026, 10, 1);
        Session(10, 3); Session(11, 8);
        clock.SetupGet(x => x.UtcNow).Returns(new DateTime(2026, 11, 10, 0, 0, 0, DateTimeKind.Utc));
        repository.Setup(x => x.GetAccessibleClassIdsAsync(teacherUserId, classroom.ClassId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { classroom.ClassId });
        var added = new List<TuitionInvoice>();
        repository.Setup(x => x.AddInvoicesAsync(It.IsAny<IEnumerable<TuitionInvoice>>(), It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<TuitionInvoice>, CancellationToken>((items, _) => added.AddRange(items)).Returns(Task.CompletedTask);
        repository.Setup(x => x.GetClassInvoicesAsync(classroom.ClassId, It.IsAny<CancellationToken>())).ReturnsAsync(added);
        await service.ListAsync(classroom.ClassId, default);
        await service.ListAsync(classroom.ClassId, default);
        added.Should().HaveCount(2);
        added.Single(i => i.Month == 10).DueDate.Should().Be(new DateTime(2026, 11, 7, 17, 0, 0, DateTimeKind.Utc));
        added.Single(i => i.Month == 11).Status.Should().Be("Draft");
    }

    [Fact]
    public async Task PerSession_AutomaticallyIssuesCompletedPeriod_FromStudentJoiningDate()
    {
        AsStudent(); classroom.ClassSettings!.TuitionPerSessionPricing = true;
        Session(10, 1); Session(10, 3); Session(11, 8); Session(12, 4, "Cancelled");
        repository.Setup(x => x.GetAccessibleClassIdsAsync(studentUserId, classroom.ClassId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { classroom.ClassId });
        await service.ListAsync(classroom.ClassId, default);
        repository.Verify(x => x.AddInvoicesAsync(It.Is<IEnumerable<TuitionInvoice>>(items =>
            items.Single().Units == 2 && items.Single().Amount == 200000 && items.Single().CycleSessions == 2
            && items.Single().Month == 10 && items.Single().Status == "Review"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task Checkout_MonthlyDescriptionMatchesRequestedFormat()
    {
        AsStudent(); invoice.PeriodMonths = 1; classroom.ClassName = "Toán 9A";
        var checkout = await service.CheckoutAsync(invoice.InvoiceId, default);
        checkout.TransferContent.Should().Be("Toan9A-T10/2026-MinhAnh");
        checkout.QrTransferContent.Should().Be(checkout.TransferContent);
    }

    [Fact]
    public async Task SessionCycles_CanCreateMultipleInvoicesInSameMonth_AndExcludeCancelledSessions()
    {
        AsStudent(); classroom.ClassSettings!.TuitionPerSessionPricing = true;
        Session(10, 3); Session(10, 4); Session(10, 5, "Cancelled"); Session(10, 6); Session(10, 7);
        repository.Setup(x => x.GetAccessibleClassIdsAsync(studentUserId, classroom.ClassId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { classroom.ClassId });
        var issued = new List<TuitionInvoice>();
        repository.Setup(x => x.AddInvoicesAsync(It.IsAny<IEnumerable<TuitionInvoice>>(), It.IsAny<CancellationToken>()))
            .Callback<IEnumerable<TuitionInvoice>, CancellationToken>((items, _) => issued.AddRange(items)).Returns(Task.CompletedTask);
        repository.Setup(x => x.GetClassInvoicesAsync(classroom.ClassId, It.IsAny<CancellationToken>())).ReturnsAsync(issued);
        await service.ListAsync(classroom.ClassId, default);
        await service.ListAsync(classroom.ClassId, default);
        issued.Should().HaveCount(2);
        issued.Select(i => i.PeriodStart).Should().OnlyHaveUniqueItems();
        issued.Should().OnlyContain(i => i.Units == 2 && i.CycleSessions == 2 && i.Amount == 200000 && i.PeriodMonths == 0);
        issued.Select(i => i.PeriodNumber).Should().Equal(1, 2);
    }

    [Fact]
    public async Task PerSession_UnfinishedPeriodCannotBeIssuedOrPaid()
    {
        AsStudent(); invoice.FeeType = "PerSession"; classroom.ClassSettings!.TuitionPerSessionPricing = true; Session(10, 3);
        clock.SetupGet(x => x.UtcNow).Returns(new DateTime(2026, 10, 10, 0, 0, 0, DateTimeKind.Utc));
        repository.Setup(x => x.GetAccessibleClassIdsAsync(studentUserId, classroom.ClassId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { classroom.ClassId });
        await service.ListAsync(classroom.ClassId, default);
        repository.Verify(x => x.AddInvoicesAsync(It.Is<IEnumerable<TuitionInvoice>>(items =>
            items.Single().Status == "Draft" && items.Single().Units == 1), It.IsAny<CancellationToken>()), Times.Once);
        await FluentActions.Awaiting(() => service.CheckoutAsync(invoice.InvoiceId, default)).Should().ThrowAsync<ConflictException>();
        await FluentActions.Awaiting(() => service.ReportTransferAsync(invoice.InvoiceId, BankInput(), default)).Should().ThrowAsync<ConflictException>();
    }

    [Theory]
    [InlineData(10, 2026, "Ky1/2026")]
    [InlineData(1, 2027, "Ky2/2027")]
    public async Task Checkout_TermIncludesOrdinalAndYear(int month, int year, string label)
    {
        AsStudent(); invoice.Month = month; invoice.Year = year; invoice.PeriodNumber = month == 10 ? 1 : 2; classroom.ClassName = "Toán9A";
        var checkout = await service.CheckoutAsync(invoice.InvoiceId, default);
        checkout.TransferContent.Should().Be($"Toan9A-{label}-MinhAnh");
        checkout.TransferContent.Length.Should().BeLessThanOrEqualTo(25);
    }

    [Fact]
    public async Task ReportTransfer_LocksQrAndFurtherRequests_AndDoesNotMarkPaid()
    {
        AsStudent();
        await service.ReportTransferAsync(invoice.InvoiceId, BankInput(), default);
        invoice.Status.Should().Be("Pending");
        invoice.TuitionPayments.Single().Status.Should().Be("Pending");
        invoice.TuitionPayments.Single().ReviewedAt.Should().BeNull();
        await FluentActions.Awaiting(() => service.CheckoutAsync(invoice.InvoiceId, default)).Should().ThrowAsync<ConflictException>();
        await FluentActions.Awaiting(() => service.ReportTransferAsync(invoice.InvoiceId, BankInput(), default)).Should().ThrowAsync<ConflictException>();
        invoice.TuitionPayments.Should().HaveCount(1);
    }

    [Fact]
    public async Task RejectingReport_ReturnsUnpaid_AndAllowsStudentToOpenQrAndReportAgain()
    {
        Pending();
        await service.ReviewAsync(invoice.InvoiceId, false, default);
        invoice.Status.Should().Be("Unpaid");
        invoice.TuitionPayments.Single().Status.Should().Be("Rejected");
        AsStudent();
        await service.CheckoutAsync(invoice.InvoiceId, default);
        await service.ReportTransferAsync(invoice.InvoiceId, BankInput(), default);
        invoice.TuitionPayments.Should().HaveCount(2);
        invoice.Status.Should().Be("Pending");
    }

    [Fact]
    public async Task ConfirmingReport_MarksPaid_AndPreservesReportedBankAccount()
    {
        AsStudent(); await service.ReportTransferAsync(invoice.InvoiceId, BankInput(), default);
        classroom.Teacher.BankAccountNumber = "999999999";
        current.SetupGet(x => x.UserId).Returns(teacherUserId);
        await service.ReviewAsync(invoice.InvoiceId, true, default);
        invoice.Status.Should().Be("Paid");
        var payment = invoice.TuitionPayments.Single();
        payment.Status.Should().Be("Confirmed"); payment.BankAccountNumber.Should().Be("0012345678");
        payment.ReviewedByUserId.Should().Be(teacherUserId);
        realtime.Verify(x => x.PublishTuitionChangedAsync(studentUserId, classroom.ClassId, It.IsAny<CancellationToken>()), Times.AtLeastOnce);
        AsStudent();
        await FluentActions.Awaiting(() => service.CheckoutAsync(invoice.InvoiceId, default)).Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task Cash_TeacherRecordsPaymentWithoutStudentAction_CannotCollectTwice()
    {
        await service.ReceiveCashAsync(invoice.InvoiceId, default);
        invoice.Status.Should().Be("Paid");
        invoice.TuitionPayments.Single().PaymentMethod.Should().Be("Cash");
        await FluentActions.Awaiting(() => service.ReceiveCashAsync(invoice.InvoiceId, default)).Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task UnpaidInvoice_TeacherCanMoveTheDueDate()
    {
        var due = new DateOnly(2026, 11, 2);
        await service.ChangeDueDateAsync(invoice.InvoiceId, due, default);
        invoice.DueDate.AddHours(7).Date.Should().Be(new DateTime(2026, 11, 2));
        invoice.Status = "Draft";
        await FluentActions.Awaiting(() => service.ChangeDueDateAsync(invoice.InvoiceId, due, default)).Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task PendingTransfer_CannotBeRecordedAsCash()
    {
        Pending();
        await FluentActions.Awaiting(() => service.ReceiveCashAsync(invoice.InvoiceId, default)).Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task Student_CannotReviewOrRecordCash()
    {
        AsStudent(); Pending();
        await FluentActions.Awaiting(() => service.ReviewAsync(invoice.InvoiceId, true, default)).Should().ThrowAsync<ForbiddenException>();
        await FluentActions.Awaiting(() => service.ReceiveCashAsync(invoice.InvoiceId, default)).Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task FormerStudent_CanPayOwnOutstandingInvoice()
    {
        AsStudent(); classroom.ClassStudents.Single().Status = "Left";
        var checkout = await service.CheckoutAsync(invoice.InvoiceId, default);
        checkout.Amount.Should().Be(invoice.Amount);
    }

    [Fact]
    public async Task Checkout_PreservesLeadingZerosAndReturnsFullDescriptionWithSeparateQrReference()
    {
        AsStudent();
        var result = await service.CheckoutAsync(invoice.InvoiceId, default);
        result.AccountNumber.Should().Be("0012345678"); result.QrTransferContent.Length.Should().BeLessThanOrEqualTo(25);
        result.TransferContent.Should().EndWith("-Ky1/2026-MinhAnh");
        result.TransferContent.Should().NotContain(" ");
        result.QrTransferContent.Should().Be(result.TransferContent);
        result.QrUrl.Should().Contain("amount=200000").And.Contain("970436-0012345678");
    }

    [Fact]
    public async Task BankChangedAfterQrWasShown_ReportIsRejected()
    {
        AsStudent(); var input = BankInput(); classroom.Teacher.BankAccountNumber = "999999999";
        await FluentActions.Awaiting(() => service.ReportTransferAsync(invoice.InvoiceId, input, default)).Should().ThrowAsync<ConflictException>();
        invoice.Status.Should().Be("Unpaid"); invoice.TuitionPayments.Should().BeEmpty();
    }

    [Fact]
    public async Task MissingBank_PreventsCheckout()
    {
        AsStudent(); classroom.Teacher.BankName = null;
        await FluentActions.Awaiting(() => service.CheckoutAsync(invoice.InvoiceId, default)).Should().ThrowAsync<BadRequestException>();
    }

    [Fact]
    public async Task RealtimeFailure_DoesNotUndoSuccessfulPayment()
    {
        realtime.Setup(x => x.PublishTuitionChangedAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>())).ThrowsAsync(new Exception("offline"));
        await service.ReceiveCashAsync(invoice.InvoiceId, default);
        invoice.Status.Should().Be("Paid");
    }

    [Theory]
    [InlineData("Draft")]
    [InlineData("Review")]
    public async Task UnpublishedPeriod_CannotCheckoutOrReport(string status)
    {
        AsStudent(); invoice.Status = status;
        await FluentActions.Awaiting(() => service.CheckoutAsync(invoice.InvoiceId, default)).Should().ThrowAsync<ConflictException>();
        await FluentActions.Awaiting(() => service.ReportTransferAsync(invoice.InvoiceId, BankInput(), default)).Should().ThrowAsync<ConflictException>();
        invoice.TuitionPayments.Should().BeEmpty();
    }

    private void PrepareDateCorrection()
    {
        classroom.ClassSettings!.TuitionPerSessionPricing = true;
        Session(10, 1); Session(10, 3); Session(10, 4);
        invoice.FeeType = "PerSession"; invoice.UnitAmount = 100000;
        invoice.PeriodStart = classroom.ClassSessions.ElementAt(1).StartDateTime;
        invoice.PeriodEnd = classroom.ClassSessions.Last().EndDateTime;
        foreach (var s in classroom.ClassSessions.Skip(1)) invoice.Sessions.Add(new TuitionInvoiceSession
            { InvoiceId = invoice.InvoiceId, SessionId = s.SessionId, StartDateTime = s.StartDateTime, UnitAmount = 100000 });
        repository.Setup(x => x.GetClassInvoicesAsync(classroom.ClassId, It.IsAny<CancellationToken>())).ReturnsAsync(new[] { invoice });
    }

    [Fact]
    public async Task DraftDateCorrection_RequiresPreview_UpdatesPeriodAndRecordsHistory()
    {
        PrepareDateCorrection();
        invoice.Status = "Draft";
        var input = new TuitionDatesInput(new DateOnly(2026, 10, 4), null, "Nhập sai ngày bắt đầu", InvoiceId: invoice.InvoiceId);
        var preview = await service.ChangeDatesAsync(classroom.ClassId, invoice.StudentId, input, true, default);
        invoice.Amount.Should().Be(200000);
        preview.Invoices.Single().After.Should().Be(100000);
        await service.ChangeDatesAsync(classroom.ClassId, invoice.StudentId, input with { ExpectedFingerprint = preview.Fingerprint }, false, default);
        invoice.Amount.Should().Be(100000);
        invoice.Status.Should().Be("Draft");
        invoice.Sessions.Should().ContainSingle();
        classroom.ClassStudents.Single().TuitionStartDate.Should().BeNull();
        repository.Verify(x => x.AddDateChangeAsync(It.Is<TuitionDateChange>(c =>
            c.Reason == input.Reason && c.ChangedByUserId == teacherUserId && c.InvoiceChangesJson.Contains("\"Scope\":\"Period\"")), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData("Unpaid")]
    [InlineData("Paid")]
    [InlineData("Pending")]
    public async Task PublishedInvoice_DateCorrectionIsLocked(string status)
    {
        PrepareDateCorrection(); invoice.Status = status;
        await FluentActions.Awaiting(() => service.ChangeDatesAsync(classroom.ClassId, invoice.StudentId,
            new(new DateOnly(2026, 10, 4), null, "Sửa ngày", InvoiceId: invoice.InvoiceId), true, default)).Should().ThrowAsync<ConflictException>();
    }

    [Fact]
    public async Task DatePreview_ExpandsDraftOverride_AndDoesNotMutateTrackedData()
    {
        PrepareDateCorrection();
        invoice.Status = "Draft";
        classroom.ClassSettings!.TuitionCycleSessions = 2;
        var input = new TuitionDatesInput(new DateOnly(2026, 10, 1), null, "Correct start date", InvoiceId: invoice.InvoiceId);
        var originalStart = classroom.ClassStudents.Single().TuitionStartDate;
        var preview = await service.ChangeDatesAsync(classroom.ClassId, invoice.StudentId, input, true, default);
        preview.Invoices.Should().ContainSingle();
        preview.Invoices.Single().After.Should().Be(300000);
        invoice.Status.Should().Be("Draft");
        invoice.Sessions.Should().HaveCount(2);
        classroom.ClassStudents.Single().TuitionStartDate.Should().Be(originalStart);
        var repeated = await service.ChangeDatesAsync(classroom.ClassId, invoice.StudentId, input, true, default);
        repeated.Fingerprint.Should().Be(preview.Fingerprint);
        await service.ChangeDatesAsync(classroom.ClassId, invoice.StudentId,
            input with { ExpectedFingerprint = preview.Fingerprint }, false, default);
        invoice.Sessions.Should().HaveCount(3);
        invoice.Amount.Should().Be(300000);
        invoice.Status.Should().Be("Draft");
    }

    [Theory]
    [InlineData("Draft")]
    [InlineData("Review")]
    public async Task Dates_OpenInvoice_CycleStartsAtItsFirstSession(string status)
    {
        PrepareDateCorrection(); invoice.Status = status; invoice.PeriodNumber = 2;
        invoice.ReviewDeadline = clock.Object.UtcNow.AddHours(10);
        var dates = await service.GetDatesAsync(classroom.ClassId, invoice.StudentId, default, invoice.InvoiceId);
        dates.CycleStartDate.Should().Be(new DateOnly(2026, 10, 3));
        dates.CycleEndDate.Should().Be(new DateOnly(2026, 10, 4));
        dates.MinEndDate.Should().Be(new DateOnly(2026, 10, 3));
        dates.CycleNumber.Should().Be(2);
        dates.InvoiceId.Should().Be(invoice.InvoiceId);
        dates.Editable.Should().BeTrue();
    }

    [Fact]
    public async Task Dates_PublishedInvoice_CycleStartsAtNextSession_AndCannotOverlapBilledSessions()
    {
        PrepareDateCorrection(); invoice.Status = "Unpaid"; invoice.PeriodNumber = 1;
        Session(10, 10);
        var dates = await service.GetDatesAsync(classroom.ClassId, invoice.StudentId, default);
        dates.CycleStartDate.Should().Be(new DateOnly(2026, 10, 10));
        dates.MinStartDate.Should().Be(new DateOnly(2026, 10, 5));
        dates.CycleNumber.Should().Be(2);
        await FluentActions.Awaiting(() => service.ChangeDatesAsync(classroom.ClassId, invoice.StudentId,
            new(new DateOnly(2026, 10, 2), new DateOnly(2026, 10, 10), "Nghỉ học"), true, default)).Should().ThrowAsync<BadRequestException>();
    }

    [Fact]
    public async Task Dates_MonthlyClass_OpenInvoice_IsEditable()
    {
        PrepareDateCorrection();
        classroom.FeeType = "Monthly";
        invoice.FeeType = "Monthly";
        invoice.Status = "Draft";
        invoice.PeriodStart = new DateTime(2026, 9, 30, 17, 0, 0, DateTimeKind.Utc); // 2026-10-01 00:00 +07
        invoice.PeriodEnd = new DateTime(2026, 10, 31, 17, 0, 0, DateTimeKind.Utc);  // 2026-11-01 00:00 +07 (exclusive)
        var dates = await service.GetDatesAsync(classroom.ClassId, invoice.StudentId, default, invoice.InvoiceId);
        dates.Editable.Should().BeTrue();
        dates.CycleStartDate.Should().Be(new DateOnly(2026, 10, 1));
        dates.CycleEndDate.Should().Be(new DateOnly(2026, 10, 31));
        dates.LockedReason.Should().BeNull();
    }

    [Fact]
    public async Task Dates_FreeClass_IsNotEditable()
    {
        PrepareDateCorrection(); classroom.FeeType = "Free";
        var dates = await service.GetDatesAsync(classroom.ClassId, invoice.StudentId, default);
        dates.Editable.Should().BeFalse();
        dates.LockedReason.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task LastStudyDate_BeforeStartDate_IsRejected()
    {
        PrepareDateCorrection(); invoice.Status = "Draft"; invoice.PeriodNumber = 1;
        await FluentActions.Awaiting(() => service.ChangeDatesAsync(classroom.ClassId, invoice.StudentId,
            new(new DateOnly(2026, 10, 3), new DateOnly(2026, 10, 2), "Nghỉ học", InvoiceId: invoice.InvoiceId), true, default)).Should().ThrowAsync<ValidationException>();
    }

    [Fact]
    public async Task LastStudyDate_InsideOpenCycle_BillsOnlySessionsUpToThatDate_AndStaysDraft()
    {
        PrepareDateCorrection(); invoice.Status = "Draft"; invoice.PeriodNumber = 1;
        var input = new TuitionDatesInput(new DateOnly(2026, 10, 2), new DateOnly(2026, 10, 3), "Học sinh nghỉ học", InvoiceId: invoice.InvoiceId);
        var preview = await service.ChangeDatesAsync(classroom.ClassId, invoice.StudentId, input, true, default);
        var change = preview.Invoices.Single(i => i.InvoiceId == invoice.InvoiceId);
        change.Before.Should().Be(200000);
        change.After.Should().Be(100000);
        change.RemovedSessions.Should().Be(1);
        await service.ChangeDatesAsync(classroom.ClassId, invoice.StudentId, input with { ExpectedFingerprint = preview.Fingerprint }, false, default);
        classroom.ClassStudents.Single().TuitionEndDate.Should().BeNull();
        invoice.Amount.Should().Be(100000);
        invoice.Sessions.Should().ContainSingle();
        invoice.Status.Should().Be("Draft");
    }

    [Fact]
    public async Task AdjustedRangeWithNoCompletedSessions_KeepsDraftWithZeroAmount_AcrossSync()
    {
        classroom.FeeType = "PerSession";
        classroom.ClassSettings!.TuitionPerSessionPricing = true;
        clock.SetupGet(x => x.UtcNow).Returns(new DateTime(2026, 12, 20, 9, 0, 0, DateTimeKind.Utc));
        Session(12, 2); Session(12, 25, "Scheduled");
        var draft = new TuitionInvoice
        {
            ClassId = classroom.ClassId, Class = classroom, StudentId = invoice.StudentId, Student = invoice.Student,
            FeeType = "PerSession", Status = "Draft", PeriodNumber = 1, UnitAmount = 100000, Units = 1, Amount = 100000,
            PeriodStart = classroom.ClassSessions.First().StartDateTime,
            PeriodEnd = classroom.ClassSessions.First().EndDateTime
        };
        draft.Sessions.Add(new TuitionInvoiceSession { InvoiceId = draft.InvoiceId, SessionId = classroom.ClassSessions.First().SessionId, StartDateTime = classroom.ClassSessions.First().StartDateTime, UnitAmount = 100000 });
        var savedChanges = new List<TuitionDateChange>();
        repository.Setup(x => x.GetClassInvoicesAsync(classroom.ClassId, It.IsAny<CancellationToken>())).ReturnsAsync(new[] { draft });
        repository.Setup(x => x.AddDateChangeAsync(It.IsAny<TuitionDateChange>(), It.IsAny<CancellationToken>()))
            .Callback<TuitionDateChange, CancellationToken>((c, _) => savedChanges.Add(c)).Returns(Task.CompletedTask);
        repository.Setup(x => x.GetDateChangesAsync(classroom.ClassId, It.IsAny<CancellationToken>())).ReturnsAsync(savedChanges);
        repository.Setup(x => x.GetAccessibleClassIdsAsync(teacherUserId, classroom.ClassId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new[] { classroom.ClassId });

        var input = new TuitionDatesInput(new DateOnly(2026, 12, 21), new DateOnly(2026, 12, 31), "Tạm hoãn", InvoiceId: draft.InvoiceId);
        var preview = await service.ChangeDatesAsync(classroom.ClassId, invoice.StudentId, input, true, default);
        preview.Invoices.Single().After.Should().Be(0);
        await service.ChangeDatesAsync(classroom.ClassId, invoice.StudentId, input with { ExpectedFingerprint = preview.Fingerprint }, false, default);
        draft.Status.Should().Be("Draft");
        draft.Units.Should().Be(0);
        draft.Amount.Should().Be(0);

        // Re-running ListAsync reconciliation must preserve the Draft override and not delete it.
        await service.ListAsync(classroom.ClassId, default);
        repository.Verify(x => x.RemoveDraftInvoicesAsync(It.Is<IEnumerable<TuitionInvoice>>(items => items.Contains(draft)), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task PerSessionWithEffectiveFrom_EditingDraft_DoesNotRejectOldPublishedInvoices()
    {
        classroom.FeeType = "PerSession";
        classroom.ClassSettings!.TuitionPerSessionPricing = true;
        classroom.ClassSettings.TuitionEffectiveFrom = new DateTime(2026, 12, 1, 17, 0, 0, DateTimeKind.Utc); // 2026-12-02 +07
        clock.SetupGet(x => x.UtcNow).Returns(new DateTime(2026, 12, 20, 9, 0, 0, DateTimeKind.Utc));
        classroom.ClassStudents.Single().JoinedAt = new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc);
        Session(10, 1); Session(12, 2); Session(12, 4); Session(12, 22, "Scheduled");
        var oldPublished = new TuitionInvoice
        {
            ClassId = classroom.ClassId, Class = classroom, StudentId = invoice.StudentId, Student = invoice.Student,
            FeeType = "Monthly", Status = "Paid", PeriodNumber = 1, UnitAmount = 100000, Units = 1, Amount = 100000,
            PeriodStart = new DateTime(2026, 9, 30, 17, 0, 0, DateTimeKind.Utc),
            PeriodEnd = new DateTime(2026, 10, 31, 17, 0, 0, DateTimeKind.Utc)
        };
        oldPublished.Sessions.Add(new TuitionInvoiceSession { InvoiceId = oldPublished.InvoiceId, SessionId = classroom.ClassSessions.First().SessionId, StartDateTime = classroom.ClassSessions.First().StartDateTime, UnitAmount = 100000 });
        var draft = new TuitionInvoice
        {
            ClassId = classroom.ClassId, Class = classroom, StudentId = invoice.StudentId, Student = invoice.Student,
            FeeType = "PerSession", Status = "Draft", PeriodNumber = 2, UnitAmount = 100000, Units = 2, Amount = 200000,
            PeriodStart = classroom.ClassSessions.ElementAt(1).StartDateTime,
            PeriodEnd = classroom.ClassSessions.ElementAt(2).EndDateTime
        };
        foreach (var s in classroom.ClassSessions.Skip(1).Take(2))
            draft.Sessions.Add(new TuitionInvoiceSession { InvoiceId = draft.InvoiceId, SessionId = s.SessionId, StartDateTime = s.StartDateTime, UnitAmount = 100000 });
        repository.Setup(x => x.GetClassInvoicesAsync(classroom.ClassId, It.IsAny<CancellationToken>())).ReturnsAsync(new[] { oldPublished, draft });

        var input = new TuitionDatesInput(new DateOnly(2026, 12, 2), new DateOnly(2026, 12, 23), "đổi lớp", InvoiceId: draft.InvoiceId);
        var preview = await service.ChangeDatesAsync(classroom.ClassId, invoice.StudentId, input, true, default);
        await service.ChangeDatesAsync(classroom.ClassId, invoice.StudentId, input with { ExpectedFingerprint = preview.Fingerprint }, false, default);
        oldPublished.Status.Should().Be("Paid");
        oldPublished.Amount.Should().Be(100000);
        draft.Status.Should().Be("Draft");
        draft.Amount.Should().Be(200000); // Only completed sessions 12/02 and 12/04 (12/22 is future).
    }

    [Fact]
    public async Task Monthly_EditStartAndEndDate_CountsOnlyCompletedSessions_AndStaysDraft()
    {
        classroom.FeeType = "Monthly";
        classroom.ClassSettings!.TuitionCycleMonths = 1;
        classroom.ClassSettings.TuitionStartDate = new DateOnly(2026, 12, 1);
        classroom.ClassSettings.TuitionEndDate = new DateOnly(2026, 12, 31);
        clock.SetupGet(x => x.UtcNow).Returns(new DateTime(2026, 12, 20, 9, 0, 0, DateTimeKind.Utc));
        Session(12, 2); Session(12, 5); Session(12, 10); Session(12, 25, "Scheduled");
        var draft = new TuitionInvoice
        {
            ClassId = classroom.ClassId, Class = classroom, StudentId = invoice.StudentId, Student = invoice.Student,
            FeeType = "Monthly", Status = "Draft", PeriodNumber = 1, UnitAmount = 100000, Units = 3, Amount = 300000,
            PeriodStart = new DateTime(2026, 11, 30, 17, 0, 0, DateTimeKind.Utc),
            PeriodEnd = new DateTime(2026, 12, 31, 17, 0, 0, DateTimeKind.Utc)
        };
        foreach (var s in classroom.ClassSessions.Take(3))
            draft.Sessions.Add(new TuitionInvoiceSession { InvoiceId = draft.InvoiceId, SessionId = s.SessionId, StartDateTime = s.StartDateTime, UnitAmount = 100000 });
        repository.Setup(x => x.GetClassInvoicesAsync(classroom.ClassId, It.IsAny<CancellationToken>())).ReturnsAsync(new[] { draft });

        var input = new TuitionDatesInput(new DateOnly(2026, 12, 4), new DateOnly(2026, 12, 26), "Chỉnh khoảng ngày", InvoiceId: draft.InvoiceId);
        var preview = await service.ChangeDatesAsync(classroom.ClassId, invoice.StudentId, input, true, default);
        preview.Invoices.Single().After.Should().Be(200000);
        await service.ChangeDatesAsync(classroom.ClassId, invoice.StudentId, input with { ExpectedFingerprint = preview.Fingerprint }, false, default);
        draft.Status.Should().Be("Draft");
        draft.Units.Should().Be(2);
        draft.Amount.Should().Be(200000);
    }

    [Fact]
    public async Task StudentFromFirstClassDay_PublishedInvoiceIsLocked()
    {
        PrepareDateCorrection(); classroom.ClassStudents.Single().JoinedAt = new DateTime(2026, 10, 1, 0, 0, 0, DateTimeKind.Utc);
        await FluentActions.Awaiting(() => service.ChangeDatesAsync(classroom.ClassId, invoice.StudentId,
            new(new DateOnly(2026, 10, 4), null, "Sửa ngày", InvoiceId: invoice.InvoiceId), true, default)).Should().ThrowAsync<ConflictException>();
    }
}
