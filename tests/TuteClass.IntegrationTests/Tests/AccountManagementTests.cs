using System.Net;
using System.Text.RegularExpressions;
using TuteClass.IntegrationTests.Infrastructure;

namespace TuteClass.IntegrationTests.Tests;

/// <summary>
/// Module 1 - Account Management (TCMS-ACCOUNT-01..08).
/// Luồng: API → AuthService → EF Core/Postgres → SMTP (Mailpit) → JWT.
/// </summary>
[Trait("Module", "Account Management")]
public sealed class AccountManagementTests
{
    private const string StrongPassword = "Test@12345";

    private static async Task<(string Email, ApiClient Client)> RegisterAndVerifyAsync(string role)
    {
        var email = TestEnv.UniqueEmail(role.ToLowerInvariant());
        using var anon = new ApiClient();
        (await anon.PostAsync("/api/auth/register", new { fullName = $"IT {role}", email, password = StrongPassword, role }))
            .ShouldBe(HttpStatusCode.Created);
        var mail = await Mailpit.WaitForMessageAsync(email);
        var token = Mailpit.ExtractQueryParam(mail, "/verify-email", "token");
        (await anon.PostAsync("/api/auth/verify-email", new { token })).ShouldBe(HttpStatusCode.NoContent);
        return (email, await ApiClient.LoginAsync(email, StrongPassword));
    }

    // ---------- TCMS-ACCOUNT-01 Register Account ----------

    [Fact, Trait("TC", "TCMS-ACCOUNT-01")]
    public async Task Register_Teacher_Persists_Unverified_User_And_Sends_Verification_Email()
    {
        var email = TestEnv.UniqueEmail("reg");
        using var anon = new ApiClient();

        (await anon.PostAsync("/api/auth/register", new { fullName = "IT Teacher", email, password = StrongPassword, role = "Teacher" }))
            .ShouldBe(HttpStatusCode.Created);

        (await TestDb.ScalarAsync<bool>("""SELECT "EmailVerified" FROM "Users" WHERE "Email" = @e""", ("e", email)))
            .Should().BeFalse("tài khoản mới phải chưa xác minh");
        var mail = await Mailpit.WaitForMessageAsync(email);
        mail.Should().Contain("/verify-email?token=");
    }

    [Fact, Trait("TC", "TCMS-ACCOUNT-01")]
    public async Task Register_Then_Verify_Email_Allows_Login()
    {
        var (email, client) = await RegisterAndVerifyAsync("Student");
        using (client)
        {
            (await TestDb.ScalarAsync<bool>("""SELECT "EmailVerified" FROM "Users" WHERE "Email" = @e""", ("e", email)))
                .Should().BeTrue();
            client.AccessToken.Should().NotBeNullOrEmpty();
        }
    }

    [Fact, Trait("TC", "TCMS-ACCOUNT-01")]
    public async Task Register_With_Existing_Email_Returns_409()
    {
        using var anon = new ApiClient();
        (await anon.PostAsync("/api/auth/register", new { fullName = "Dup", email = TestEnv.TeacherEmail, password = StrongPassword, role = "Teacher" }))
            .ShouldBe(HttpStatusCode.Conflict);
    }

    [Theory, Trait("TC", "TCMS-ACCOUNT-01")]
    [InlineData("", "x@tuteclass.test", StrongPassword)]          // thiếu họ tên
    [InlineData("IT", "invalid-email", StrongPassword)]           // email sai định dạng
    [InlineData("IT", "short@tuteclass.test", "Ab@1234")]          // mật khẩu < 8 ký tự
    public async Task Register_With_Invalid_Input_Returns_400(string fullName, string email, string password)
    {
        using var anon = new ApiClient();
        (await anon.PostAsync("/api/auth/register", new { fullName, email, password, role = "Student" }))
            .ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact, Trait("TC", "TCMS-ACCOUNT-01")]
    public async Task Register_As_Admin_Is_Rejected()
    {
        using var anon = new ApiClient();
        (await anon.PostAsync("/api/auth/register", new { fullName = "Hacker", email = TestEnv.UniqueEmail("adm"), password = StrongPassword, role = "Admin" }))
            .ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact, Trait("TC", "TCMS-ACCOUNT-01")]
    public async Task Verify_Email_With_Invalid_Token_Returns_400()
    {
        using var anon = new ApiClient();
        var res = await anon.PostAsync("/api/auth/verify-email", new { token = "not-a-real-token" });
        ((int)res.Status).Should().BeOneOf(400, 401, 404);
    }

    // ---------- TCMS-ACCOUNT-02 Sign In ----------

    [Theory, Trait("TC", "TCMS-ACCOUNT-02")]
    [InlineData(TestEnv.TeacherEmail)]
    [InlineData(TestEnv.Student1Email)]
    [InlineData(TestEnv.AdminEmail)]
    public async Task Login_Seed_Accounts_Returns_Tokens(string email)
    {
        using var client = await ApiClient.LoginAsync(email);
        client.AccessToken.Should().NotBeNullOrEmpty();
        client.RefreshToken.Should().NotBeNullOrEmpty();
    }

    [Fact, Trait("TC", "TCMS-ACCOUNT-02")]
    public async Task Login_With_Wrong_Password_Returns_401()
    {
        using var anon = new ApiClient();
        (await anon.PostAsync("/api/auth/login", new { email = TestEnv.TeacherEmail, password = "Wrong@123" }))
            .ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact, Trait("TC", "TCMS-ACCOUNT-02")]
    public async Task Login_Unverified_Account_Returns_401()
    {
        var email = TestEnv.UniqueEmail("unv");
        using var anon = new ApiClient();
        (await anon.PostAsync("/api/auth/register", new { fullName = "IT", email, password = StrongPassword, role = "Student" }))
            .ShouldBe(HttpStatusCode.Created);
        (await anon.PostAsync("/api/auth/login", new { email, password = StrongPassword }))
            .ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact, Trait("TC", "TCMS-ACCOUNT-02")]
    public async Task Protected_Endpoint_Without_Token_Returns_401()
    {
        using var anon = new ApiClient();
        (await anon.GetAsync("/api/users/me")).ShouldBe(HttpStatusCode.Unauthorized);
    }

    [Fact, Trait("TC", "TCMS-ACCOUNT-02")]
    public async Task Refresh_Token_Issues_New_Access_Token()
    {
        using var client = await ApiClient.LoginAsync(TestEnv.Student2Email);
        using var anon = new ApiClient();
        var body = (await anon.PostAsync("/api/auth/refresh", new { refreshToken = client.RefreshToken }))
            .ShouldBe(HttpStatusCode.OK);
        body["accessToken"]!.GetValue<string>().Should().NotBeNullOrEmpty();
    }

    // ---------- TCMS-ACCOUNT-03/04 Recover Password ----------

    [Fact, Trait("TC", "TCMS-ACCOUNT-03")]
    public async Task Forgot_Then_Reset_Password_With_Otp_Allows_Login_With_New_Password()
    {
        var (email, client) = await RegisterAndVerifyAsync("Student");
        client.Dispose();
        using var anon = new ApiClient();

        (await anon.PostAsync("/api/auth/forgot-password", new { email })).ShouldBe(HttpStatusCode.OK);
        var mail = await Mailpit.WaitForMessageAsync(email, "reset");
        var otp = Regex.Match(mail, @"<strong>([^<]+)</strong>").Groups[1].Value;
        otp.Should().NotBeNullOrEmpty("thư đặt lại mật khẩu phải chứa OTP");

        const string newPassword = "NewPass@2026";
        (await anon.PostAsync("/api/auth/reset-password", new { otp, newPassword })).ShouldBe(HttpStatusCode.NoContent);

        (await anon.PostAsync("/api/auth/login", new { email, password = StrongPassword })).ShouldBe(HttpStatusCode.Unauthorized);
        (await anon.PostAsync("/api/auth/login", new { email, password = newPassword })).ShouldBe(HttpStatusCode.OK);
    }

    [Fact, Trait("TC", "TCMS-ACCOUNT-04")]
    public async Task Reset_Password_With_Wrong_Otp_Returns_Error()
    {
        using var anon = new ApiClient();
        var res = await anon.PostAsync("/api/auth/reset-password", new { otp = "000000", newPassword = "NewPass@2026" });
        ((int)res.Status).Should().BeOneOf(400, 401);
    }

    // ---------- TCMS-ACCOUNT-05/06 Profile ----------

    [Fact, Trait("TC", "TCMS-ACCOUNT-05")]
    public async Task Get_My_Profile_Returns_Current_User()
    {
        using var client = await ApiClient.LoginAsync(TestEnv.TeacherEmail);
        var body = (await client.GetAsync("/api/users/me")).ShouldBe(HttpStatusCode.OK);
        body.ToJsonString().Should().Contain(TestEnv.TeacherEmail);
    }

    [Fact, Trait("TC", "TCMS-ACCOUNT-06")]
    public async Task Update_My_Profile_Persists_To_Database()
    {
        var (email, client) = await RegisterAndVerifyAsync("Student");
        using (client)
        {
            var newName = $"IT Updated {TestEnv.RunId}";
            (await client.PutAsync("/api/users/me", new { fullName = newName, phone = "0901234567" })).ShouldBeSuccess();
            (await TestDb.ScalarAsync<string>("""SELECT "FullName" FROM "Users" WHERE "Email" = @e""", ("e", email)))
                .Should().Be(newName);
        }
    }

    // ---------- TCMS-ACCOUNT-07 Change Password ----------

    [Fact, Trait("TC", "TCMS-ACCOUNT-07")]
    public async Task Change_Password_Requires_Correct_Current_Password()
    {
        var (email, client) = await RegisterAndVerifyAsync("Teacher");
        using (client)
        {
            var wrong = await client.PostAsync("/api/users/me/change-password",
                new { currentPassword = "Wrong@123", newPassword = "Changed@2026", currentRefreshToken = client.RefreshToken });
            ((int)wrong.Status).Should().BeOneOf(400, 401);

            (await client.PostAsync("/api/users/me/change-password",
                new { currentPassword = StrongPassword, newPassword = "Changed@2026", currentRefreshToken = client.RefreshToken }))
                .ShouldBeSuccess();

            using var relogin = await ApiClient.LoginAsync(email, "Changed@2026");
            relogin.AccessToken.Should().NotBeNullOrEmpty();
        }
    }

    // ---------- TCMS-ACCOUNT-08 Sign Out ----------

    [Fact, Trait("TC", "TCMS-ACCOUNT-08")]
    public async Task Logout_Revokes_Refresh_Token()
    {
        using var client = await ApiClient.LoginAsync(TestEnv.Student2Email);
        (await client.PostAsync("/api/auth/logout", new { refreshToken = client.RefreshToken })).ShouldBe(HttpStatusCode.NoContent);

        using var anon = new ApiClient();
        (await anon.PostAsync("/api/auth/refresh", new { refreshToken = client.RefreshToken }))
            .ShouldBe(HttpStatusCode.Unauthorized);
    }
}
