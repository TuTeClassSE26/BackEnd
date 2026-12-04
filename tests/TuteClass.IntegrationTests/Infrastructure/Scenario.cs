using System.Net;

namespace TuteClass.IntegrationTests.Infrastructure;

/// <summary>Các bước dựng dữ liệu dùng chung giữa nhiều module (tạo lớp, mời, ghi danh).</summary>
public static class Scenario
{
    public static readonly Guid SubjectToanId = Guid.Parse("33333333-3333-3333-3333-333333333301");

    public static async Task<Guid> CreateClassAsync(ApiClient teacher, string name, bool requireApproval = false)
    {
        var res = await teacher.PostAsync("/api/classes", new
        {
            className = $"{name} {TestEnv.RunId}-{Guid.NewGuid().ToString("N")[..4]}",
            subjectId = SubjectToanId,
            gradeLevel = "Grade9",
            description = "Integration test",
            settings = new { requireStudentApproval = requireApproval },
        });
        res.ShouldBe(HttpStatusCode.Created);
        return res.Id("classId");
    }

    public static async Task<(Guid InvitationId, string Code, string Token)> InviteAsync(ApiClient teacher, Guid classId, int? maxUses = 10)
    {
        var res = await teacher.PostAsync($"/api/classes/{classId}/invitations", new { maxUses });
        var body = res.ShouldBe(HttpStatusCode.Created);
        return (res.Id("invitationId"), body["inviteCode"]!.GetValue<string>(), body["inviteToken"]!.GetValue<string>());
    }

    /// <summary>Học sinh tham gia lớp (không cần duyệt). Trả về StudentId.</summary>
    public static async Task<Guid> EnrollAsync(ApiClient teacher, ApiClient student, Guid classId)
    {
        var (_, code, _) = await InviteAsync(teacher, classId);
        var res = await student.PostAsync("/api/classes/join", new { invitation = code });
        res.ShouldBe(HttpStatusCode.Created);
        return res.Id("studentId");
    }
}
