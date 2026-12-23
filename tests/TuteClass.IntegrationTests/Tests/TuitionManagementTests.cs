using System.Net;
using System.Text.Json.Nodes;
using TuteClass.IntegrationTests.Infrastructure;

namespace TuteClass.IntegrationTests.Tests;

/// <summary>
/// Module 7 - Tuition Management (TCMS-TUITION-*). Dùng hoá đơn "Unpaid" seed của lớp Toán 9A.
/// Không gọi cổng thanh toán thật: học sinh "báo đã chuyển khoản", giáo viên xác nhận.
/// </summary>
[Trait("Module", "Tuition Management")]
public sealed class TuitionManagementTests : IAsyncLifetime
{
    /// <summary>Tiền điều kiện: giáo viên đã khai báo tài khoản ngân hàng nhận học phí (dữ liệu test).</summary>
    public async Task InitializeAsync()
    {
        using var teacher = await ApiClient.LoginAsync(TestEnv.TeacherEmail);
        (await teacher.PutAsync("/api/users/me/bank", new { bankAccountNumber = "0000000001", bankName = "970436", bankAccountHolderName = "NGUYEN LAN TEST" }))
            .ShouldBeSuccess();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    private static readonly Guid ClassToan9A = Guid.Parse("a3b53a6f-749a-4dfe-9436-1e7225529ff1");

    private static async Task<JsonNode?> FindUnpaidInvoiceAsync(ApiClient client, string studentName)
    {
        var list = (await client.GetAsync($"/api/tuition?classId={ClassToan9A}")).ShouldBe(HttpStatusCode.OK).AsArray();
        return list.FirstOrDefault(i => i!["studentName"]!.GetValue<string>() == studentName && i["status"]!.GetValue<string>() == "Unpaid");
    }

    [Fact, Trait("TC", "TCMS-TUITION-01")]
    public async Task Teacher_Sees_All_Invoices_Student_Sees_Only_Own()
    {
        using var teacher = await ApiClient.LoginAsync(TestEnv.TeacherEmail);
        var all = (await teacher.GetAsync($"/api/tuition?classId={ClassToan9A}")).ShouldBe(HttpStatusCode.OK).AsArray();
        all.Select(i => i!["studentName"]!.GetValue<string>()).Distinct().Count().Should().BeGreaterThan(1);

        using var student = await ApiClient.LoginAsync(TestEnv.Student1Email);
        var mine = (await student.GetAsync("/api/tuition")).ShouldBe(HttpStatusCode.OK).AsArray();
        mine.Should().NotBeEmpty();
        mine.Select(i => i!["studentName"]!.GetValue<string>()).Distinct().Should().ContainSingle().Which.Should().Be("Minh Anh");
    }

    /// <summary>Hoá đơn "Draft" (tạm tính) học sinh nhìn thấy nhưng chưa được thanh toán.</summary>
    [Fact, Trait("TC", "TCMS-TUITION-03")]
    public async Task Draft_Invoice_Cannot_Be_Paid()
    {
        using var student = await ApiClient.LoginAsync(TestEnv.Student1Email);
        var draft = (await student.GetAsync("/api/tuition")).ShouldBe(HttpStatusCode.OK).AsArray()
            .FirstOrDefault(i => i!["status"]!.GetValue<string>() == "Draft");
        draft.Should().NotBeNull();
        var res = await student.PostAsync($"/api/tuition/{draft!["invoiceId"]!.GetValue<string>()}/report-transfer",
            new { bankBin = "970436", accountNumber = "0000000001", accountHolder = "NGUYEN LAN TEST" });
        ((int)res.Status).Should().BeOneOf(400, 409);
    }

    private static async Task ReportTransferAsync(ApiClient student, string invoiceId)
    {
        var checkout = (await student.GetAsync($"/api/tuition/{invoiceId}/checkout")).ShouldBe(HttpStatusCode.OK);
        (await student.PostAsync($"/api/tuition/{invoiceId}/report-transfer", new
        {
            bankBin = checkout["bankBin"]!.GetValue<string>(),
            accountNumber = checkout["accountNumber"]!.GetValue<string>(),
            accountHolder = checkout["accountHolder"]!.GetValue<string>(),
        })).ShouldBe(HttpStatusCode.NoContent);
    }

    [Fact, Trait("TC", "TCMS-TUITION-03")]
    public async Task Student_Reports_Transfer_Then_Teacher_Confirms_Received()
    {
        using var student = await ApiClient.LoginAsync(TestEnv.Student1Email);
        var invoice = await FindUnpaidInvoiceAsync(student, "Minh Anh");
        invoice.Should().NotBeNull("cần hoá đơn Unpaid seed của Minh Anh (reset stack nếu đã dùng)");
        var id = invoice!["invoiceId"]!.GetValue<string>();

        await ReportTransferAsync(student, id);
        (await TestDb.ScalarAsync<string>("""SELECT "Status" FROM "TuitionInvoices" WHERE "InvoiceId" = @i""", ("i", Guid.Parse(id)))).Should().Be("Pending");

        using var teacher = await ApiClient.LoginAsync(TestEnv.TeacherEmail);
        (await teacher.PostAsync($"/api/tuition/{id}/received")).ShouldBe(HttpStatusCode.NoContent);
        (await TestDb.ScalarAsync<string>("""SELECT "Status" FROM "TuitionInvoices" WHERE "InvoiceId" = @i""", ("i", Guid.Parse(id)))).Should().Be("Paid");
    }

    [Fact, Trait("TC", "TCMS-TUITION-02")]
    public async Task Teacher_Marks_Not_Received_Returns_Invoice_To_Unpaid()
    {
        using var student = await ApiClient.LoginAsync(TestEnv.Student2Email);
        var invoice = await FindUnpaidInvoiceAsync(student, "Bảo Khang");
        invoice.Should().NotBeNull();
        var id = invoice!["invoiceId"]!.GetValue<string>();
        await ReportTransferAsync(student, id);

        using var teacher = await ApiClient.LoginAsync(TestEnv.TeacherEmail);
        (await teacher.PostAsync($"/api/tuition/{id}/not-received")).ShouldBe(HttpStatusCode.NoContent);
        (await TestDb.ScalarAsync<string>("""SELECT "Status" FROM "TuitionInvoices" WHERE "InvoiceId" = @i""", ("i", Guid.Parse(id)))).Should().Be("Unpaid");
    }

    [Fact, Trait("TC", "TCMS-TUITION-02")]
    public async Task Teacher_Records_Cash_Payment()
    {
        using var teacher = await ApiClient.LoginAsync(TestEnv.TeacherEmail);
        var invoice = await FindUnpaidInvoiceAsync(teacher, "Hoàng Phúc");
        invoice.Should().NotBeNull();
        var id = Guid.Parse(invoice!["invoiceId"]!.GetValue<string>());

        (await teacher.PostAsync($"/api/tuition/{id}/cash")).ShouldBe(HttpStatusCode.NoContent);
        (await TestDb.ScalarAsync<string>("""SELECT "Status" FROM "TuitionInvoices" WHERE "InvoiceId" = @i""", ("i", id))).Should().Be("Paid");

        // Thu tiền mặt lần 2 trên hoá đơn đã Paid phải bị từ chối
        var again = await teacher.PostAsync($"/api/tuition/{id}/cash");
        ((int)again.Status).Should().BeOneOf(400, 409);
    }

    [Fact, Trait("TC", "TCMS-TUITION-02")]
    public async Task Student_Cannot_Confirm_Own_Payment()
    {
        using var student = await ApiClient.LoginAsync(TestEnv.Student1Email);
        var list = (await student.GetAsync("/api/tuition")).ShouldBe(HttpStatusCode.OK).AsArray();
        var id = list.First()!["invoiceId"]!.GetValue<string>();
        var res = await student.PostAsync($"/api/tuition/{id}/received");
        ((int)res.Status).Should().BeOneOf(403, 404);
    }

    [Fact, Trait("TC", "TCMS-TUITION-02")]
    public async Task Teacher_Changes_Due_Date()
    {
        using var teacher = await ApiClient.LoginAsync(TestEnv.TeacherEmail);
        var invoice = await FindUnpaidInvoiceAsync(teacher, "Mai Chi");
        invoice.Should().NotBeNull();
        var id = Guid.Parse(invoice!["invoiceId"]!.GetValue<string>());
        var newDue = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(20));
        (await teacher.PutAsync($"/api/tuition/{id}/due-date", new { dueDate = newDue.ToString("yyyy-MM-dd") })).ShouldBe(HttpStatusCode.NoContent);
        var due = await TestDb.ScalarAsync<DateTime>("""SELECT "DueDate" FROM "TuitionInvoices" WHERE "InvoiceId" = @i""", ("i", id));
        (due.ToUniversalTime().AddHours(7)).Date.Should().Be(newDue.ToDateTime(TimeOnly.MinValue), "hạn nộp lưu UTC, quy đổi về ngày VN phải đúng ngày đã chọn");
    }
}
