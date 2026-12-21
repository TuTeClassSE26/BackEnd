using System.Net;
using TuteClass.IntegrationTests.Infrastructure;

namespace TuteClass.IntegrationTests.Tests;

/// <summary>
/// Module 9 - Subscription (phần không thanh toán/không AI) và Module 10 - System Administration.
/// </summary>
[Trait("Module", "Subscription & Administration")]
public sealed class SubscriptionAndAdminTests
{
    // ---------- Subscription ----------

    [Fact, Trait("TC", "TCMS-SUB-01")]
    public async Task View_Subscription_Plans()
    {
        using var teacher = await ApiClient.LoginAsync(TestEnv.TeacherEmail);
        var plans = (await teacher.GetAsync("/api/subscriptions/plans")).ShouldBe(HttpStatusCode.OK).AsArray();
        plans.Select(p => p!["code"]!.GetValue<string>()).Should().Contain(["Free", "Monthly", "Yearly"]);
    }

    [Fact, Trait("TC", "TCMS-SUB-02")]
    public async Task Seed_Teacher_Has_Active_Monthly_Subscription()
    {
        using var teacher = await ApiClient.LoginAsync(TestEnv.TeacherEmail);
        var me = (await teacher.GetAsync("/api/subscriptions/me")).ShouldBe(HttpStatusCode.OK);
        me["planCode"]!.GetValue<string>().Should().Be("Monthly");
        me["allowsAi"]!.GetValue<bool>().Should().BeTrue();
    }

    [Fact, Trait("TC", "TCMS-SUB-03")]
    public async Task View_Ai_Credit_Balance()
    {
        using var teacher = await ApiClient.LoginAsync(TestEnv.TeacherEmail);
        (await teacher.GetAsync("/api/subscriptions/me/ai-credits")).ShouldBe(HttpStatusCode.OK);
    }

    [Fact, Trait("TC", "TCMS-SUB-02")]
    public async Task Student_Cannot_View_Teacher_Subscription()
    {
        using var student = await ApiClient.LoginAsync(TestEnv.Student1Email);
        (await student.GetAsync("/api/subscriptions/me")).ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact, Trait("TC", "TCMS-SUB-04")]
    public async Task Admin_Updates_Plan_Price_And_Teacher_Cannot()
    {
        using var admin = await ApiClient.LoginAsync(TestEnv.AdminEmail);
        using var teacher = await ApiClient.LoginAsync(TestEnv.TeacherEmail);
        var plans = (await admin.GetAsync("/api/subscriptions/plans")).ShouldBe(HttpStatusCode.OK).AsArray();
        var yearly = plans.Single(p => p!["code"]!.GetValue<string>() == "Yearly")!;
        var oldPrice = yearly["priceVnd"]!.GetValue<int>();
        var oldAvail = yearly["isAvailable"]!.GetValue<bool>();
        var oldQuota = yearly["aiCreditQuota"]!.GetValue<int>();

        (await teacher.PutAsync("/api/subscriptions/admin/plans/Yearly", new { priceVnd = 1, isAvailable = true })).ShouldBe(HttpStatusCode.Forbidden);

        (await admin.PutAsync("/api/subscriptions/admin/plans/Yearly", new { priceVnd = 1990000, isAvailable = true, aiCreditQuota = oldQuota })).ShouldBeSuccess();
        var after = (await teacher.GetAsync("/api/subscriptions/plans")).ShouldBe(HttpStatusCode.OK).AsArray()
            .Single(p => p!["code"]!.GetValue<string>() == "Yearly")!;
        after["priceVnd"]!.GetValue<int>().Should().Be(1990000);

        // khôi phục
        (await admin.PutAsync("/api/subscriptions/admin/plans/Yearly", new { priceVnd = oldPrice, isAvailable = oldAvail, aiCreditQuota = oldQuota })).ShouldBeSuccess();
    }

    // ---------- Administration ----------

    [Fact, Trait("TC", "TCMS-ADMIN-01")]
    public async Task Admin_Lists_Users_And_Non_Admin_Is_Forbidden()
    {
        using var admin = await ApiClient.LoginAsync(TestEnv.AdminEmail);
        var page = (await admin.GetAsync("/api/admin/users?page=1&pageSize=50")).ShouldBe(HttpStatusCode.OK);
        page["items"]!.AsArray().Should().NotBeEmpty();

        using var teacher = await ApiClient.LoginAsync(TestEnv.TeacherEmail);
        (await teacher.GetAsync("/api/admin/users")).ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact, Trait("TC", "TCMS-ADMIN-02")]
    public async Task Admin_Views_User_Detail()
    {
        using var admin = await ApiClient.LoginAsync(TestEnv.AdminEmail);
        var userId = await TestDb.ScalarAsync<Guid>("""SELECT "UserId" FROM "Users" WHERE "Email" = @e""", ("e", TestEnv.TeacherEmail));
        var detail = (await admin.GetAsync($"/api/admin/users/{userId}")).ShouldBe(HttpStatusCode.OK);
        detail.ToJsonString().Should().Contain(TestEnv.TeacherEmail);
    }

    [Fact, Trait("TC", "TCMS-ADMIN-03")]
    public async Task Banned_User_Cannot_Login_Until_Reactivated()
    {
        // Dùng tài khoản mới để không ảnh hưởng test khác
        var email = TestEnv.UniqueEmail("ban");
        using (var anon = new ApiClient())
        {
            (await anon.PostAsync("/api/auth/register", new { fullName = "IT Ban", email, password = "Test@12345", role = "Student" })).ShouldBe(HttpStatusCode.Created);
            var token = Mailpit.ExtractQueryParam(await Mailpit.WaitForMessageAsync(email), "/verify-email", "token");
            (await anon.PostAsync("/api/auth/verify-email", new { token })).ShouldBe(HttpStatusCode.NoContent);
        }
        var userId = await TestDb.ScalarAsync<Guid>("""SELECT "UserId" FROM "Users" WHERE "Email" = @e""", ("e", email));
        using var admin = await ApiClient.LoginAsync(TestEnv.AdminEmail);

        (await admin.PutAsync($"/api/admin/users/{userId}/status", new { status = "Banned" })).ShouldBeSuccess();
        using (var anon = new ApiClient())
            (await anon.PostAsync("/api/auth/login", new { email, password = "Test@12345" })).ShouldBe(HttpStatusCode.Unauthorized);

        (await admin.PutAsync($"/api/admin/users/{userId}/status", new { status = "Active" })).ShouldBeSuccess();
        using var relogin = await ApiClient.LoginAsync(email, "Test@12345");
        relogin.AccessToken.Should().NotBeNullOrEmpty();
    }

    [Fact, Trait("TC", "TCMS-ADMIN-03")]
    public async Task Admin_Cannot_Ban_Self_And_Invalid_Status_Is_Rejected()
    {
        using var admin = await ApiClient.LoginAsync(TestEnv.AdminEmail);
        var adminId = await TestDb.ScalarAsync<Guid>("""SELECT "UserId" FROM "Users" WHERE "Email" = @e""", ("e", TestEnv.AdminEmail));
        (await admin.PutAsync($"/api/admin/users/{adminId}/status", new { status = "Banned" })).ShouldBe(HttpStatusCode.BadRequest);

        var teacherId = await TestDb.ScalarAsync<Guid>("""SELECT "UserId" FROM "Users" WHERE "Email" = @e""", ("e", TestEnv.TeacherEmail));
        (await admin.PutAsync($"/api/admin/users/{teacherId}/status", new { status = "Whatever" })).ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact, Trait("TC", "TCMS-ADMIN-04")]
    public async Task Admin_Lists_Classes()
    {
        using var admin = await ApiClient.LoginAsync(TestEnv.AdminEmail);
        var page = (await admin.GetAsync("/api/admin/classes?page=1&pageSize=100")).ShouldBe(HttpStatusCode.OK);
        page["items"]!.AsArray().Should().NotBeEmpty();
    }

    [Fact, Trait("TC", "TCMS-ADMIN-05")]
    public async Task Admin_Archives_And_Reactivates_Class()
    {
        using var teacher = await ApiClient.LoginAsync(TestEnv.TeacherEmail);
        var classId = await Scenario.CreateClassAsync(teacher, "IT AdminClass");
        using var admin = await ApiClient.LoginAsync(TestEnv.AdminEmail);

        (await admin.PutAsync($"/api/admin/classes/{classId}/status", new { status = "Cancelled" })).ShouldBeSuccess();
        (await TestDb.ScalarAsync<string>("""SELECT "Status" FROM "Classes" WHERE "ClassId" = @c""", ("c", classId))).Should().Be("Cancelled");

        (await admin.PutAsync($"/api/admin/classes/{classId}/status", new { status = "Active" })).ShouldBeSuccess();
        (await TestDb.ScalarAsync<string>("""SELECT "Status" FROM "Classes" WHERE "ClassId" = @c""", ("c", classId))).Should().Be("Active");
    }

    [Fact, Trait("TC", "TCMS-ADMIN-06")]
    public async Task Admin_Overview_Counts_Match_Database()
    {
        using var admin = await ApiClient.LoginAsync(TestEnv.AdminEmail);
        var o = (await admin.GetAsync("/api/admin/overview")).ShouldBe(HttpStatusCode.OK);
        var dbTeachers = await TestDb.ScalarAsync<long>(
            """SELECT COUNT(*) FROM "Users" u JOIN "Roles" r ON r."RoleId" = u."RoleId" WHERE r."RoleName" = 'Teacher' AND NOT u."IsDeleted" """);
        o["totalTeachers"]!.GetValue<int>().Should().Be((int)dbTeachers);
    }
}
