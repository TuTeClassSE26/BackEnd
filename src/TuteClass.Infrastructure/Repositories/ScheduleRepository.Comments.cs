using Microsoft.EntityFrameworkCore;
using TuteClass.Domain.Entities.Communication;

namespace TuteClass.Infrastructure.Repositories;

public sealed partial class ScheduleRepository
{
    public Task<List<Comment>> GetLessonCommentsAsync(
        Guid lessonId,
        CancellationToken cancellationToken = default)
        => _context.Comments
            .AsNoTracking()
            .Include(comment => comment.User)
            .Where(comment => comment.LessonId == lessonId && !comment.IsDeleted)
            .OrderBy(comment => comment.CreatedAt)
            .ToListAsync(cancellationToken);

    public Task<Comment?> GetLessonCommentAsync(
        Guid lessonId,
        Guid commentId,
        CancellationToken cancellationToken = default)
        => _context.Comments
            .Include(comment => comment.User)
            .FirstOrDefaultAsync(
                comment => comment.CommentId == commentId && comment.LessonId == lessonId && !comment.IsDeleted,
                cancellationToken);

    public Task<List<Comment>> GetCommentRepliesAsync(
        Guid parentCommentId,
        CancellationToken cancellationToken = default)
        => _context.Comments
            .Where(comment => comment.ParentCommentId == parentCommentId && !comment.IsDeleted)
            .ToListAsync(cancellationToken);

    public void AddComment(Comment comment) => _context.Comments.Add(comment);
}
