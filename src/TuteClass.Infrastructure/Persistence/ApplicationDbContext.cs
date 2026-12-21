using System.Linq.Expressions;
using System.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Domain.Common;
using TuteClass.Domain.Entities;
using TuteClass.Domain.Entities.Ai;
using TuteClass.Infrastructure.Persistence.Seeders;

namespace TuteClass.Infrastructure.Persistence;

public class ApplicationDbContext : DbContext, IUnitOfWork
{
    private const string UsersEmailUniqueConstraint = "UX_Users_Email";
    private const string ClassesTeacherNormalizedNameUniqueConstraint =
        "UX_Classes_TeacherId_NormalizedClassName";
    private const string ProcessedEventsPrimaryKey = "PK_ProcessedEvents";
    private const string ActiveAttemptUniqueConstraint =
        "UX_AssignmentAttempts_Active_AssignmentId_StudentId";
    private const string StudentAnswerUniqueConstraint =
        "UX_StudentAnswers_AttemptId_QuestionId";
    private const string ImportCorrectionUniqueConstraint =
        "IX_ExamImportQuestionCorrections_JobId_QuestionId";
    private const string PublishedAssignmentUniqueConstraint =
        "UX_ExamImportJobs_AssignmentId";
    private const string ChatMessageClientIdUniqueConstraint =
        "UX_ChatMessages_ConversationId_SenderUserId_ClientMessageId";
    private const string ChatMessageSequenceUniqueConstraint =
        "UX_ChatMessages_ConversationId_Sequence";
    private const string ChatClassConversationUniqueConstraint =
        "UX_ChatConversations_Class_ClassId";
    private const string ChatDirectConversationUniqueConstraint =
        "UX_ChatConversations_Direct_Pair";
    private const string ChatOpenMembershipUniqueConstraint =
        "UX_ChatMembershipPeriods_Open";
    private const string ChatReactionUniqueConstraint =
        "UX_ChatReactions_MessageId_UserId";
    private const string ChatMentionUniqueConstraint =
        "UX_ChatMessageMentions_MessageId_MentionedUserId";
    private const string ChatUserStateUniqueConstraint =
        "UX_ChatMessageUserStates_MessageId_UserId";
    private const string ChatPinSlotUniqueConstraint =
        "UX_ChatMessagePins_ConversationId_Slot";
    private const string ChatPinMessageUniqueConstraint =
        "UX_ChatMessagePins_ConversationId_MessageId";
    private const string ChatUserPreferencesUniqueConstraint =
        "UX_ChatUserPreferences_UserId";

    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
    }

    public DbSet<Role> Roles => Set<Role>();
    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<UserToken> UserTokens => Set<UserToken>();
    public DbSet<TeacherProfile> TeacherProfiles => Set<TeacherProfile>();
    public DbSet<StudentProfile> StudentProfiles => Set<StudentProfile>();
    public DbSet<Subject> Subjects => Set<Subject>();
    public DbSet<TeacherSubject> TeacherSubjects => Set<TeacherSubject>();
    public DbSet<SubjectRequest> SubjectRequests => Set<SubjectRequest>();
    public DbSet<ClassEntity> Classes => Set<ClassEntity>();
    public DbSet<ClassSettings> ClassSettings => Set<ClassSettings>();
    public DbSet<ClassTerm> ClassTerms => Set<ClassTerm>();
    public DbSet<ClassStudent> ClassStudents => Set<ClassStudent>();
    public DbSet<ClassInvitation> ClassInvitations => Set<ClassInvitation>();
    public DbSet<ClassNote> ClassNotes => Set<ClassNote>();
    public DbSet<StudentClassNote> StudentClassNotes => Set<StudentClassNote>();
    public DbSet<ClassTodo> ClassTodos => Set<ClassTodo>();
    public DbSet<SchedulePattern> SchedulePatterns => Set<SchedulePattern>();
    public DbSet<ClassSession> ClassSessions => Set<ClassSession>();
    public DbSet<Lesson> Lessons => Set<Lesson>();
    public DbSet<Attendance> Attendances => Set<Attendance>();
    public DbSet<TuitionInvoice> TuitionInvoices => Set<TuitionInvoice>();
    public DbSet<TuitionPayment> TuitionPayments => Set<TuitionPayment>();
    public DbSet<LearningMaterial> LearningMaterials => Set<LearningMaterial>();
    public DbSet<Assignment> Assignments => Set<Assignment>();
    public DbSet<AssignmentFolder> AssignmentFolders => Set<AssignmentFolder>();
    public DbSet<AssignmentAttachment> AssignmentAttachments => Set<AssignmentAttachment>();
    public DbSet<AssignmentQuestion> AssignmentQuestions => Set<AssignmentQuestion>();
    public DbSet<AssignmentQuestionOption> AssignmentQuestionOptions => Set<AssignmentQuestionOption>();
    public DbSet<AssignmentSubmission> AssignmentSubmissions => Set<AssignmentSubmission>();
    public DbSet<AssignmentAttempt> AssignmentAttempts => Set<AssignmentAttempt>();
    public DbSet<StudentAnswer> StudentAnswers => Set<StudentAnswer>();
    public DbSet<StudentAnswerAttachment> StudentAnswerAttachments => Set<StudentAnswerAttachment>();
    public DbSet<AttemptAnswerAnnotation> AttemptAnswerAnnotations => Set<AttemptAnswerAnnotation>();
    public DbSet<Grade> Grades => Set<Grade>();
    public DbSet<QuestionBankItem> QuestionBankItems => Set<QuestionBankItem>();
    public DbSet<QuestionBankAttachment> QuestionBankAttachments => Set<QuestionBankAttachment>();
    public DbSet<QuestionBankQuestion> QuestionBankQuestions => Set<QuestionBankQuestion>();
    public DbSet<QuestionBankQuestionOption> QuestionBankQuestionOptions => Set<QuestionBankQuestionOption>();
    public DbSet<Topic> Topics => Set<Topic>();
    public DbSet<TextbookSeries> TextbookSeries => Set<TextbookSeries>();
    public DbSet<CurriculumNode> CurriculumNodes => Set<CurriculumNode>();
    public DbSet<QuestionTopic> QuestionTopics => Set<QuestionTopic>();
    public DbSet<StudentTopicPerformance> StudentTopicPerformances => Set<StudentTopicPerformance>();
    public DbSet<StudentAssessmentComment> StudentAssessmentComments => Set<StudentAssessmentComment>();
    public DbSet<StudentAssessmentInsightCache> StudentAssessmentInsightCaches => Set<StudentAssessmentInsightCache>();
    public DbSet<StudentRiskAlert> StudentRiskAlerts => Set<StudentRiskAlert>();
    public DbSet<LearningPath> LearningPaths => Set<LearningPath>();
    public DbSet<LearningPathStage> LearningPathStages => Set<LearningPathStage>();
    public DbSet<LearningPathSession> LearningPathSessions => Set<LearningPathSession>();
    public DbSet<LearningPathActivity> LearningPathActivities => Set<LearningPathActivity>();
    public DbSet<LearningPathTemplate> LearningPathTemplates => Set<LearningPathTemplate>();
    public DbSet<LearningFlashcardReview> LearningFlashcardReviews => Set<LearningFlashcardReview>();
    public DbSet<LearningKnowledgeCard> LearningKnowledgeCards => Set<LearningKnowledgeCard>();
    public DbSet<LearningSharedQuestion> LearningSharedQuestions => Set<LearningSharedQuestion>();
    public DbSet<LearningSharedQuestionOption> LearningSharedQuestionOptions => Set<LearningSharedQuestionOption>();
    public DbSet<Comment> Comments => Set<Comment>();
    public DbSet<ChatConversation> ChatConversations => Set<ChatConversation>();
    public DbSet<ChatMembershipPeriod> ChatMembershipPeriods => Set<ChatMembershipPeriod>();
    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();
    public DbSet<ChatAttachment> ChatAttachments => Set<ChatAttachment>();
    public DbSet<ChatReadState> ChatReadStates => Set<ChatReadState>();
    public DbSet<ChatOutbox> ChatOutbox => Set<ChatOutbox>();
    public DbSet<ChatReaction> ChatReactions => Set<ChatReaction>();
    public DbSet<ChatMessageMention> ChatMessageMentions => Set<ChatMessageMention>();
    public DbSet<ChatMessageUserState> ChatMessageUserStates => Set<ChatMessageUserState>();
    public DbSet<ChatMessagePin> ChatMessagePins => Set<ChatMessagePin>();
    public DbSet<ChatMessageLink> ChatMessageLinks => Set<ChatMessageLink>();
    public DbSet<ChatUserPreferences> ChatUserPreferences => Set<ChatUserPreferences>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<NotificationOutbox> NotificationOutbox => Set<NotificationOutbox>();
    public DbSet<NotificationTemplate> NotificationTemplates => Set<NotificationTemplate>();
    public DbSet<AIRequest> AIRequests => Set<AIRequest>();
    public DbSet<AIUsageLimit> AIUsageLimits => Set<AIUsageLimit>();
    public DbSet<KnowledgeChunk> KnowledgeChunks => Set<KnowledgeChunk>();
    public DbSet<KnowledgeChunkEmbedding> KnowledgeChunkEmbeddings => Set<KnowledgeChunkEmbedding>();
    public DbSet<ActivityLog> ActivityLogs => Set<ActivityLog>();
    public DbSet<ExamImportJob> ExamImportJobs => Set<ExamImportJob>();
    public DbSet<ExamImportQuestionCorrection> ExamImportQuestionCorrections => Set<ExamImportQuestionCorrection>();
    public DbSet<ExamImportQuestionAiEdit> ExamImportQuestionAiEdits => Set<ExamImportQuestionAiEdit>();
    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();
    public DbSet<ProcessedEvent> ProcessedEvents => Set<ProcessedEvent>();
    public DbSet<SeedHistory> SeedHistories => Set<SeedHistory>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        if (Database.IsNpgsql())
        {
            modelBuilder.HasPostgresExtension("vector");
        }

        modelBuilder.HasSequence<long>("SubscriptionOrderCodes").StartsAt(1000000000).HasMax(9007199254740991);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly);

        if (!Database.IsNpgsql())
        {
            // InMemory provider doesn't support Npgsql Vector type mapping
            modelBuilder.Entity<KnowledgeChunkEmbedding>().Ignore(x => x.Embedding);
        }

        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            if (typeof(SoftDeletableEntity).IsAssignableFrom(entityType.ClrType))
            {
                var parameter = Expression.Parameter(entityType.ClrType, "e");
                var isDeletedProperty = Expression.Property(parameter, nameof(SoftDeletableEntity.IsDeleted));
                var filter = Expression.Lambda(
                    Expression.Not(isDeletedProperty),
                    parameter);

                modelBuilder.Entity(entityType.ClrType).HasQueryFilter(filter);
            }
        }

        // Match filters on required principals, including hard-delete dependent entities.
        modelBuilder.Entity<AIRequest>().HasQueryFilter(e => !e.User.IsDeleted);
        modelBuilder.Entity<ClassNote>().HasQueryFilter(e => !e.Class.IsDeleted);
        modelBuilder.Entity<ClassTodo>().HasQueryFilter(e => !e.Class.IsDeleted);
        modelBuilder.Entity<ClassSettings>().HasQueryFilter(e => !e.Class.IsDeleted);
        modelBuilder.Entity<ChatOutbox>().HasQueryFilter(e => !e.Conversation.IsDeleted);

        base.OnModelCreating(modelBuilder);
    }

    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        RefreshConcurrencyTokens();

        try
        {
            return await base.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException exception)
        {
            throw new TransactionConflictException(
                "The record changed while this operation was in progress.",
                exception);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            { ConstraintName: "CK_Session_AttendanceLocked" })
        {
            throw new ConflictException("Buổi học đã có điểm danh, không thể thay đổi lịch.", "Attendance.ScheduleLocked");
        }
        catch (DbUpdateException exception) when (
            HasUniqueConstraint(exception, "UX_AssignmentFolders_RootName") ||
            HasUniqueConstraint(exception, "UX_AssignmentFolders_ChildName"))
        {
            throw new ConflictException("A folder with this name already exists at this location.", "FOLDER_NAME_CONFLICT");
        }
        catch (DbUpdateException exception) when (IsUsersEmailUniqueViolation(exception))
        {
            throw new ConflictException("An account with this email address already exists.");
        }
        catch (DbUpdateException exception) when (IsClassNameUniqueViolation(exception))
        {
            throw new ConflictException(
                "You already have a class with this name.",
                "Class.DuplicateName");
        }
        catch (DbUpdateException exception) when (IsProcessedEventDuplicate(exception))
        {
            throw new DuplicateProcessedEventException();
        }
        catch (DbUpdateException exception) when (HasUniqueConstraint(exception, ActiveAttemptUniqueConstraint))
        {
            throw new ConflictException(
                "An active attempt already exists for this exam.",
                "ATTEMPT_ALREADY_EXISTS");
        }
        catch (DbUpdateException exception) when (HasUniqueConstraint(exception, StudentAnswerUniqueConstraint))
        {
            throw new ConflictException(
                "The answer was saved concurrently.",
                "ANSWER_WRITE_CONFLICT");
        }
        catch (DbUpdateException exception) when (HasUniqueConstraint(exception, ImportCorrectionUniqueConstraint))
        {
            throw new ConflictException(
                "The question correction was created concurrently.",
                "IMPORT_CORRECTION_CONFLICT");
        }
        catch (DbUpdateException exception) when (HasUniqueConstraint(exception, PublishedAssignmentUniqueConstraint))
        {
            throw new ConflictException(
                "The import job has already been published.",
                "IMPORT_ALREADY_PUBLISHED");
        }
        catch (DbUpdateException exception) when (HasUniqueConstraint(exception, ChatMessageClientIdUniqueConstraint))
        {
            throw new ConflictException(
                "A message with this client id already exists.",
                "Chat.DuplicateClientMessage");
        }
        catch (DbUpdateException exception) when (HasUniqueConstraint(exception, ChatMessageSequenceUniqueConstraint))
        {
            throw new ConflictException(
                "The chat sequence was updated concurrently.",
                "Chat.SequenceConflict");
        }
        catch (DbUpdateException exception) when (HasUniqueConstraint(exception, ChatClassConversationUniqueConstraint)
            || HasUniqueConstraint(exception, ChatDirectConversationUniqueConstraint))
        {
            throw new ConflictException(
                "The chat conversation already exists.",
                "Chat.DuplicateConversation");
        }
        catch (DbUpdateException exception) when (HasUniqueConstraint(exception, ChatOpenMembershipUniqueConstraint))
        {
            throw new ConflictException(
                "An open chat membership already exists.",
                "Chat.DuplicateMembership");
        }
        catch (DbUpdateException exception) when (HasUniqueConstraint(exception, ChatReactionUniqueConstraint))
        {
            throw new ConflictException(
                "A reaction for this message already exists.",
                "Chat.DuplicateReaction");
        }
        catch (DbUpdateException exception) when (HasUniqueConstraint(exception, ChatMentionUniqueConstraint))
        {
            throw new ConflictException(
                "This user is already mentioned.",
                "Chat.DuplicateMention");
        }
        catch (DbUpdateException exception) when (HasUniqueConstraint(exception, ChatUserStateUniqueConstraint))
        {
            throw new ConflictException(
                "This message is already hidden.",
                "Chat.DuplicateUserState");
        }
        catch (DbUpdateException exception) when (HasUniqueConstraint(exception, ChatPinSlotUniqueConstraint))
        {
            throw new ConflictException(
                "Chỉ được ghim tối đa 3 tin nhắn. Hãy bỏ ghim một tin trước.",
                "Chat.PinLimitReached");
        }
        catch (DbUpdateException exception) when (HasUniqueConstraint(exception, ChatPinMessageUniqueConstraint))
        {
            throw new ConflictException(
                "This message is already pinned.",
                "Chat.DuplicatePin");
        }
        catch (DbUpdateException exception) when (HasUniqueConstraint(exception, ChatUserPreferencesUniqueConstraint))
        {
            throw new ConflictException(
                "Chat preferences already exist.",
                "Chat.DuplicateUserPreferences");
        }
    }

    public async Task<IApplicationTransaction> BeginTransactionAsync(CancellationToken cancellationToken = default)
    {
        if (!Database.IsRelational())
        {
            return new InMemoryTransactionAdapter();
        }

        var transaction = await Database.BeginTransactionAsync(cancellationToken);
        return new EfTransactionAdapter(transaction);
    }

    public void ClearTrackedChanges() => ChangeTracker.Clear();

    public async Task ExecuteInLockingTransactionAsync(
        Func<CancellationToken, Task> operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);

        if (Database.CurrentTransaction is not null || !Database.IsRelational())
        {
            await operation(cancellationToken);
            return;
        }

        await using var transaction = await Database.BeginTransactionAsync(
            IsolationLevel.ReadCommitted,
            cancellationToken);
        await operation(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    private void RefreshConcurrencyTokens()
    {
        foreach (var entry in ChangeTracker.Entries<Assignment>().Where(e => e.State == EntityState.Modified))
            entry.Property(e => e.ConcurrencyToken).CurrentValue = Guid.NewGuid();
        foreach (var entry in ChangeTracker.Entries<AssignmentFolder>().Where(e => e.State == EntityState.Modified))
            entry.Property(e => e.ConcurrencyToken).CurrentValue = Guid.NewGuid();
        foreach (var entry in ChangeTracker.Entries<ExamImportJob>()
                     .Where(entry => entry.State == EntityState.Modified))
        {
            entry.Property(job => job.ConcurrencyToken).CurrentValue = Guid.NewGuid();
        }

        foreach (var entry in ChangeTracker.Entries<OutboxMessage>()
                     .Where(entry => entry.State == EntityState.Modified))
        {
            entry.Property(message => message.ConcurrencyToken).CurrentValue = Guid.NewGuid();
        }

        foreach (var entry in ChangeTracker.Entries<AssignmentAttempt>()
                     .Where(entry => entry.State == EntityState.Modified))
        {
            entry.Property(attempt => attempt.ConcurrencyToken).CurrentValue = Guid.NewGuid();
        }
    }

    public async Task ExecuteInTransactionAsync(
        Func<CancellationToken, Task> operation,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);

        if (Database.CurrentTransaction is not null ||
            string.Equals(
                Database.ProviderName,
                "Microsoft.EntityFrameworkCore.InMemory",
                StringComparison.Ordinal))
        {
            await operation(cancellationToken);
            return;
        }

        await using var transaction = await Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);

        try
        {
            await operation(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (Exception exception) when (IsSerializationFailure(exception))
        {
            await transaction.RollbackAsync(cancellationToken);
            throw new TransactionConflictException(
                "Dữ liệu vừa được cập nhật bởi thao tác khác. Vui lòng tải lại và kiểm tra trạng thái.",
                exception);
        }
        catch
        {
            await transaction.RollbackAsync(cancellationToken);
            throw;
        }
    }

    private static bool IsUsersEmailUniqueViolation(DbUpdateException exception)
        => exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: UsersEmailUniqueConstraint
        };

    private static bool IsClassNameUniqueViolation(DbUpdateException exception)
        => exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: ClassesTeacherNormalizedNameUniqueConstraint
        };

    private static bool IsProcessedEventDuplicate(DbUpdateException exception)
        => exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: ProcessedEventsPrimaryKey
        };

    private static bool HasUniqueConstraint(DbUpdateException exception, string constraintName)
        => exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: var actualConstraintName
        } && string.Equals(actualConstraintName, constraintName, StringComparison.Ordinal);

    private static bool IsSerializationFailure(Exception? exception)
    {
        // Npgsql's execution strategy can wrap DbUpdateException in InvalidOperationException.
        for (var current = exception; current is not null; current = current.InnerException)
            if (current is PostgresException { SqlState: PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected })
                return true;
        return false;
    }

    private sealed class EfTransactionAdapter(Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transaction) : IApplicationTransaction
    {
        public Task CommitAsync(CancellationToken cancellationToken = default) => transaction.CommitAsync(cancellationToken);
        public Task RollbackAsync(CancellationToken cancellationToken = default) => transaction.RollbackAsync(cancellationToken);
        public ValueTask DisposeAsync() => transaction.DisposeAsync();
    }

    private sealed class InMemoryTransactionAdapter : IApplicationTransaction
    {
        public Task CommitAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task RollbackAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
