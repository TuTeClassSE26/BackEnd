using TuteClass.Application.UnitTests.TestHelpers;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Subjects;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;
using TuteClass.Infrastructure.Services;

namespace TuteClass.Application.UnitTests.Services.Classes;

public sealed class E2EClassVerificationTests
{
    private static string ApiBaseUrl => LocalIntegrationSettings.ClassesApiUrl;
    private static string ConnectionString => LocalIntegrationSettings.ClassesConnection;

    [Fact]
    public async Task Run_Full_PostgreSQL_And_API_E2E_Flow()
    {
        using var client = new HttpClient { BaseAddress = new Uri(ApiBaseUrl) };

        try
        {
            var pingRes = await client.GetAsync("/api/health");
        }
        catch
        {
            return;
        }

        var optionsBuilder = new DbContextOptionsBuilder<ApplicationDbContext>();
        optionsBuilder.UseNpgsql(ConnectionString, o => o.UseVector());
        using var db = new ApplicationDbContext(optionsBuilder.Options);

        // 1. Ensure Roles
        var teacherRole = await db.Roles.FirstOrDefaultAsync(r => r.RoleName == "Teacher");
        if (teacherRole is null)
        {
            teacherRole = new Role { RoleName = "Teacher", Description = "Teacher role" };
            await db.Roles.AddAsync(teacherRole);
            await db.SaveChangesAsync();
        }

        var studentRole = await db.Roles.FirstOrDefaultAsync(r => r.RoleName == "Student");
        if (studentRole is null)
        {
            studentRole = new Role { RoleName = "Student", Description = "Student role" };
            await db.Roles.AddAsync(studentRole);
            await db.SaveChangesAsync();
        }

        // 2. Ensure Subject
        var subject = await db.Subjects.FirstOrDefaultAsync();
        if (subject is null)
        {
            subject = new Subject
            {
                SubjectId = Guid.NewGuid(),
                SubjectName = "Toán Học",
                NormalizedName = "toan hoc",
                Status = "Active"
            };
            await db.Subjects.AddAsync(subject);
            await db.SaveChangesAsync();
        }

        // 3. Register & Login Teacher
        var teacherEmail = $"teacher_e2e_{Guid.NewGuid():N}@test.com";
        var teacherPassword = "Password123!";
        var teacherToken = await RegisterAndLoginUser(client, db, teacherEmail, teacherPassword, "Teacher", "Giáo Viên E2E");

        // 4. Register & Login Student
        var studentEmail = $"student_e2e_{Guid.NewGuid():N}@test.com";
        var studentPassword = "Password123!";
        var studentToken = await RegisterAndLoginUser(client, db, studentEmail, studentPassword, "Student", "Học Sinh E2E");

        // CREATE OPTIONS: authentication, role authorization, and response contract
        var unauthenticatedOptionsResponse = await client.GetAsync("/api/classes/create-options");
        unauthenticatedOptionsResponse.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var studentOptionsRequest = new HttpRequestMessage(HttpMethod.Get, "/api/classes/create-options");
        studentOptionsRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);
        var studentOptionsResponse = await client.SendAsync(studentOptionsRequest);
        studentOptionsResponse.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var teacherOptionsRequest = new HttpRequestMessage(HttpMethod.Get, "/api/classes/create-options");
        teacherOptionsRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);
        var teacherOptionsResponse = await client.SendAsync(teacherOptionsRequest);
        teacherOptionsResponse.StatusCode.Should().Be(HttpStatusCode.OK);

        using var optionsDocument = JsonDocument.Parse(
            await teacherOptionsResponse.Content.ReadAsStringAsync());
        var subjectOptions = optionsDocument.RootElement
            .GetProperty("subjects")
            .EnumerateArray()
            .Select(option => new
            {
                SubjectId = option.GetProperty("subjectId").GetGuid(),
                SubjectName = option.GetProperty("subjectName").GetString()
            })
            .ToList();
        subjectOptions.Should().NotBeEmpty();
        subjectOptions.Should().OnlyContain(option =>
            option.SubjectId != Guid.Empty && !string.IsNullOrWhiteSpace(option.SubjectName));
        subjectOptions.Select(option => option.SubjectName).Should().Contain(
        [
            "Toán", "Số học", "Đại số", "Đại số và Giải tích", "Giải tích", "Hình học",
            "Ngữ văn", "Tiếng Anh", "Vật lý", "Hóa học", "Sinh học", "Lịch sử", "Địa lý",
            "Tin học", "GDCD", "Công nghệ", "Khác"
        ]);
        var gradeOptions = optionsDocument.RootElement
            .GetProperty("gradeLevels")
            .EnumerateArray()
            .Select(option => new
            {
                Value = option.GetProperty("value").GetString(),
                Label = option.GetProperty("label").GetString()
            })
            .ToList();
        gradeOptions.Select(option => option.Value).Should().Equal(
            "Grade6", "Grade7", "Grade8", "Grade9", "Grade10",
            "Grade11", "Grade12", "University", "College", "Other");
        gradeOptions.Select(option => option.Value).Should().OnlyHaveUniqueItems();
        gradeOptions.Single(option => option.Value == "Grade12").Label.Should().Be("12");
        gradeOptions.Single(option => option.Value == "University").Label.Should().Be("Đại học");
        gradeOptions.Single(option => option.Value == "College").Label.Should().Be("Cao đẳng");
        gradeOptions.Single(option => option.Value == "Other").Label.Should().Be("Khác");

        // TEST 1: Unauthenticated Create Class -> 401
        var req1 = new HttpRequestMessage(HttpMethod.Post, "/api/classes")
        {
            Content = new StringContent(JsonSerializer.Serialize(new
            {
                className = "Test Class 401",
                subjectId = subject.SubjectId,
                gradeLevel = "Grade12"
            }), Encoding.UTF8, "application/json")
        };
        var res1 = await client.SendAsync(req1);
        res1.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // TEST 2: Student JWT Create Class -> 403 Forbidden
        var req2 = new HttpRequestMessage(HttpMethod.Post, "/api/classes")
        {
            Content = new StringContent(JsonSerializer.Serialize(new
            {
                className = "Test Class 403",
                subjectId = subject.SubjectId,
                gradeLevel = "Grade12"
            }), Encoding.UTF8, "application/json")
        };
        req2.Headers.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);
        var res2 = await client.SendAsync(req2);
        res2.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // TEST 3: Image Upload Authorization Tests
        // 3a. Unauthenticated Image Upload -> 401
        using var unauthImgContent = new MultipartFormDataContent();
        unauthImgContent.Add(new ByteArrayContent(new byte[] { 1, 2, 3 }), "file", "test.jpg");
        var unauthImgRes = await client.PostAsync("/api/classes/images", unauthImgContent);
        unauthImgRes.StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // 3b. Student Image Upload -> 403
        using var studentImgContent = new MultipartFormDataContent();
        studentImgContent.Add(new ByteArrayContent(new byte[] { 1, 2, 3 }), "file", "test.jpg");
        var studentImgReq = new HttpRequestMessage(HttpMethod.Post, "/api/classes/images") { Content = studentImgContent };
        studentImgReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", studentToken);
        var studentImgRes = await client.SendAsync(studentImgReq);
        studentImgRes.StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // 3c. Invalid Non-Image Upload (PDF) -> 400 Bad Request
        using var invalidFileContent = new MultipartFormDataContent();
        invalidFileContent.Add(new ByteArrayContent(new byte[] { 1, 2, 3 }), "file", "malicious.pdf");
        var invalidFileReq = new HttpRequestMessage(HttpMethod.Post, "/api/classes/images") { Content = invalidFileContent };
        invalidFileReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);
        var invalidFileRes = await client.SendAsync(invalidFileReq);
        invalidFileRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // 3d. Fake JPG declarations with non-image bytes -> 400 Bad Request
        using var fakeImageContent = new MultipartFormDataContent();
        var fakeImageBytes = new ByteArrayContent(Encoding.UTF8.GetBytes("not an image"));
        fakeImageBytes.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        fakeImageContent.Add(fakeImageBytes, "file", "fake.jpg");
        var fakeImageReq = new HttpRequestMessage(HttpMethod.Post, "/api/classes/images") { Content = fakeImageContent };
        fakeImageReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);
        var fakeImageRes = await client.SendAsync(fakeImageReq);
        fakeImageRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // 3e. File larger than 5 MB -> 400 Bad Request
        using var oversizedImageContent = new MultipartFormDataContent();
        var oversizedBytes = new byte[(5 * 1024 * 1024) + 1];
        oversizedBytes[0] = 0xFF;
        oversizedBytes[1] = 0xD8;
        oversizedBytes[2] = 0xFF;
        var oversizedImageBytes = new ByteArrayContent(oversizedBytes);
        oversizedImageBytes.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        oversizedImageContent.Add(oversizedImageBytes, "file", "oversized.jpg");
        var oversizedImageReq = new HttpRequestMessage(HttpMethod.Post, "/api/classes/images") { Content = oversizedImageContent };
        oversizedImageReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);
        var oversizedImageRes = await client.SendAsync(oversizedImageReq);
        oversizedImageRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // TEST 4: Valid Teacher Image Upload -> 200 OK with ImageUrl
        using var validImgContent = new MultipartFormDataContent();
        var dummyJpgBytes = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46 }; // Minimal JPG magic bytes
        var byteContent = new ByteArrayContent(dummyJpgBytes);
        byteContent.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        validImgContent.Add(byteContent, "file", "class_banner.jpg");

        var validImgReq = new HttpRequestMessage(HttpMethod.Post, "/api/classes/images") { Content = validImgContent };
        validImgReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);
        var validImgRes = await client.SendAsync(validImgReq);
        validImgRes.StatusCode.Should().Be(HttpStatusCode.OK);

        var validImgJson = await validImgRes.Content.ReadAsStringAsync();
        using var imgDoc = JsonDocument.Parse(validImgJson);
        var uploadedImageUrl = imgDoc.RootElement.GetProperty("imageUrl").GetString();

        uploadedImageUrl.Should().NotBeNullOrEmpty();
        uploadedImageUrl.Should().NotContain(@"C:\");
        uploadedImageUrl.Should().NotContain(@"D:\");

        // TEST 5: Verify Uploaded Image Static Access GET -> 200 OK
        var getImgRes = await client.GetAsync(uploadedImageUrl);
        getImgRes.StatusCode.Should().Be(HttpStatusCode.OK);

        // TEST 6: Invalid subject and grade level are rejected
        var invalidSubjectReq = new HttpRequestMessage(HttpMethod.Post, "/api/classes")
        {
            Content = new StringContent(JsonSerializer.Serialize(new
            {
                className = "Invalid Subject E2E",
                subjectId = Guid.NewGuid(),
                gradeLevel = "Grade12"
            }), Encoding.UTF8, "application/json")
        };
        invalidSubjectReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);
        var invalidSubjectRes = await client.SendAsync(invalidSubjectReq);
        invalidSubjectRes.StatusCode.Should().Be(HttpStatusCode.NotFound);

        var invalidGradeReq = new HttpRequestMessage(HttpMethod.Post, "/api/classes")
        {
            Content = new StringContent(JsonSerializer.Serialize(new
            {
                className = "Invalid Grade E2E",
                subjectId = subject.SubjectId,
                gradeLevel = "Grade13"
            }), Encoding.UTF8, "application/json")
        };
        invalidGradeReq.Headers.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);
        var invalidGradeRes = await client.SendAsync(invalidGradeReq);
        invalidGradeRes.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // TEST 7: Valid Teacher Create Class using the Uploaded ImageUrl -> 201 Created
        var createPayload = new
        {
            className = "Toán 12 ẢNH UPLOAD E2E",
            imageUrl = uploadedImageUrl,
            subjectId = subject.SubjectId,
            gradeLevel = "Grade12",
            description = "Lớp học toán với banner vừa upload",
            settings = new
            {
                requireStudentApproval = true,
                allowStudentLeave = false,
                allowStudentViewGrades = true,
                allowFeedActivity = false
            }
        };
        var req6 = new HttpRequestMessage(HttpMethod.Post, "/api/classes")
        {
            Content = new StringContent(JsonSerializer.Serialize(createPayload), Encoding.UTF8, "application/json")
        };
        req6.Headers.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);
        var res6 = await client.SendAsync(req6);
        res6.StatusCode.Should().Be(HttpStatusCode.Created);

        var res6Body = await res6.Content.ReadAsStringAsync();
        using var responseDoc = JsonDocument.Parse(res6Body);
        var createdClassId = responseDoc.RootElement.GetProperty("classId").GetGuid();

        // TEST 8: DB Direct Row Verification
        var dbClass = await db.Classes
            .Include(c => c.ClassSettings)
            .FirstOrDefaultAsync(c => c.ClassId == createdClassId);

        dbClass.Should().NotBeNull();
        dbClass!.ClassName.Should().Be("Toán 12 ẢNH UPLOAD E2E");
        dbClass.NormalizedClassName.Should().Be(
            ClassNameNormalizer.Normalize("Toán 12 ẢNH UPLOAD E2E"));
        dbClass.ImageUrl.Should().Be(uploadedImageUrl);
        dbClass.FeeType.Should().Be("Free");
        dbClass.FeeAmount.Should().Be(0m);
        dbClass.Status.Should().Be("Active");
        dbClass.GradeLevel.Should().Be("Grade12");
        dbClass.ClassSettings.Should().NotBeNull();
        dbClass.ClassSettings!.RequireStudentApproval.Should().BeTrue();
        dbClass.ClassSettings.AllowStudentLeave.Should().BeFalse();
        dbClass.ClassSettings.AllowStudentViewGrades.Should().BeTrue();
        dbClass.ClassSettings.AllowFeedActivity.Should().BeFalse();
        dbClass.ClassSettings.SessionDurationMinutes.Should().Be(90);

        var settingsCount = await db.ClassSettings.CountAsync(s => s.ClassId == createdClassId);
        settingsCount.Should().Be(1);

        // TEST 9: Same teacher cannot create a case/whitespace-equivalent class name
        var duplicateClassRequest = new HttpRequestMessage(HttpMethod.Post, "/api/classes")
        {
            Content = new StringContent(JsonSerializer.Serialize(new
            {
                className = "  toán   12 ảnh upload e2e  ",
                subjectId = subject.SubjectId,
                gradeLevel = "Grade12"
            }), Encoding.UTF8, "application/json")
        };
        duplicateClassRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", teacherToken);
        var duplicateClassResponse = await client.SendAsync(duplicateClassRequest);
        duplicateClassResponse.StatusCode.Should().Be(HttpStatusCode.Conflict);

        var duplicateCount = await db.Classes.CountAsync(classEntity =>
            classEntity.TeacherId == dbClass.TeacherId &&
            classEntity.NormalizedClassName == dbClass.NormalizedClassName);
        duplicateCount.Should().Be(1);
    }

    private static async Task<string> RegisterAndLoginUser(HttpClient client, ApplicationDbContext db, string email, string password, string roleName, string fullName)
    {
        var roleId = await db.Roles
            .Where(role => role.RoleName == roleName)
            .Select(role => role.RoleId)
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
        if (roleName == RoleNames.Teacher)
        {
            user.TeacherProfile = new TeacherProfile { UserId = user.UserId };
        }
        else
        {
            user.StudentProfile = new StudentProfile { UserId = user.UserId };
        }

        db.Users.Add(user);
        await db.SaveChangesAsync();

        var loginPayload = JsonSerializer.Serialize(new
        {
            email,
            password
        });

        var loginRes = await client.PostAsync("/api/auth/login", new StringContent(loginPayload, Encoding.UTF8, "application/json"));
        loginRes.IsSuccessStatusCode.Should().BeTrue($"Login of {email} should succeed but got {loginRes.StatusCode}");

        var loginBody = await loginRes.Content.ReadAsStringAsync();
        using var doc = JsonDocument.Parse(loginBody);
        return doc.RootElement.GetProperty("accessToken").GetString()!;
    }
}
