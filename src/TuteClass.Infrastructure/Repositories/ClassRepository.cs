using Microsoft.EntityFrameworkCore;
using TuteClass.Application.IRepository;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Infrastructure.Repositories;

/// <summary>
/// EF implementation for IClassRepository. Put Include/query logic only here.
/// </summary>
public sealed class ClassRepository(ApplicationDbContext context) : IClassRepository
{
    public Task<bool> ExistsByTeacherAndNormalizedNameAsync(
        Guid teacherId,
        string normalizedClassName,
        CancellationToken cancellationToken = default)
    {
        return context.Classes
            .AsNoTracking()
            .AnyAsync(
                classEntity =>
                    classEntity.TeacherId == teacherId &&
                    classEntity.NormalizedClassName == normalizedClassName,
                cancellationToken);
    }

    public async Task AddAsync(ClassEntity classEntity, CancellationToken cancellationToken = default)
    {
        await context.Classes.AddAsync(classEntity, cancellationToken);
    }

    public async Task<ClassEntity?> GetByIdWithDetailsAsync(Guid classId, CancellationToken cancellationToken = default)
    {
        return await context.Classes
            .Include(c => c.Subject)
            .Include(c => c.Teacher)
            .Include(c => c.ClassSettings)
            .FirstOrDefaultAsync(c => c.ClassId == classId, cancellationToken);
    }

    public async Task<IReadOnlyList<ClassStudent>> GetActiveEnrollmentsForStudentAsync(
        Guid studentId,
        CancellationToken cancellationToken = default)
    {
        var active = ClassStudentStatus.Active.ToString();

        return await context.ClassStudents
            .AsNoTracking()
            .Where(cs => cs.StudentId == studentId && cs.Status == active)
            .Include(cs => cs.Class)
                .ThenInclude(c => c.Subject)
            .Include(cs => cs.Class)
                .ThenInclude(c => c.Teacher)
                    .ThenInclude(t => t.User)
            .OrderBy(cs => cs.JoinedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<ClassEntity?> GetByIdAsync(
        Guid classId,
        CancellationToken cancellationToken = default)
    {
        return await context.Classes
            .FirstOrDefaultAsync(c => c.ClassId == classId, cancellationToken);
    }

    public async Task<bool> InviteCodeExistsAsync(
        string inviteCode,
        CancellationToken cancellationToken = default)
    {
        return await context.ClassInvitations
            .AnyAsync(i => i.InviteCode == inviteCode, cancellationToken);
    }

    public async Task<bool> InviteTokenExistsAsync(
        string inviteToken,
        CancellationToken cancellationToken = default)
    {
        return await context.ClassInvitations
            .AnyAsync(i => i.InviteToken == inviteToken, cancellationToken);
    }

    public async Task AddInvitationAsync(
        ClassInvitation invitation,
        CancellationToken cancellationToken = default)
    {
        await context.ClassInvitations.AddAsync(invitation, cancellationToken);
    }
}
