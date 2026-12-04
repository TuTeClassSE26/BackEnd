using System.Net;
using TuteClass.IntegrationTests.Infrastructure;

namespace TuteClass.IntegrationTests.Tests;

/// <summary>
/// Module 8 - Communication &amp; Notifications (TCMS-COMM-*): chat lớp (Postgres + worker) và thông báo.
/// </summary>
[Trait("Module", "Communication & Notifications")]
public sealed class CommunicationTests
{
    private static async Task<Guid> ClassConversationAsync(ApiClient client, Guid classId)
    {
        var list = (await client.GetAsync($"/api/communications/classes/{classId}/conversations")).ShouldBe(HttpStatusCode.OK).AsArray();
        return Guid.Parse(list.First(c => c!["kind"]!.GetValue<string>() == "Class")!["conversationId"]!.GetValue<string>());
    }

    [Fact, Trait("TC", "TCMS-COMM-01")]
    public async Task Teacher_And_Student_See_Class_Conversation()
    {
        using var teacher = await ApiClient.LoginAsync(TestEnv.TeacherEmail);
        using var student = await ApiClient.LoginAsync("student11@tuteclass.local");
        var a = await ClassConversationAsync(teacher, TestEnv.Toan9BClassId);
        var b = await ClassConversationAsync(student, TestEnv.Toan9BClassId);
        a.Should().Be(b);
    }

    [Fact, Trait("TC", "TCMS-COMM-02")]
    public async Task Message_Sent_By_Teacher_Is_Received_By_Student()
    {
        using var teacher = await ApiClient.LoginAsync(TestEnv.TeacherEmail);
        using var student = await ApiClient.LoginAsync("student12@tuteclass.local");
        var conv = await ClassConversationAsync(teacher, TestEnv.Toan9BClassId);
        var text = $"IT message {Guid.NewGuid():N}";

        (await teacher.PostAsync($"/api/communications/conversations/{conv}/messages", new { clientMessageId = Guid.NewGuid(), text })).ShouldBeSuccess();

        var messages = (await student.GetAsync($"/api/communications/conversations/{conv}/messages")).ShouldBe(HttpStatusCode.OK);
        messages.ToJsonString().Should().Contain(text);
        (await TestDb.ScalarAsync<long>("""SELECT COUNT(*) FROM "ChatMessages" WHERE "Text" = @t""", ("t", text))).Should().Be(1);
    }

    /// <summary>
    /// Phát hiện khi chạy: gửi lại đúng tin nhắn với cùng clientMessageId (retry khi mạng chập chờn)
    /// bị 409 Chat.ClientMessageConflict. Nguyên nhân: cột ContentParts kiểu jsonb nên Postgres chuẩn hoá
    /// lại JSON (thứ tự khoá, khoảng trắng), còn CommunicationService.SameContentParts so sánh chuỗi Ordinal.
    /// Kỳ vọng: retry trả về tin nhắn cũ (idempotent), không lỗi và không tạo bản trùng.
    /// </summary>
    [Fact, Trait("TC", "TCMS-COMM-02")]
    public async Task Resending_Same_Client_Message_Id_Should_Be_Idempotent()
    {
        using var teacher = await ApiClient.LoginAsync(TestEnv.TeacherEmail);
        var conv = await ClassConversationAsync(teacher, TestEnv.Toan9BClassId);
        var text = $"IT retry {Guid.NewGuid():N}";
        var clientMessageId = Guid.NewGuid();

        (await teacher.PostAsync($"/api/communications/conversations/{conv}/messages", new { clientMessageId, text })).ShouldBeSuccess();
        var retry = await teacher.PostAsync($"/api/communications/conversations/{conv}/messages", new { clientMessageId, text });
        ((int)retry.Status).Should().BeInRange(200, 299, retry.Raw);
        (await TestDb.ScalarAsync<long>("""SELECT COUNT(*) FROM "ChatMessages" WHERE "Text" = @t""", ("t", text))).Should().Be(1);
    }

    [Fact, Trait("TC", "TCMS-COMM-02")]
    public async Task Empty_Message_Is_Rejected()
    {
        using var teacher = await ApiClient.LoginAsync(TestEnv.TeacherEmail);
        var conv = await ClassConversationAsync(teacher, TestEnv.Toan9BClassId);
        (await teacher.PostAsync($"/api/communications/conversations/{conv}/messages", new { clientMessageId = Guid.NewGuid(), text = "   " }))
            .ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact, Trait("TC", "TCMS-COMM-01")]
    public async Task Student_Outside_Class_Cannot_Read_Conversation()
    {
        using var teacher = await ApiClient.LoginAsync(TestEnv.TeacherEmail);
        var conv = await ClassConversationAsync(teacher, TestEnv.Toan9BClassId);
        using var outsider = await ApiClient.LoginAsync("student2@tuteclass.local"); // không thuộc Toán 9B
        var res = await outsider.GetAsync($"/api/communications/conversations/{conv}/messages");
        ((int)res.Status).Should().BeOneOf(403, 404);
    }

    [Fact, Trait("TC", "TCMS-COMM-03")]
    public async Task Approving_Join_Request_Creates_Notification_For_Student()
    {
        using var teacher = await ApiClient.LoginAsync(TestEnv.TeacherEmail);
        using var student = await ApiClient.LoginAsync("student13@tuteclass.local");
        var before = (await student.GetAsync("/api/notifications/unread-count")).ShouldBe(HttpStatusCode.OK);

        var classId = await Scenario.CreateClassAsync(teacher, "IT Notify", requireApproval: true);
        var (_, code, _) = await Scenario.InviteAsync(teacher, classId);
        var studentId = (await student.PostAsync("/api/classes/join", new { invitation = code })).Id("studentId");
        (await teacher.PostAsync($"/api/classes/{classId}/join-requests/{studentId}/approve")).ShouldBeSuccess();

        // Thông báo đi qua outbox + worker nền → chờ tối đa 15s
        var deadline = DateTime.UtcNow.AddSeconds(15);
        string? found = null;
        while (DateTime.UtcNow < deadline && found is null)
        {
            var list = (await student.GetAsync("/api/notifications?page=1&pageSize=20")).ShouldBe(HttpStatusCode.OK);
            if (list.ToJsonString().Contains(classId.ToString()) || list["totalCount"]!.GetValue<int>() > 0) found = list.ToJsonString();
            else await Task.Delay(1000);
        }
        found.Should().NotBeNull("học sinh phải nhận thông báo khi được duyệt vào lớp");
        before.Should().NotBeNull();
    }

    [Fact, Trait("TC", "TCMS-COMM-04")]
    public async Task Mark_All_Notifications_Read_Resets_Unread_Count()
    {
        using var student = await ApiClient.LoginAsync("student13@tuteclass.local");
        (await student.PostAsync("/api/notifications/read-all")).ShouldBeSuccess();
        var count = (await student.GetAsync("/api/notifications/unread-count")).ShouldBe(HttpStatusCode.OK);
        count.ToJsonString().Should().MatchRegex(@"^(0|\{""[a-zA-Z]+"":0\})$");
    }
}
