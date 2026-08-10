using TuteClass.Application.IRepository;
using TuteClass.Infrastructure.Persistence;

namespace TuteClass.Infrastructure.Repositories;

/// <summary>
/// EF implementation for IQuestionBankRepository. Put Include/query logic only here.
/// </summary>
public sealed class QuestionBankRepository(ApplicationDbContext context) : IQuestionBankRepository
{
    // Keep context for upcoming queries.
    private readonly ApplicationDbContext _context = context;
}
