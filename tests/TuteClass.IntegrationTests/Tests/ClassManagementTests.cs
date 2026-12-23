using System.Net;
using TuteClass.IntegrationTests.Infrastructure;

namespace TuteClass.IntegrationTests.Tests;

/// <summary>
/// Module 2 - Class Management (TCMS-CLASS-*).
/// Luồng: Teacher tạo lớp → mời → Student tham gia → (duyệt) → quản lý thành viên.
/// Mỗi test tự tạo lớp mới nên không phụ thuộc thứ tự chạy.
/// </summary>
[Trait("Module", "Class Management")]
public sealed class ClassManagementTests : IAsyncLifetime
{
    private ApiClient _teacher = null!;
    private ApiClient _student = null!;

    public async Task InitializeAsync()
    {
        _teacher = await ApiClient.LoginAsync(TestEnv.TeacherEmail);
        _student = await ApiClient.LoginAsync("student3@tuteclass.local");
    }

    public Task DisposeAsync()
    {
        _teacher.Dispose();
        _student.Dispose();
        return Task.CompletedTask;
    }

    // ---------- TCMS-CLASS-01 Create Class ----------

    [Fact, Trait("TC", "TCMS-CLASS-01")]
    public async Task Create_Class_Persists_Class_And_Settings()
    {
        var classId = await Scenario.CreateClassAsync(_teacher, "IT Create");

        (await TestDb.ScalarAsync<long>("""SELECT COUNT(*) FROM "Classes" WHERE "ClassId" = @id AND "Status" = 'Active'""", ("id", classId)))
            .Should().Be(1);
        (await TestDb.ScalarAsync<long>("""SELECT COUNT(*) FROM "ClassSettings" WHERE "ClassId" = @id""", ("id", classId)))
            .Should().Be(1, "tạo lớp phải tạo kèm ClassSettings");
    }

    [Fact, Trait("TC", "TCMS-CLASS-01")]
    public async Task Create_Class_With_Empty_Name_Returns_400()
    {
        (await _teacher.PostAsync("/api/classes", new { className = "", subjectId = Scenario.SubjectToanId, gradeLevel = "Grade9" }))
            .ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact, Trait("TC", "TCMS-CLASS-01")]
    public async Task Create_Class_With_Unknown_Subject_Is_Rejected()
    {
        var res = await _teacher.PostAsync("/api/classes", new { className = "IT Bad", subjectId = Guid.NewGuid(), gradeLevel = "Grade9" });
        ((int)res.Status).Should().BeOneOf(400, 404);
    }

    [Fact, Trait("TC", "TCMS-CLASS-01")]
    public async Task Student_Cannot_Create_Class()
    {
        (await _student.PostAsync("/api/classes", new { className = "IT", subjectId = Scenario.SubjectToanId, gradeLevel = "Grade9" }))
            .ShouldBe(HttpStatusCode.Forbidden);
    }

    // ---------- TCMS-CLASS-02/03/04 Update / Close / Settings ----------

    private async Task<System.Text.Json.Nodes.JsonNode> GetSettingsAsync(Guid classId) =>
        (await _teacher.GetAsync($"/api/classes/{classId}/settings")).ShouldBe(HttpStatusCode.OK);

    private Task<ApiResponse> PutSettingsAsync(Guid classId, string name, string status, bool requireApproval, string feeType = "Free", decimal fee = 0) =>
        _teacher.PutAsync($"/api/classes/{classId}/settings", new
        {
            className = name,
            gradeLevel = "Grade9",
            description = "updated",
            feeType,
            feeAmount = fee,
            status,
            settings = new { requireStudentApproval = requireApproval, allowStudentLeave = true, allowFeedActivity = true, sessionDurationMinutes = 120 },
        });

    [Fact, Trait("TC", "TCMS-CLASS-02")]
    public async Task Update_Class_Name_Persists()
    {
        var classId = await Scenario.CreateClassAsync(_teacher, "IT Upd");
        var newName = $"IT Renamed {Guid.NewGuid().ToString("N")[..6]}";

        (await PutSettingsAsync(classId, newName, "Active", false)).ShouldBe(HttpStatusCode.OK);

        (await GetSettingsAsync(classId))["className"]!.GetValue<string>().Should().Be(newName);
        (await TestDb.ScalarAsync<string>("""SELECT "ClassName" FROM "Classes" WHERE "ClassId" = @id""", ("id", classId)))
            .Should().Be(newName);
    }

    [Fact, Trait("TC", "TCMS-CLASS-03")]
    public async Task Close_And_Reopen_Class_Changes_Status()
    {
        var classId = await Scenario.CreateClassAsync(_teacher, "IT Close");
        var name = (await GetSettingsAsync(classId))["className"]!.GetValue<string>();

        (await PutSettingsAsync(classId, name, "Completed", false)).ShouldBe(HttpStatusCode.OK);
        (await TestDb.ScalarAsync<string>("""SELECT "Status" FROM "Classes" WHERE "ClassId" = @id""", ("id", classId))).Should().Be("Completed");

        (await PutSettingsAsync(classId, name, "Active", false)).ShouldBe(HttpStatusCode.OK);
        (await TestDb.ScalarAsync<string>("""SELECT "Status" FROM "Classes" WHERE "ClassId" = @id""", ("id", classId))).Should().Be("Active");
    }

    [Fact, Trait("TC", "TCMS-CLASS-04")]
    public async Task Configure_Settings_Updates_Session_Duration_And_Approval()
    {
        var classId = await Scenario.CreateClassAsync(_teacher, "IT Settings");
        var name = (await GetSettingsAsync(classId))["className"]!.GetValue<string>();

        (await PutSettingsAsync(classId, name, "Active", true)).ShouldBe(HttpStatusCode.OK);

        var settings = (await GetSettingsAsync(classId))["settings"]!;
        settings["requireStudentApproval"]!.GetValue<bool>().Should().BeTrue();
        settings["sessionDurationMinutes"]!.GetValue<int>().Should().Be(120);
    }

    [Fact, Trait("TC", "TCMS-CLASS-04")]
    public async Task Other_Teacher_Cannot_Read_Settings_Of_Class()
    {
        // Lớp Toán 9B thuộc teacher@; một giáo viên mới đăng ký không được xem.
        var email = TestEnv.UniqueEmail("t2");
        using var anon = new ApiClient();
        (await anon.PostAsync("/api/auth/register", new { fullName = "IT T2", email, password = "Test@12345", role = "Teacher" })).ShouldBe(HttpStatusCode.Created);
        var token = Mailpit.ExtractQueryParam(await Mailpit.WaitForMessageAsync(email), "/verify-email", "token");
        (await anon.PostAsync("/api/auth/verify-email", new { token })).ShouldBe(HttpStatusCode.NoContent);
        using var other = await ApiClient.LoginAsync(email, "Test@12345");

        var res = await other.GetAsync($"/api/classes/{TestEnv.Toan9BClassId}/settings");
        ((int)res.Status).Should().BeOneOf(403, 404);
    }

    // ---------- TCMS-CLASS-05/06 View ----------

    [Fact, Trait("TC", "TCMS-CLASS-05")]
    public async Task View_My_Classes_Contains_Seed_And_New_Class()
    {
        var classId = await Scenario.CreateClassAsync(_teacher, "IT List");
        var list = (await _teacher.GetAsync("/api/classes/mine")).ShouldBe(HttpStatusCode.OK).AsArray();
        list.Select(x => x!["classId"]!.GetValue<string>()).Should()
            .Contain(TestEnv.Toan9BClassId.ToString()).And.Contain(classId.ToString());
    }

    [Fact, Trait("TC", "TCMS-CLASS-06")]
    public async Task View_Class_Members_Returns_Enrolled_Students()
    {
        var body = (await _teacher.GetAsync($"/api/classes/{TestEnv.Toan9BClassId}/members")).ShouldBe(HttpStatusCode.OK);
        body.ToJsonString().Should().Contain("student11@tuteclass.local".Split('@')[0][..7]);
        var studentsRes = (await _teacher.GetAsync($"/api/classes/{TestEnv.Toan9BClassId}/students")).ShouldBe(HttpStatusCode.OK);
        studentsRes["totalCount"]?.GetValue<int>().Should().BeGreaterThanOrEqualTo(10);
    }

    // ---------- TCMS-CLASS-07/08/09 Invitations ----------

    [Fact, Trait("TC", "TCMS-CLASS-07")]
    public async Task Create_Invitation_Returns_Code_And_Link()
    {
        var classId = await Scenario.CreateClassAsync(_teacher, "IT Inv");
        var (invId, code, token) = await Scenario.InviteAsync(_teacher, classId, 3);
        code.Should().MatchRegex(@"^\d{6,}$");
        token.Should().NotBeNullOrEmpty();
        (await TestDb.ScalarAsync<bool>("""SELECT "IsActive" FROM "ClassInvitations" WHERE "InvitationId" = @id""", ("id", invId)))
            .Should().BeTrue();
    }

    [Fact, Trait("TC", "TCMS-CLASS-08")]
    public async Task Revoked_Invitation_Cannot_Be_Used()
    {
        var classId = await Scenario.CreateClassAsync(_teacher, "IT Revoke");
        var (invId, code, _) = await Scenario.InviteAsync(_teacher, classId);

        (await _teacher.PutAsync($"/api/classes/{classId}/invitations/{invId}", new { maxUses = 10, isActive = false }))
            .ShouldBeSuccess();

        var res = await _student.PostAsync("/api/classes/join", new { invitation = code });
        ((int)res.Status).Should().BeOneOf(400, 404, 409, 410);
    }

    [Fact, Trait("TC", "TCMS-CLASS-09")]
    public async Task View_Invitation_List_Contains_Created_Invitation()
    {
        var classId = await Scenario.CreateClassAsync(_teacher, "IT InvList");
        var (invId, _, _) = await Scenario.InviteAsync(_teacher, classId);
        var body = (await _teacher.GetAsync($"/api/classes/{classId}/invitations")).ShouldBe(HttpStatusCode.OK);
        body["items"]!.AsArray().Select(x => x!["invitationId"]!.GetValue<string>()).Should().Contain(invId.ToString());
    }

    // ---------- TCMS-CLASS-10/11/12 Enrollment requests ----------

    [Fact, Trait("TC", "TCMS-CLASS-11")]
    public async Task Join_Class_Requiring_Approval_Then_Teacher_Approves()
    {
        var classId = await Scenario.CreateClassAsync(_teacher, "IT Approve", requireApproval: true);
        var (_, code, _) = await Scenario.InviteAsync(_teacher, classId);

        var join = await _student.PostAsync("/api/classes/join", new { invitation = code });
        join.ShouldBe(HttpStatusCode.Created)["enrollmentStatus"]!.GetValue<string>().Should().Be("Pending");
        var studentId = join.Id("studentId");

        // TCMS-CLASS-10 View Enrollment Requests
        var requests = (await _teacher.GetAsync($"/api/classes/{classId}/join-requests")).ShouldBe(HttpStatusCode.OK);
        requests["items"]!.AsArray().Select(x => x!["studentId"]!.GetValue<string>()).Should().Contain(studentId.ToString());

        (await _teacher.PostAsync($"/api/classes/{classId}/join-requests/{studentId}/approve")).ShouldBeSuccess();
        (await TestDb.ScalarAsync<string>("""SELECT "Status" FROM "ClassStudents" WHERE "ClassId" = @c AND "StudentId" = @s""", ("c", classId), ("s", studentId)))
            .Should().Be("Active");
    }

    [Fact, Trait("TC", "TCMS-CLASS-12")]
    public async Task Teacher_Rejects_Enrollment_Request()
    {
        var classId = await Scenario.CreateClassAsync(_teacher, "IT Reject", requireApproval: true);
        var (_, code, _) = await Scenario.InviteAsync(_teacher, classId);
        var studentId = (await _student.PostAsync("/api/classes/join", new { invitation = code })).Id("studentId");

        (await _teacher.PostAsync($"/api/classes/{classId}/join-requests/{studentId}/reject")).ShouldBeSuccess();

        (await TestDb.ScalarAsync<string>("""SELECT "Status" FROM "ClassStudents" WHERE "ClassId" = @c AND "StudentId" = @s""", ("c", classId), ("s", studentId)))
            .Should().NotBe("Active");
    }

    // ---------- TCMS-CLASS-15 Join with code ----------

    [Fact, Trait("TC", "TCMS-CLASS-15")]
    public async Task Join_With_Code_Without_Approval_Activates_Immediately()
    {
        var classId = await Scenario.CreateClassAsync(_teacher, "IT Join");
        var (_, code, _) = await Scenario.InviteAsync(_teacher, classId);

        var preview = (await _student.PostAsync("/api/classes/join/preview", new { invitation = code })).ShouldBe(HttpStatusCode.OK);
        preview["classId"]!.GetValue<string>().Should().Be(classId.ToString());

        (await _student.PostAsync("/api/classes/join", new { invitation = code }))
            .ShouldBe(HttpStatusCode.Created)["enrollmentStatus"]!.GetValue<string>().Should().Be("Active");
    }

    [Fact, Trait("TC", "TCMS-CLASS-15")]
    public async Task Join_With_Invalid_Code_Is_Rejected()
    {
        var res = await _student.PostAsync("/api/classes/join", new { invitation = "00000000" });
        ((int)res.Status).Should().BeOneOf(400, 404);
    }

    [Fact, Trait("TC", "TCMS-CLASS-15")]
    public async Task Join_Twice_Is_Rejected()
    {
        var classId = await Scenario.CreateClassAsync(_teacher, "IT Twice");
        var (_, code, _) = await Scenario.InviteAsync(_teacher, classId);
        (await _student.PostAsync("/api/classes/join", new { invitation = code })).ShouldBe(HttpStatusCode.Created);
        var res = await _student.PostAsync("/api/classes/join", new { invitation = code });
        ((int)res.Status).Should().BeOneOf(400, 409);
    }

    [Fact, Trait("TC", "TCMS-CLASS-15")]
    public async Task Teacher_Cannot_Join_Class()
    {
        (await _teacher.PostAsync("/api/classes/join", new { invitation = "12345678" })).ShouldBe(HttpStatusCode.Forbidden);
    }

    // ---------- TCMS-CLASS-13/14/16 Membership changes ----------

    [Fact, Trait("TC", "TCMS-CLASS-13")]
    public async Task Teacher_Removes_Student_From_Class()
    {
        var classId = await Scenario.CreateClassAsync(_teacher, "IT Remove");
        var studentId = await Scenario.EnrollAsync(_teacher, _student, classId);

        (await _teacher.PostAsync($"/api/classes/{classId}/students/{studentId}/remove")).ShouldBe(HttpStatusCode.OK);
        (await TestDb.ScalarAsync<string>("""SELECT "Status" FROM "ClassStudents" WHERE "ClassId" = @c AND "StudentId" = @s""", ("c", classId), ("s", studentId)))
            .Should().NotBe("Active");
    }

    [Fact, Trait("TC", "TCMS-CLASS-14")]
    public async Task Teacher_Transfers_Student_To_Another_Class()
    {
        var from = await Scenario.CreateClassAsync(_teacher, "IT From");
        var to = await Scenario.CreateClassAsync(_teacher, "IT To");
        var studentId = await Scenario.EnrollAsync(_teacher, _student, from);

        (await _teacher.PostAsync($"/api/classes/{from}/students/{studentId}/change-class", new { targetClassId = to }))
            .ShouldBe(HttpStatusCode.OK);

        (await TestDb.ScalarAsync<string>("""SELECT "Status" FROM "ClassStudents" WHERE "ClassId" = @c AND "StudentId" = @s""", ("c", to), ("s", studentId)))
            .Should().Be("Active");
    }

    [Fact, Trait("TC", "TCMS-CLASS-16")]
    public async Task Student_Leaves_Class()
    {
        var classId = await Scenario.CreateClassAsync(_teacher, "IT Leave");
        var studentId = await Scenario.EnrollAsync(_teacher, _student, classId);

        (await _student.PostAsync($"/api/classes/{classId}/leave")).ShouldBeSuccess();
        (await TestDb.ScalarAsync<string>("""SELECT "Status" FROM "ClassStudents" WHERE "ClassId" = @c AND "StudentId" = @s""", ("c", classId), ("s", studentId)))
            .Should().NotBe("Active");
    }

    [Fact, Trait("TC", "TCMS-CLASS-03")]
    public async Task Delete_Class_Soft_Deletes()
    {
        var classId = await Scenario.CreateClassAsync(_teacher, "IT Delete");
        (await _teacher.DeleteAsync($"/api/classes/{classId}")).ShouldBe(HttpStatusCode.NoContent);
        (await TestDb.ScalarAsync<bool>("""SELECT "IsDeleted" FROM "Classes" WHERE "ClassId" = @id""", ("id", classId))).Should().BeTrue();
        var list = (await _teacher.GetAsync("/api/classes/mine")).ShouldBe(HttpStatusCode.OK).AsArray();
        list.Select(x => x!["classId"]!.GetValue<string>()).Should().NotContain(classId.ToString());
    }
}
