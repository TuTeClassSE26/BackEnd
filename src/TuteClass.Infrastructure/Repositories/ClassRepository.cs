using Microsoft.EntityFrameworkCore;
using TuteClass.Application.IRepository;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Infrastructure.Repositories;

/// <summary>
/// EF implementation for IClassRepository. Put Include/query logic only here.
/// </summary>
public sealed class ClassRepository(ApplicationDbContext context) : IClassRepository
{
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
