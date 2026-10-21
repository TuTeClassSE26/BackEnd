using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Infrastructure.Persistence.Seeders;

public sealed class UserSeeder(
    IPasswordHasher passwordHasher,
    ILogger<UserSeeder> logger) : IDataSeeder
{
    public int Order => 30;

    public async Task SeedAsync(ApplicationDbContext db, CancellationToken cancellationToken)
    {
        var existingUserIds = await db.Users
            .IgnoreQueryFilters()
            .Where(u => SeedConstants.SeedUserIds.Contains(u.UserId))
            .Select(u => u.UserId)
            .ToListAsync(cancellationToken);

        var passwordHash = passwordHasher.Hash(SeedConstants.DemoPassword);
        var now = DateTime.UtcNow;

        if (existingUserIds.Count < SeedConstants.SeedUserIds.Length)
        {
            void AddUserIfMissing(
                Guid userId,
                int roleId,
                string fullName,
                string email)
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

            AddUserIfMissing(SeedConstants.AdminUserId, RoleNames.AdminRoleId, "System Admin", SeedConstants.AdminEmail);
            AddUserIfMissing(SeedConstants.TeacherUserId, RoleNames.TeacherRoleId, "Nguyễn Lan", SeedConstants.TeacherEmail);
            AddUserIfMissing(SeedConstants.Student1UserId, RoleNames.StudentRoleId, "Minh Anh", SeedConstants.Student1Email);
            AddUserIfMissing(SeedConstants.Student2UserId, RoleNames.StudentRoleId, "Bảo Khang", SeedConstants.Student2Email);
            AddUserIfMissing(SeedConstants.Student3UserId, RoleNames.StudentRoleId, "Thảo Vy", SeedConstants.Student3Email);
            foreach (var student in SeedConstants.AdditionalDemoStudents)
            {
                AddUserIfMissing(student.UserId, RoleNames.StudentRoleId, student.FullName, student.Email);
            }

            await db.SaveChangesAsync(cancellationToken);
        }

        var existingTeacherProfile = await db.TeacherProfiles
            .IgnoreQueryFilters()
            .AnyAsync(t => t.TeacherId == SeedConstants.TeacherProfileId, cancellationToken);

        if (!existingTeacherProfile)
        {
            db.TeacherProfiles.Add(new TeacherProfile
            {
                TeacherId = SeedConstants.TeacherProfileId,
                UserId = SeedConstants.TeacherUserId,
                Bio = "Giáo viên demo TuteClass",
                IsVip = false,
                CreatedAt = now,
                IsDeleted = false
            });
            await db.SaveChangesAsync(cancellationToken);
        }

        async Task AddStudentIfMissing(Guid profileId, Guid userId, string? school)
        {
            var exists = await db.StudentProfiles
                .IgnoreQueryFilters()
                .AnyAsync(s => s.StudentId == profileId, cancellationToken);
            if (exists)
            {
                return;
            }

            db.StudentProfiles.Add(new StudentProfile
            {
                StudentId = profileId,
                UserId = userId,
                SchoolName = school,
                CreatedAt = now,
                IsDeleted = false
            });
        }

        await AddStudentIfMissing(SeedConstants.Student1ProfileId, SeedConstants.Student1UserId, "THCS Demo");
        await AddStudentIfMissing(SeedConstants.Student2ProfileId, SeedConstants.Student2UserId, "THCS Demo");
        await AddStudentIfMissing(SeedConstants.Student3ProfileId, SeedConstants.Student3UserId, "Đại học Demo");
        foreach (var student in SeedConstants.AdditionalDemoStudents)
        {
            await AddStudentIfMissing(student.ProfileId, student.UserId, student.School);
        }

        await db.SaveChangesAsync(cancellationToken);

        async Task AddTeacherSubjectIfMissing(Guid id, Guid subjectId)
        {
            var exists = await db.TeacherSubjects
                .IgnoreQueryFilters()
                .AnyAsync(ts => ts.TeacherSubjectId == id, cancellationToken);
            if (exists)
            {
                return;
            }

            db.TeacherSubjects.Add(new TeacherSubject
            {
                TeacherSubjectId = id,
                TeacherId = SeedConstants.TeacherProfileId,
                SubjectId = subjectId,
                CreatedAt = now,
                IsDeleted = false
            });
        }

        await AddTeacherSubjectIfMissing(SeedConstants.TeacherSubjectToanId, SeedConstants.SubjectToanId);
        await AddTeacherSubjectIfMissing(SeedConstants.TeacherSubjectAnhId, SeedConstants.SubjectAnhId);
        await db.SaveChangesAsync(cancellationToken);

        logger.LogInformation("UserSeeder: demo admin/teacher/students ready.");
    }
}
