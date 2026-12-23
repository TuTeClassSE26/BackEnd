using Microsoft.EntityFrameworkCore;
using TuteClass.Application.IRepository;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Tuition;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Infrastructure.Repositories;

public sealed class TuitionRepository(ApplicationDbContext context) : ITuitionRepository
{
    public async Task<IReadOnlyList<Guid>> GetAccessibleClassIdsAsync(Guid userId, Guid? classId, CancellationToken ct) =>
        await context.Classes.AsNoTracking()
            .Where(c => (!classId.HasValue || c.ClassId == classId.Value) &&
                (c.Teacher.UserId == userId || c.ClassStudents.Any(s => s.Student.UserId == userId && (s.Status == "Active" || s.Status == "Left" || s.Status == "Removed"))))
            .OrderBy(c => c.ClassId).Select(c => c.ClassId).ToListAsync(ct);
    public Task<ClassEntity?> GetClassAsync(Guid classId, CancellationToken ct) => context.Classes
        .Include(c => c.Teacher).ThenInclude(t => t.User).Include(c => c.ClassSettings)
        .Include(c => c.ClassStudents).ThenInclude(s => s.Student).ThenInclude(s => s.User)
        .Include(c => c.ClassSessions).AsSplitQuery().FirstOrDefaultAsync(c => c.ClassId == classId, ct);

    // Locks live for the surrounding transaction, serializing closing and payment actions.
    public async Task LockClassAsync(Guid classId, CancellationToken ct)
    {
        if (context.Database.IsNpgsql())
            await context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"Classes\" WHERE \"ClassId\" = {classId} FOR UPDATE", ct);
    }

    public async Task<TuitionInvoice?> GetInvoiceAsync(Guid invoiceId, bool forUpdate, CancellationToken ct)
    {
        if (forUpdate && context.Database.IsNpgsql())
            await context.Database.ExecuteSqlInterpolatedAsync($"SELECT 1 FROM \"TuitionInvoices\" WHERE \"InvoiceId\" = {invoiceId} FOR UPDATE", ct);
        return await context.TuitionInvoices.Include(i => i.Class).ThenInclude(c => c.Teacher)
            .Include(i => i.Student).ThenInclude(s => s.User).Include(i => i.TuitionPayments).Include(i => i.Sessions)
            .FirstOrDefaultAsync(i => i.InvoiceId == invoiceId, ct);
    }

    public async Task<IReadOnlyList<TuitionInvoice>> ListAsync(Guid userId, Guid? classId, CancellationToken ct) =>
        await context.TuitionInvoices.AsNoTracking().Include(i => i.Class).Include(i => i.Student).ThenInclude(s => s.User)
            .Include(i => i.TuitionPayments).Include(i => i.Sessions)
            .Where(i => (!classId.HasValue || i.ClassId == classId.Value) &&
                (i.Class.Teacher.UserId == userId || (i.Student.UserId == userId &&
                    i.Class.ClassStudents.Any(s => s.StudentId == i.StudentId && (s.Status == "Active" || s.Status == "Left" || s.Status == "Removed")))))
            .OrderByDescending(i => i.PeriodStart).ThenBy(i => i.Student.User.FullName)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<TuitionInvoice>> GetClassInvoicesAsync(Guid classId, CancellationToken ct) =>
        await context.TuitionInvoices.Include(i => i.Sessions).Where(i => i.ClassId == classId).ToListAsync(ct);

    public Task RemoveDraftInvoicesAsync(IEnumerable<TuitionInvoice> invoices, CancellationToken ct)
    {
        context.TuitionInvoices.RemoveRange(invoices);
        return Task.CompletedTask;
    }

    public async Task<IReadOnlyList<Guid>> GetBillingClassIdsAsync(CancellationToken ct) =>
        await context.Classes.Where(c => c.FeeType == "PerSession")
            .OrderBy(c => c.ClassId).Select(c => c.ClassId).ToListAsync(ct);

    public async Task AddDateChangeAsync(TuitionDateChange change, CancellationToken ct) =>
        await context.Set<TuitionDateChange>().AddAsync(change, ct);

    public async Task<IReadOnlyList<TuitionDateChange>> GetDateChangesAsync(Guid classId, CancellationToken ct) =>
        await context.Set<TuitionDateChange>().AsNoTracking()
            .Where(c => c.ClassId == classId)
            .OrderByDescending(c => c.ChangedAt)
            .ToListAsync(ct);

    public Task AddInvoicesAsync(IEnumerable<TuitionInvoice> invoices, CancellationToken ct) => context.TuitionInvoices.AddRangeAsync(invoices, ct);
    public async Task AddPaymentAsync(TuitionPayment payment, CancellationToken ct) => await context.TuitionPayments.AddAsync(payment, ct);
}
