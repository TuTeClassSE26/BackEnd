using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Infrastructure.Persistence.Seeders;

/// <summary>
/// Tạo giáo viên 2, lớp Toán 9C và 20 học sinh với đúng id trong <see cref="TeacherTwoSeedData"/>.
/// Idempotent: bản ghi nào đã có (theo id) thì bỏ qua. Mật khẩu lấy từ cấu hình
/// <c>TeacherTwoSeed:Password</c> (env <c>TeacherTwoSeed__Password</c>); thiếu hoặc không hợp lệ thì không tạo gì.
/// RoleId và SubjectId (môn Toán) đọc từ DB đang chạy, không dùng id seed local.
/// </summary>
public sealed class TeacherTwoSeeder(
    IPasswordHasher passwordHasher,
    IConfiguration configuration,
    ILogger<TeacherTwoSeeder> logger) : IDataSeeder
{
    private const string ToanNormalizedName = "toan";

    // Sau Roles (10), Subjects (20), Users (30); trước các seeder lớp/bài tập demo.
    public int Order => 38;

    public async Task SeedAsync(ApplicationDbContext db, CancellationToken cancellationToken)
    {
        var password = configuration[TeacherTwoSeedData.PasswordConfigKey];
        if (string.IsNullOrWhiteSpace(password))
        {
            logger.LogInformation(
                "TeacherTwoSeeder: {Key} is not set. Skipping teacher2 data.",
                TeacherTwoSeedData.PasswordConfigKey);
            return;
        }

        if (password.Length is < 8 or > 128 || password == SeedConstants.DemoPassword)
        {
            logger.LogWarning(
                "TeacherTwoSeeder: {Key} must be 8-128 characters and not the public demo password. Skipping.",
                TeacherTwoSeedData.PasswordConfigKey);
            return;
        }

        var teacherRoleId = await FindRoleIdAsync(db, RoleNames.Teacher, cancellationToken);
        var studentRoleId = await FindRoleIdAsync(db, RoleNames.Student, cancellationToken);
        var toanSubjectId = await db.Subjects
            .Where(s => s.NormalizedName == ToanNormalizedName)
            .Select(s => (Guid?)s.SubjectId)
            .FirstOrDefaultAsync(cancellationToken);

        if (teacherRoleId is null || studentRoleId is null || toanSubjectId is null)
        {
            logger.LogWarning(
                "TeacherTwoSeeder: missing Teacher/Student role or subject '{Subject}'. Skipping.",
                ToanNormalizedName);
            return;
        }

        if (!await EmailsAreFreeAsync(db, cancellationToken))
        {
            return;
        }

        var passwordHash = passwordHasher.Hash(password);
        var now = DateTime.UtcNow;

        var existingUserIds = await db.Users
            .IgnoreQueryFilters()
            .Where(u => AllUserIds.Contains(u.UserId))
            .Select(u => u.UserId)
            .ToListAsync(cancellationToken);

        void AddUserIfMissing(Guid userId, int roleId, string fullName, string email)
        {
            if (existingUserIds.Contains(userId))
            {
                return;
            }

            db.Users.Add(new User
            {
                UserId = userId,
                RoleId = roleId,
                FullName = fullName,
                Email = email,
                Provider = AuthProvider.Local.ToString(),
                EmailVerified = true,
                PasswordHash = passwordHash,
                Status = UserStatus.Active.ToString(),
                CreatedAt = now,
                IsDeleted = false
            });
        }

        AddUserIfMissing(
            TeacherTwoSeedData.TeacherUserId,
            teacherRoleId.Value,
            TeacherTwoSeedData.TeacherFullName,
            TeacherTwoSeedData.TeacherEmail);
        foreach (var student in TeacherTwoSeedData.Students)
        {
            AddUserIfMissing(student.UserId, studentRoleId.Value, student.FullName, student.Email);
        }

        await db.SaveChangesAsync(cancellationToken);

        if (!await db.TeacherProfiles.IgnoreQueryFilters()
                .AnyAsync(t => t.TeacherId == TeacherTwoSeedData.TeacherProfileId, cancellationToken))
        {
            db.TeacherProfiles.Add(new TeacherProfile
            {
                TeacherId = TeacherTwoSeedData.TeacherProfileId,
                UserId = TeacherTwoSeedData.TeacherUserId,
                IsVip = false,
                CreatedAt = now,
                IsDeleted = false
            });
        }

        var studentProfileIds = TeacherTwoSeedData.Students.Select(s => s.ProfileId).ToList();
        var existingProfileIds = await db.StudentProfiles
            .IgnoreQueryFilters()
            .Where(s => studentProfileIds.Contains(s.StudentId))
            .Select(s => s.StudentId)
            .ToListAsync(cancellationToken);

        foreach (var student in TeacherTwoSeedData.Students.Where(s => !existingProfileIds.Contains(s.ProfileId)))
        {
            db.StudentProfiles.Add(new StudentProfile
            {
                StudentId = student.ProfileId,
                UserId = student.UserId,
                CreatedAt = now,
                IsDeleted = false
            });
        }

        await db.SaveChangesAsync(cancellationToken);

        if (!await db.TeacherSubjects.IgnoreQueryFilters()
                .AnyAsync(ts => ts.TeacherSubjectId == TeacherTwoSeedData.TeacherSubjectToanId, cancellationToken))
        {
            db.TeacherSubjects.Add(new TeacherSubject
            {
                TeacherSubjectId = TeacherTwoSeedData.TeacherSubjectToanId,
                TeacherId = TeacherTwoSeedData.TeacherProfileId,
                SubjectId = toanSubjectId.Value,
                IsPrimary = true,
                CreatedAt = now,
                IsDeleted = false
            });
        }

        if (!await db.Classes.IgnoreQueryFilters()
                .AnyAsync(c => c.ClassId == TeacherTwoSeedData.ClassId, cancellationToken))
        {
            db.Classes.Add(new ClassEntity
            {
                ClassId = TeacherTwoSeedData.ClassId,
                TeacherId = TeacherTwoSeedData.TeacherProfileId,
                SubjectId = toanSubjectId.Value,
                ClassName = TeacherTwoSeedData.ClassName,
                NormalizedClassName = ClassNameNormalizer.Normalize(TeacherTwoSeedData.ClassName),
                GradeLevel = ClassGradeLevel.Grade9.ToStorageValue(),
                // Tạm, giống mặc định của API tạo lớp: chưa chốt học phí.
                FeeType = ClassFeeType.Free.ToString(),
                FeeAmount = 0m,
                Status = ClassStatus.Active.ToString(),
                // Cùng giá trị mặc định với ClassSettingsInput của API tạo lớp.
                ClassSettings = new ClassSettings
                {
                    RequireStudentApproval = false,
                    AllowStudentLeave = true,
                    AllowFeedActivity = true,
                    SessionDurationMinutes = TeachingScheduleDefaults.DefaultSessionDurationMinutes,
                    TuitionCycleMonths = 1,
                    TuitionStartMonth = 1,
                    TuitionCycleSessions = 8,
                    TuitionPerSessionPricing = false
                },
                CreatedByUserId = TeacherTwoSeedData.TeacherUserId,
                CreatedAt = now,
                IsDeleted = false
            });
        }

        await db.SaveChangesAsync(cancellationToken);

        var classStudentIds = TeacherTwoSeedData.Students.Select(s => s.ClassStudentId).ToList();
        var existingMembershipIds = await db.ClassStudents
            .IgnoreQueryFilters()
            .Where(cs => classStudentIds.Contains(cs.ClassStudentId))
            .Select(cs => cs.ClassStudentId)
            .ToListAsync(cancellationToken);

        foreach (var student in TeacherTwoSeedData.Students.Where(s => !existingMembershipIds.Contains(s.ClassStudentId)))
        {
            db.ClassStudents.Add(new ClassStudent
            {
                ClassStudentId = student.ClassStudentId,
                ClassId = TeacherTwoSeedData.ClassId,
                StudentId = student.ProfileId,
                JoinedAt = TeacherTwoSeedData.JoinedAtUtc,
                Status = ClassStudentStatus.Active.ToString(),
                CreatedAt = now,
                IsDeleted = false
            });
        }

        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation(
            "TeacherTwoSeeder: teacher2, class {ClassName} and {Count} students ready.",
            TeacherTwoSeedData.ClassName,
            TeacherTwoSeedData.Students.Length);
    }

    private static readonly Guid[] AllUserIds =
        [TeacherTwoSeedData.TeacherUserId, .. TeacherTwoSeedData.Students.Select(s => s.UserId)];

    private static Task<int?> FindRoleIdAsync(
        ApplicationDbContext db,
        string roleName,
        CancellationToken cancellationToken) =>
        db.Roles
            .Where(r => r.RoleName == roleName)
            .Select(r => (int?)r.RoleId)
            .FirstOrDefaultAsync(cancellationToken);

    /// <summary>Không tạo gì nếu một email đã thuộc về user có id khác (tránh vỡ UX_Users_Email).</summary>
    private async Task<bool> EmailsAreFreeAsync(ApplicationDbContext db, CancellationToken cancellationToken)
    {
        var expected = TeacherTwoSeedData.Students
            .Select(s => (s.Email, s.UserId))
            .Append((TeacherTwoSeedData.TeacherEmail, TeacherTwoSeedData.TeacherUserId))
            .ToDictionary(x => x.Item1, x => x.Item2, StringComparer.OrdinalIgnoreCase);
        var emails = expected.Keys.ToList();

        var conflicts = (await db.Users
                .IgnoreQueryFilters()
                .Where(u => emails.Contains(u.Email))
                .Select(u => new { u.Email, u.UserId })
                .ToListAsync(cancellationToken))
            .Where(u => expected[u.Email] != u.UserId)
            .Select(u => u.Email)
            .ToList();

        if (conflicts.Count == 0)
        {
            return true;
        }

        logger.LogWarning(
            "TeacherTwoSeeder: emails already used by other accounts: {Emails}. Skipping.",
            string.Join(", ", conflicts));
        return false;
    }
}
