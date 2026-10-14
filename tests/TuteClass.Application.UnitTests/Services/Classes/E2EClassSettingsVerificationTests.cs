using TuteClass.Application.UnitTests.TestHelpers;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Materials;
using TuteClass.Domain.Entities.Schedules;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;
using TuteClass.Infrastructure.Services;

namespace TuteClass.Application.UnitTests.Services.Classes;

public sealed class E2EClassSettingsVerificationTests
{
    private static string ApiBaseUrl => LocalIntegrationSettings.ClassesApiUrl;
    private static string ConnectionString => LocalIntegrationSettings.ClassesConnection;

    [Fact]
    public async Task Run_Full_PostgreSQL_And_Api_ClassSettings_And_SoftDelete_E2E_Flow()
    {
        using var client = new HttpClient { BaseAddress = new Uri(ApiBaseUrl) };
        try
        {
            await client.GetAsync("/api/health");
        }
        catch
        {
            return;
        }

        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseNpgsql(ConnectionString, o => o.UseVector())
            .Options;

        await using var db = new ApplicationDbContext(options);
        var subject = await db.Subjects.AsNoTracking().FirstAsync();

        var owner = await CreateAndLoginAsync(client, db, "Teacher", "Owner Teacher");
        var otherTeacher = await CreateAndLoginAsync(client, db, "Teacher", "Other Teacher");
        var student = await CreateAndLoginAsync(client, db, "Student", "Student");

        var createRequest = AuthorizedJsonRequest(
            HttpMethod.Post,
            "/api/classes",
            owner.Token,
            new
            {
                className = $"Class Settings E2E {Guid.NewGuid():N}",
                imageUrl = "/uploads/classes/banner.jpg",
                subjectId = subject.SubjectId,
                gradeLevel = "Grade9",
                description = "Initial E2E description",
                settings = new
                {
                    requireStudentApproval = false,
                    allowStudentLeave = true,
                    allowFeedActivity = true
                }
            });
        var createResponse = await client.SendAsync(createRequest);
        createResponse.StatusCode.Should().Be(HttpStatusCode.Created);

        using var createDocument = JsonDocument.Parse(await createResponse.Content.ReadAsStringAsync());
        var classId = createDocument.RootElement.GetProperty("classId").GetGuid();
        var originalClass = await db.Classes.AsNoTracking().SingleAsync(c => c.ClassId == classId);

        (await client.GetAsync($"/api/classes/{classId}/settings"))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await client.SendAsync(new HttpRequestMessage(HttpMethod.Put, $"/api/classes/{classId}/settings")
        {
            Content = new StringContent(JsonSerializer.Serialize(new { }), Encoding.UTF8, "application/json")
        })).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await client.DeleteAsync($"/api/classes/{classId}"))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await client.SendAsync(AuthorizedRequest(HttpMethod.Get, $"/api/classes/{classId}/settings", student.Token)))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await client.SendAsync(AuthorizedRequest(HttpMethod.Get, $"/api/classes/{classId}/settings", otherTeacher.Token)))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var ownerGetResponse = await client.SendAsync(
            AuthorizedRequest(HttpMethod.Get, $"/api/classes/{classId}/settings", owner.Token));
        ownerGetResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        using (var getDocument = JsonDocument.Parse(await ownerGetResponse.Content.ReadAsStringAsync()))
        {
            var root = getDocument.RootElement;
            root.GetProperty("classId").GetGuid().Should().Be(classId);
            root.GetProperty("imageUrl").GetString().Should().Be("/uploads/classes/banner.jpg");
            root.GetProperty("subject").GetProperty("subjectId").GetGuid().Should().Be(subject.SubjectId);
            root.GetProperty("gradeLevel").GetString().Should().Be("Grade9");
            root.GetProperty("feeType").GetString().Should().Be("Free");
            root.GetProperty("feeAmount").GetDecimal().Should().Be(0m);
            root.GetProperty("status").GetString().Should().Be("Active");
            root.GetProperty("settings").GetProperty("allowStudentLeave").GetBoolean().Should().BeTrue();
            root.GetProperty("settings").GetProperty("sessionDurationMinutes").GetInt32().Should().Be(90);
            root.GetProperty("settings").GetProperty("tuitionStartDate").ValueKind.Should().Be(JsonValueKind.Null);
            root.GetProperty("settings").GetProperty("tuitionEndDate").ValueKind.Should().Be(JsonValueKind.Null);
        }

        var updatePayload = new
        {
            className = $"Updated Class Settings E2E {Guid.NewGuid():N}",
            imageUrl = (string?)null,
            gradeLevel = "Grade10",
            description = "Updated E2E description",
            feeType = "Monthly",
            feeAmount = 500000m,
            status = "Completed",
            settings = new
            {
                requireStudentApproval = true,
                allowStudentLeave = false,
                allowFeedActivity = false,
                sessionDurationMinutes = 120,
                tuitionStartDate = "2026-11-02",
                tuitionEndDate = "2026-11-30"
            }
        };

        var missingSettingsPayload = new
        {
            className = "Missing settings",
            imageUrl = (string?)null,
            gradeLevel = "Grade10",
            description = (string?)null,
            feeType = "Free",
            feeAmount = 0m,
            status = "Active",
            settings = (object?)null
        };
        (await client.SendAsync(AuthorizedJsonRequest(
            HttpMethod.Put,
            $"/api/classes/{classId}/settings",
            owner.Token,
            missingSettingsPayload))).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var numericGradePayload = new
        {
            className = "Numeric grade rejected",
            imageUrl = (string?)null,
            gradeLevel = "10",
            description = (string?)null,
            feeType = "Free",
            feeAmount = 0m,
            status = "Active",
            settings = new
            {
                requireStudentApproval = false,
                allowStudentLeave = true,
                allowFeedActivity = true
            }
        };
        (await client.SendAsync(AuthorizedJsonRequest(
            HttpMethod.Put,
            $"/api/classes/{classId}/settings",
            owner.Token,
            numericGradePayload))).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        (await client.SendAsync(AuthorizedJsonRequest(
            HttpMethod.Put,
            $"/api/classes/{classId}/settings",
            student.Token,
            updatePayload))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await client.SendAsync(AuthorizedJsonRequest(
            HttpMethod.Put,
            $"/api/classes/{classId}/settings",
            otherTeacher.Token,
            updatePayload))).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var ownerPutResponse = await client.SendAsync(AuthorizedJsonRequest(
            HttpMethod.Put,
            $"/api/classes/{classId}/settings",
            owner.Token,
            updatePayload));
        ownerPutResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        var completedGetResponse = await client.SendAsync(
            AuthorizedRequest(HttpMethod.Get, $"/api/classes/{classId}/settings", owner.Token));
        completedGetResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        using (var completedDocument = JsonDocument.Parse(await completedGetResponse.Content.ReadAsStringAsync()))
        {
            completedDocument.RootElement.GetProperty("status").GetString().Should().Be("Completed");
            completedDocument.RootElement.GetProperty("settings").GetProperty("tuitionStartDate").GetString().Should().Be("2026-11-02");
            completedDocument.RootElement.GetProperty("settings").GetProperty("tuitionEndDate").GetString().Should().Be("2026-11-30");
        }

        db.ChangeTracker.Clear();
        var updatedClass = await db.Classes
            .AsNoTracking()
            .Include(c => c.ClassSettings)
            .SingleAsync(c => c.ClassId == classId);
        updatedClass.ImageUrl.Should().BeNull();
        updatedClass.GradeLevel.Should().Be("Grade10");
        updatedClass.FeeType.Should().Be("Monthly");
        updatedClass.FeeAmount.Should().Be(500000m);
        updatedClass.Status.Should().Be("Completed");
        updatedClass.ClassSettings!.TuitionStartDate.Should().Be(new DateOnly(2026, 11, 2));
        updatedClass.ClassSettings.TuitionEndDate.Should().Be(new DateOnly(2026, 11, 30));
        updatedClass.SubjectId.Should().Be(originalClass.SubjectId);
        updatedClass.TeacherId.Should().Be(originalClass.TeacherId);
        updatedClass.ClassSettings.Should().NotBeNull();
        updatedClass.ClassSettings!.RequireStudentApproval.Should().BeTrue();
        updatedClass.ClassSettings.AllowStudentLeave.Should().BeFalse();
        updatedClass.ClassSettings.AllowFeedActivity.Should().BeFalse();
        updatedClass.ClassSettings.SessionDurationMinutes.Should().Be(120);

        var studentProfileId = await db.StudentProfiles
            .Where(profile => profile.UserId == student.UserId)
            .Select(profile => profile.StudentId)
            .SingleAsync();
        var assignmentId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var materialId = Guid.NewGuid();
        var classStudentId = Guid.NewGuid();
        db.ClassStudents.Add(new ClassStudent
        {
            ClassStudentId = classStudentId,
            ClassId = classId,
            StudentId = studentProfileId,
            JoinedAt = DateTime.UtcNow,
            Status = ClassStudentStatus.Active.ToString()
        });
        db.Assignments.Add(new Assignment
        {
            AssignmentId = assignmentId,
            ClassId = classId,
            CreatedByTeacherId = originalClass.TeacherId,
            Title = "Preserved assignment",
            Status = "Draft"
        });
        db.ClassSessions.Add(new ClassSession
        {
            SessionId = sessionId,
            ClassId = classId,
            StartDateTime = DateTime.UtcNow.AddDays(1),
            EndDateTime = DateTime.UtcNow.AddDays(1).AddHours(1),
            Status = "Scheduled"
        });
        db.LearningMaterials.Add(new LearningMaterial
        {
            MaterialId = materialId,
            ClassId = classId,
            Title = "Preserved material",
            FileUrl = "/materials/preserved.pdf",
            MaterialType = "Document",
            UploadedByUserId = owner.UserId
        });
        await db.SaveChangesAsync();

        (await client.SendAsync(AuthorizedRequest(HttpMethod.Delete, $"/api/classes/{classId}", student.Token)))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await client.SendAsync(AuthorizedRequest(HttpMethod.Delete, $"/api/classes/{classId}", otherTeacher.Token)))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await client.SendAsync(AuthorizedRequest(HttpMethod.Delete, $"/api/classes/{Guid.NewGuid()}", owner.Token)))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);

        var ownerDeleteResponse = await client.SendAsync(
            AuthorizedRequest(HttpMethod.Delete, $"/api/classes/{classId}", owner.Token));
        ownerDeleteResponse.StatusCode.Should().Be(HttpStatusCode.NoContent);

        db.ChangeTracker.Clear();
        var deletedClass = await db.Classes
            .IgnoreQueryFilters()
            .AsNoTracking()
            .SingleAsync(c => c.ClassId == classId);
        deletedClass.IsDeleted.Should().BeTrue();
        deletedClass.DeletedAt.Should().NotBeNull();
        deletedClass.DeletedByUserId.Should().Be(owner.UserId);
        (await db.ClassSettings.IgnoreQueryFilters().CountAsync(s => s.ClassId == classId)).Should().Be(1);
        (await db.ClassStudents.IgnoreQueryFilters().CountAsync(s => s.ClassStudentId == classStudentId)).Should().Be(1);
        (await db.Assignments.IgnoreQueryFilters().CountAsync(a => a.AssignmentId == assignmentId)).Should().Be(1);
        (await db.ClassSessions.IgnoreQueryFilters().CountAsync(s => s.SessionId == sessionId)).Should().Be(1);
        (await db.LearningMaterials.IgnoreQueryFilters().CountAsync(m => m.MaterialId == materialId)).Should().Be(1);

        (await client.SendAsync(AuthorizedRequest(HttpMethod.Get, $"/api/classes/{classId}/settings", owner.Token)))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    private static HttpRequestMessage AuthorizedRequest(HttpMethod method, string path, string token)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return request;
    }

    private static HttpRequestMessage AuthorizedJsonRequest(
        HttpMethod method,
        string path,
        string token,
        object payload)
    {
        var request = AuthorizedRequest(method, path, token);
        request.Content = new StringContent(JsonSerializer.Serialize(payload), Encoding.UTF8, "application/json");
        return request;
    }

    private static async Task<TestIdentity> CreateAndLoginAsync(
        HttpClient client,
        ApplicationDbContext db,
        string role,
        string fullName)
    {
        var email = $"class_settings_{Guid.NewGuid():N}@test.com";
        const string password = "Password123!";
        db.ChangeTracker.Clear();
        var roleId = await db.Roles
            .Where(candidate => candidate.RoleName == role)
            .Select(candidate => candidate.RoleId)
            .SingleAsync();
        var user = new User
        {
            Email = email,
            FullName = fullName,
            PasswordHash = new PasswordHasher().Hash(password),
            Provider = AuthProvider.Local.ToString(),
            EmailVerified = true,
            RoleId = roleId,
            Status = UserStatus.Active.ToString()
        };
        if (role == RoleNames.Teacher)
        {
            user.TeacherProfile = new TeacherProfile { UserId = user.UserId };
        }
        else
        {
            user.StudentProfile = new StudentProfile { UserId = user.UserId };
        }

        db.Users.Add(user);
        await db.SaveChangesAsync();

        var loginResponse = await client.PostAsync(
            "/api/auth/login",
            new StringContent(
                JsonSerializer.Serialize(new { email, password }),
                Encoding.UTF8,
                "application/json"));
        loginResponse.StatusCode.Should().Be(HttpStatusCode.OK);
        using var loginDocument = JsonDocument.Parse(await loginResponse.Content.ReadAsStringAsync());
        return new TestIdentity(
            user.UserId,
            loginDocument.RootElement.GetProperty("accessToken").GetString()!);
    }

    private sealed record TestIdentity(Guid UserId, string Token);
}
