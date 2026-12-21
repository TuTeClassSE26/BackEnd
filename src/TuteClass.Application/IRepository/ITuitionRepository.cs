using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Tuition;

namespace TuteClass.Application.IRepository;

/// <summary>
/// Persistence port for Tuition. Add query/command methods here — do not create a duplicate repository interface.
/// </summary>
public interface ITuitionRepository
{
    Task<ClassEntity?> GetClassAsync(Guid classId, CancellationToken ct);
    Task LockClassAsync(Guid classId, CancellationToken ct);
    Task<IReadOnlyList<Guid>> GetAccessibleClassIdsAsync(Guid userId, Guid? classId, CancellationToken ct);
    Task<TuitionInvoice?> GetInvoiceAsync(Guid invoiceId, bool forUpdate, CancellationToken ct);
    Task<IReadOnlyList<TuitionInvoice>> ListAsync(Guid userId, Guid? classId, CancellationToken ct);
    Task<IReadOnlyList<TuitionInvoice>> GetClassInvoicesAsync(Guid classId, CancellationToken ct);
    Task AddInvoicesAsync(IEnumerable<TuitionInvoice> invoices, CancellationToken ct);
    Task AddPaymentAsync(TuitionPayment payment, CancellationToken ct);
    Task RemoveDraftInvoicesAsync(IEnumerable<TuitionInvoice> invoices, CancellationToken ct);
    Task<IReadOnlyList<Guid>> GetBillingClassIdsAsync(CancellationToken ct);
    Task AddDateChangeAsync(TuitionDateChange change, CancellationToken ct);
    Task<IReadOnlyList<TuitionDateChange>> GetDateChangesAsync(Guid classId, CancellationToken ct);
}
