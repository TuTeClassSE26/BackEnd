using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TuteClass.Domain.Entities.Subscriptions;

namespace TuteClass.Infrastructure.Persistence.Seeders;

/// <summary>
/// Điều phối migrate (optional) + versioned seed. Không chứa data demo.
/// </summary>
public sealed class DbSeeder(
    ApplicationDbContext db,
    IEnumerable<IDataSeeder> seeders,
    IOptions<DatabaseOptions> options,
    ILogger<DbSeeder> logger)
{
    public static async Task InitializeAsync(
        IServiceProvider services,
        CancellationToken cancellationToken = default)
    {
        using var scope = services.CreateScope();
        var seeder = scope.ServiceProvider.GetRequiredService<DbSeeder>();
        await seeder.RunAsync(cancellationToken);
    }

    public async Task RunAsync(CancellationToken cancellationToken = default)
    {
        var settings = options.Value;

        if (settings.ApplyMigrationsOnStartup)
        {
            logger.LogInformation("Applying EF migrations...");
            await db.Database.MigrateAsync(cancellationToken);
        }

        if (!settings.SeedOnStartup)
        {
            logger.LogInformation("SeedOnStartup is disabled. Skipping seed.");
            return;
        }

        var history = await db.SeedHistories
            .AsNoTracking()
            .SingleOrDefaultAsync(h => h.Id == 1, cancellationToken);

        if (history is not null && history.Version == SeedConstants.CurrentVersion)
        {
            logger.LogInformation(
                "Seed version {Version} already applied. Running targeted seed repairs only.",
                history.Version);
            await RunTargetedSeedRepairsAsync(cancellationToken);
            return;
        }

        if (history is not null && history.Version != SeedConstants.CurrentVersion)
        {
            if (!settings.AllowReseed)
            {
                logger.LogWarning(
                    "Seed version mismatch (db={DbVersion}, code={CodeVersion}) but AllowReseed=false. Running targeted seed repairs only (no wipe).",
                    history.Version,
                    SeedConstants.CurrentVersion);
                await RunTargetedSeedRepairsAsync(cancellationToken);
                await UpsertSeedHistoryAsync(cancellationToken);
                return;
            }

            // Incremental reseed: re-run idempotent seeders without wiping seed-owned rows.
            // Avoids deleting teacher/student demo progress when only seed metadata (e.g. SessionId) changed.
            logger.LogWarning(
                "Seed version mismatch (db={DbVersion}, code={CodeVersion}). AllowReseed=true — applying incremental seeders without wipe.",
                history.Version,
                SeedConstants.CurrentVersion);
        }
        else
        {
            logger.LogInformation(
                "No seed history found. Seeding version {Version}...",
                SeedConstants.CurrentVersion);
        }

        foreach (var seeder in seeders.OrderBy(s => s.Order))
        {
            logger.LogInformation("Running {Seeder} (Order={Order})...", seeder.GetType().Name, seeder.Order);
            await seeder.SeedAsync(db, cancellationToken);
        }

        await UpsertSeedHistoryAsync(cancellationToken);
        logger.LogInformation("Database seed completed. Version={Version}", SeedConstants.CurrentVersion);
    }

    /// <summary>
    /// Idempotent repairs for fixed seed IDs only (e.g. SessionId on published demo exam).
    /// Does not upload AI artifacts or wipe tables — safe on every startup when version already applied.
    /// </summary>
    private async Task RunTargetedSeedRepairsAsync(CancellationToken cancellationToken)
    {
        foreach (var seeder in seeders.OfType<ServicePlanSeeder>())
            await seeder.SeedAsync(db, cancellationToken);
        foreach (var seeder in seeders.OfType<TeacherSubscriptionSeeder>())
            await seeder.SeedAsync(db, cancellationToken);
        foreach (var seeder in seeders.Where(s =>
                     s is UserSeeder
                         or TeacherTwoSeeder
                         or CurriculumSeeder
                         or ClassSeeder
                         or AssignmentSeeder
                         or StudentAssessmentDemoSeeder
                         or StudentAssessmentTaxonomySeeder
                         or LearningBankSeeder).OrderBy(s => s.Order))
        {
            logger.LogInformation("Running targeted repair via {Seeder}...", seeder.GetType().Name);
            await seeder.SeedAsync(db, cancellationToken);
        }
    }

    private async Task WipeSeedOwnedDataAsync(CancellationToken cancellationToken)
    {
        // Include: seed classes, classes created by seed teacher via API, and any leftover
        // classes still referencing seed Subjects (blocks Subjects wipe).
        var classIds = await db.Classes
            .IgnoreQueryFilters()
            .Where(c =>
                c.TeacherId == SeedConstants.TeacherProfileId ||
                SeedConstants.SeedClassIds.Contains(c.ClassId) ||
                SeedConstants.SeedSubjectIds.Contains(c.SubjectId))
            .Select(c => c.ClassId)
            .ToListAsync(cancellationToken);

        // Hard-delete in reverse FK order (Classes children are mostly Restrict).
        await db.ClassTodos
            .Where(t => SeedConstants.SeedClassTodoIds.Contains(t.ClassTodoId)
                        || classIds.Contains(t.ClassId))
            .ExecuteDeleteAsync(cancellationToken);

        await db.ClassNotes
            .Where(n => SeedConstants.SeedClassNoteIds.Contains(n.ClassNoteId)
                        || classIds.Contains(n.ClassId))
            .ExecuteDeleteAsync(cancellationToken);

        await db.ClassInvitations
            .IgnoreQueryFilters()
            .Where(i => classIds.Contains(i.ClassId))
            .ExecuteDeleteAsync(cancellationToken);

        await db.StudentRiskAlerts
            .IgnoreQueryFilters()
            .Where(a => classIds.Contains(a.ClassId))
            .ExecuteDeleteAsync(cancellationToken);

        await db.TuitionPayments
            .IgnoreQueryFilters()
            .Where(p => db.TuitionInvoices
                .IgnoreQueryFilters()
                .Where(i => classIds.Contains(i.ClassId))
                .Select(i => i.InvoiceId)
                .Contains(p.InvoiceId))
            .ExecuteDeleteAsync(cancellationToken);

        await db.TuitionInvoices
            .IgnoreQueryFilters()
            .Where(i => classIds.Contains(i.ClassId))
            .ExecuteDeleteAsync(cancellationToken);

        await db.LearningMaterials
            .IgnoreQueryFilters()
            .Where(m => m.ClassId.HasValue && classIds.Contains(m.ClassId.Value))
            .ExecuteDeleteAsync(cancellationToken);

        await WipeExamImportAndAssignmentGraphAsync(classIds, cancellationToken);

        var chatConversationIds = await db.ChatConversations
            .IgnoreQueryFilters()
            .Where(c => classIds.Contains(c.ClassId))
            .Select(c => c.ConversationId)
            .ToListAsync(cancellationToken);

        if (chatConversationIds.Count > 0)
        {
            await db.ChatOutbox
                .Where(item => chatConversationIds.Contains(item.ConversationId))
                .ExecuteDeleteAsync(cancellationToken);

            await db.ChatMessagePins
                .IgnoreQueryFilters()
                .Where(pin => chatConversationIds.Contains(pin.ConversationId))
                .ExecuteDeleteAsync(cancellationToken);

            await db.ChatReactions
                .IgnoreQueryFilters()
                .Where(reaction => chatConversationIds.Contains(reaction.Message.ConversationId))
                .ExecuteDeleteAsync(cancellationToken);

            await db.ChatMessageMentions
                .IgnoreQueryFilters()
                .Where(mention => chatConversationIds.Contains(mention.Message.ConversationId))
                .ExecuteDeleteAsync(cancellationToken);

            await db.ChatMessageUserStates
                .IgnoreQueryFilters()
                .Where(state => chatConversationIds.Contains(state.Message.ConversationId))
                .ExecuteDeleteAsync(cancellationToken);

            await db.ChatAttachments
                .IgnoreQueryFilters()
                .Where(a => chatConversationIds.Contains(a.ConversationId))
                .ExecuteDeleteAsync(cancellationToken);

            await db.ChatMessages
                .IgnoreQueryFilters()
                .Where(m => chatConversationIds.Contains(m.ConversationId))
                .ExecuteDeleteAsync(cancellationToken);

            await db.ChatReadStates
                .IgnoreQueryFilters()
                .Where(s => chatConversationIds.Contains(s.ConversationId))
                .ExecuteDeleteAsync(cancellationToken);

            await db.ChatMembershipPeriods
                .IgnoreQueryFilters()
                .Where(p => chatConversationIds.Contains(p.ConversationId))
                .ExecuteDeleteAsync(cancellationToken);

            await db.ChatConversations
                .IgnoreQueryFilters()
                .Where(c => chatConversationIds.Contains(c.ConversationId))
                .ExecuteDeleteAsync(cancellationToken);
        }

        await db.Attendances
            .IgnoreQueryFilters()
            .Where(a => db.Lessons
                .IgnoreQueryFilters()
                .Where(l => db.ClassSessions
                    .IgnoreQueryFilters()
                    .Where(s => classIds.Contains(s.ClassId))
                    .Select(s => s.SessionId)
                    .Contains(l.SessionId))
                .Select(l => l.LessonId)
                .Contains(a.LessonId))
            .ExecuteDeleteAsync(cancellationToken);

        await db.Lessons
            .IgnoreQueryFilters()
            .Where(l => db.ClassSessions
                .IgnoreQueryFilters()
                .Where(s => classIds.Contains(s.ClassId))
                .Select(s => s.SessionId)
                .Contains(l.SessionId))
            .ExecuteDeleteAsync(cancellationToken);

        await db.ClassSessions
            .IgnoreQueryFilters()
            .Where(s => classIds.Contains(s.ClassId))
            .ExecuteDeleteAsync(cancellationToken);

        await db.SchedulePatterns
            .IgnoreQueryFilters()
            .Where(p => classIds.Contains(p.ClassId))
            .ExecuteDeleteAsync(cancellationToken);

        await db.ClassSettings
            .Where(s => classIds.Contains(s.ClassId))
            .ExecuteDeleteAsync(cancellationToken);

        await db.ClassStudents
            .IgnoreQueryFilters()
            .Where(cs =>
                classIds.Contains(cs.ClassId) ||
                cs.StudentId == SeedConstants.Student1ProfileId ||
                cs.StudentId == SeedConstants.Student2ProfileId ||
                cs.StudentId == SeedConstants.Student3ProfileId)
            .ExecuteDeleteAsync(cancellationToken);

        await db.Classes
            .IgnoreQueryFilters()
            .Where(c => classIds.Contains(c.ClassId))
            .ExecuteDeleteAsync(cancellationToken);

        await db.TeacherSubjects
            .IgnoreQueryFilters()
            .Where(ts => ts.TeacherId == SeedConstants.TeacherProfileId
                         || SeedConstants.SeedSubjectIds.Contains(ts.SubjectId))
            .ExecuteDeleteAsync(cancellationToken);

        await db.SubjectRequests
            .IgnoreQueryFilters()
            .Where(s => s.RequestedByTeacherId == SeedConstants.TeacherProfileId
                        || (s.ReviewedByAdminId != null
                            && SeedConstants.SeedUserIds.Contains(s.ReviewedByAdminId.Value))
                        || (s.ApprovedSubjectId != null
                            && SeedConstants.SeedSubjectIds.Contains(s.ApprovedSubjectId.Value)))
            .ExecuteDeleteAsync(cancellationToken);

        await db.StudentProfiles
            .IgnoreQueryFilters()
            .Where(s => SeedConstants.SeedUserIds.Contains(s.UserId)
                        || s.StudentId == SeedConstants.Student1ProfileId
                        || s.StudentId == SeedConstants.Student2ProfileId
                        || s.StudentId == SeedConstants.Student3ProfileId)
            .ExecuteDeleteAsync(cancellationToken);

        var subscriptionOrderIds = await db.Set<SubscriptionOrder>()
            .IgnoreQueryFilters()
            .Where(o => o.TeacherId == SeedConstants.TeacherProfileId
                        || o.SubscriptionOrderId == SeedConstants.SeedTeacherMonthlyOrderId)
            .Select(o => o.SubscriptionOrderId)
            .ToListAsync(cancellationToken);

        await db.Set<TeacherSubscription>()
            .IgnoreQueryFilters()
            .Where(s => s.TeacherId == SeedConstants.TeacherProfileId
                        || s.TeacherSubscriptionId == SeedConstants.SeedTeacherMonthlySubscriptionId
                        || subscriptionOrderIds.Contains(s.SubscriptionOrderId))
            .ExecuteDeleteAsync(cancellationToken);

        if (subscriptionOrderIds.Count > 0)
        {
            await db.Set<SubscriptionPayment>()
                .IgnoreQueryFilters()
                .Where(p => subscriptionOrderIds.Contains(p.SubscriptionOrderId))
                .ExecuteDeleteAsync(cancellationToken);

            await db.Set<SubscriptionOrder>()
                .IgnoreQueryFilters()
                .Where(o => subscriptionOrderIds.Contains(o.SubscriptionOrderId))
                .ExecuteDeleteAsync(cancellationToken);
        }

        await db.TeacherProfiles
            .IgnoreQueryFilters()
            .Where(t => t.TeacherId == SeedConstants.TeacherProfileId
                        || t.UserId == SeedConstants.TeacherUserId)
            .ExecuteDeleteAsync(cancellationToken);

        // User-owned rows (Restrict FKs) before deleting seed Users.
        await db.RefreshTokens
            .IgnoreQueryFilters()
            .Where(r => SeedConstants.SeedUserIds.Contains(r.UserId))
            .ExecuteDeleteAsync(cancellationToken);

        await db.UserTokens
            .IgnoreQueryFilters()
            .Where(t => SeedConstants.SeedUserIds.Contains(t.UserId))
            .ExecuteDeleteAsync(cancellationToken);

        await db.Notifications
            .IgnoreQueryFilters()
            .Where(n => SeedConstants.SeedUserIds.Contains(n.UserId))
            .ExecuteDeleteAsync(cancellationToken);

        await db.AIRequests
            .IgnoreQueryFilters()
            .Where(a => SeedConstants.SeedUserIds.Contains(a.UserId))
            .ExecuteDeleteAsync(cancellationToken);

        await db.AIUsageLimits
            .IgnoreQueryFilters()
            .Where(l => SeedConstants.SeedUserIds.Contains(l.UserId))
            .ExecuteDeleteAsync(cancellationToken);

        await db.Comments
            .IgnoreQueryFilters()
            .Where(c => SeedConstants.SeedUserIds.Contains(c.UserId))
            .ExecuteDeleteAsync(cancellationToken);

        await db.ActivityLogs
            .IgnoreQueryFilters()
            .Where(a => a.UserId != null && SeedConstants.SeedUserIds.Contains(a.UserId.Value))
            .ExecuteDeleteAsync(cancellationToken);

        await db.ClassInvitations
            .IgnoreQueryFilters()
            .Where(i => SeedConstants.SeedUserIds.Contains(i.CreatedByUserId))
            .ExecuteDeleteAsync(cancellationToken);

        await db.LearningMaterials
            .IgnoreQueryFilters()
            .Where(m => SeedConstants.SeedUserIds.Contains(m.UploadedByUserId))
            .ExecuteDeleteAsync(cancellationToken);

        await db.Users
            .IgnoreQueryFilters()
            .Where(u => SeedConstants.SeedUserIds.Contains(u.UserId)
                        || SeedConstants.SeedEmails.Contains(u.Email))
            .ExecuteDeleteAsync(cancellationToken);

        // Subject dependents before wiping seed Subjects.
        var topicIds = await db.Topics
            .IgnoreQueryFilters()
            .Where(t => SeedConstants.SeedSubjectIds.Contains(t.SubjectId))
            .Select(t => t.TopicId)
            .ToListAsync(cancellationToken);

        if (topicIds.Count > 0)
        {
            await db.QuestionTopics
                .IgnoreQueryFilters()
                .Where(qt => topicIds.Contains(qt.TopicId))
                .ExecuteDeleteAsync(cancellationToken);

            await db.StudentTopicPerformances
                .IgnoreQueryFilters()
                .Where(p => topicIds.Contains(p.TopicId))
                .ExecuteDeleteAsync(cancellationToken);

            await db.Topics
                .IgnoreQueryFilters()
                .Where(t => topicIds.Contains(t.TopicId))
                .ExecuteDeleteAsync(cancellationToken);
        }

        var bankItemIds = await db.QuestionBankItems
            .IgnoreQueryFilters()
            .Where(q => q.TeacherId == SeedConstants.TeacherProfileId
                        || (q.SubjectId != null
                            && SeedConstants.SeedSubjectIds.Contains(q.SubjectId.Value)))
            .Select(q => q.BankItemId)
            .ToListAsync(cancellationToken);

        if (bankItemIds.Count > 0)
        {
            var bankQuestionIds = await db.QuestionBankQuestions
                .IgnoreQueryFilters()
                .Where(q => bankItemIds.Contains(q.BankItemId))
                .Select(q => q.BankQuestionId)
                .ToListAsync(cancellationToken);

            if (bankQuestionIds.Count > 0)
            {
                await db.QuestionBankQuestionOptions
                    .IgnoreQueryFilters()
                    .Where(o => bankQuestionIds.Contains(o.BankQuestionId))
                    .ExecuteDeleteAsync(cancellationToken);
            }

            await db.QuestionBankQuestions
                .IgnoreQueryFilters()
                .Where(q => bankItemIds.Contains(q.BankItemId))
                .ExecuteDeleteAsync(cancellationToken);

            await db.QuestionBankAttachments
                .IgnoreQueryFilters()
                .Where(a => bankItemIds.Contains(a.BankItemId))
                .ExecuteDeleteAsync(cancellationToken);

            // Clear optional SourceBankItemId on remaining assignments.
            await db.Assignments
                .IgnoreQueryFilters()
                .Where(a => a.SourceBankItemId != null && bankItemIds.Contains(a.SourceBankItemId.Value))
                .ExecuteUpdateAsync(
                    s => s.SetProperty(a => a.SourceBankItemId, (Guid?)null),
                    cancellationToken);

            await db.QuestionBankItems
                .IgnoreQueryFilters()
                .Where(q => bankItemIds.Contains(q.BankItemId))
                .ExecuteDeleteAsync(cancellationToken);
        }

        await db.CurriculumNodes
            .IgnoreQueryFilters()
            .ExecuteDeleteAsync(cancellationToken);

        await db.TextbookSeries
            .ExecuteDeleteAsync(cancellationToken);

        await db.Subjects
            .IgnoreQueryFilters()
            .Where(s => SeedConstants.SeedSubjectIds.Contains(s.SubjectId))
            .ExecuteDeleteAsync(cancellationToken);

        await db.SeedHistories
            .Where(h => h.Id == 1)
            .ExecuteDeleteAsync(cancellationToken);

        logger.LogInformation(
            "Wipe of seed-owned data completed. WipedClassCount={WipedClassCount}",
            classIds.Count);
    }

    private async Task WipeExamImportAndAssignmentGraphAsync(
        List<Guid> classIds,
        CancellationToken cancellationToken)
    {
        var sessionIds = await db.ClassSessions
            .IgnoreQueryFilters()
            .Where(s => classIds.Contains(s.ClassId)
                        || SeedConstants.SeedScheduleTestSessionIds.Contains(s.SessionId))
            .Select(s => s.SessionId)
            .ToListAsync(cancellationToken);

        var assignmentIds = await db.Assignments
            .IgnoreQueryFilters()
            .Where(a => classIds.Contains(a.ClassId)
                        || SeedConstants.SeedAssignmentIds.Contains(a.AssignmentId))
            .Select(a => a.AssignmentId)
            .ToListAsync(cancellationToken);

        var jobIds = await db.ExamImportJobs
            .IgnoreQueryFilters()
            .Where(j =>
                j.TeacherId == SeedConstants.TeacherProfileId ||
                SeedConstants.SeedExamImportJobIds.Contains(j.JobId) ||
                sessionIds.Contains(j.SessionId) ||
                (j.AssignmentId != null && assignmentIds.Contains(j.AssignmentId.Value)))
            .Select(j => j.JobId)
            .ToListAsync(cancellationToken);

        if (jobIds.Count > 0)
        {
            var jobIdStrings = jobIds.Select(id => id.ToString()).ToList();

            await db.ExamImportQuestionCorrections
                .IgnoreQueryFilters()
                .Where(c => jobIds.Contains(c.JobId))
                .ExecuteDeleteAsync(cancellationToken);

            await db.ProcessedEvents
                .Where(e => jobIds.Contains(e.JobId))
                .ExecuteDeleteAsync(cancellationToken);

            await db.OutboxMessages
                .Where(m => jobIdStrings.Contains(m.AggregateId))
                .ExecuteDeleteAsync(cancellationToken);

            await db.ExamImportJobs
                .IgnoreQueryFilters()
                .Where(j => jobIds.Contains(j.JobId))
                .ExecuteDeleteAsync(cancellationToken);
        }

        if (assignmentIds.Count == 0)
        {
            return;
        }

        await db.Comments
            .IgnoreQueryFilters()
            .Where(c => c.AssignmentId != null && assignmentIds.Contains(c.AssignmentId.Value))
            .ExecuteDeleteAsync(cancellationToken);

        var attemptIds = await db.AssignmentAttempts
            .IgnoreQueryFilters()
            .Where(at => assignmentIds.Contains(at.AssignmentId))
            .Select(at => at.AttemptId)
            .ToListAsync(cancellationToken);

        if (attemptIds.Count > 0)
        {
            await db.StudentAnswers
                .IgnoreQueryFilters()
                .Where(sa => attemptIds.Contains(sa.AttemptId))
                .ExecuteDeleteAsync(cancellationToken);

            await db.AssignmentAttempts
                .IgnoreQueryFilters()
                .Where(at => attemptIds.Contains(at.AttemptId))
                .ExecuteDeleteAsync(cancellationToken);
        }

        var questionIds = await db.AssignmentQuestions
            .IgnoreQueryFilters()
            .Where(q => assignmentIds.Contains(q.AssignmentId))
            .Select(q => q.QuestionId)
            .ToListAsync(cancellationToken);

        if (questionIds.Count > 0)
        {
            await db.QuestionTopics
                .IgnoreQueryFilters()
                .Where(qt => questionIds.Contains(qt.QuestionId))
                .ExecuteDeleteAsync(cancellationToken);

            await db.AssignmentQuestionOptions
                .IgnoreQueryFilters()
                .Where(o => questionIds.Contains(o.QuestionId))
                .ExecuteDeleteAsync(cancellationToken);

            await db.AssignmentQuestions
                .IgnoreQueryFilters()
                .Where(q => assignmentIds.Contains(q.AssignmentId))
                .ExecuteDeleteAsync(cancellationToken);
        }

        await db.AssignmentAttachments
            .IgnoreQueryFilters()
            .Where(a => assignmentIds.Contains(a.AssignmentId))
            .ExecuteDeleteAsync(cancellationToken);

        var submissionIds = await db.AssignmentSubmissions
            .IgnoreQueryFilters()
            .Where(s => assignmentIds.Contains(s.AssignmentId))
            .Select(s => s.SubmissionId)
            .ToListAsync(cancellationToken);

        if (submissionIds.Count > 0)
        {
            await db.Grades
                .IgnoreQueryFilters()
                .Where(g => submissionIds.Contains(g.SubmissionId))
                .ExecuteDeleteAsync(cancellationToken);

            await db.AssignmentSubmissions
                .IgnoreQueryFilters()
                .Where(s => submissionIds.Contains(s.SubmissionId))
                .ExecuteDeleteAsync(cancellationToken);
        }

        await db.Assignments
            .IgnoreQueryFilters()
            .Where(a => assignmentIds.Contains(a.AssignmentId))
            .ExecuteDeleteAsync(cancellationToken);
    }

    private async Task UpsertSeedHistoryAsync(CancellationToken cancellationToken)
    {
        var history = await db.SeedHistories
            .SingleOrDefaultAsync(h => h.Id == 1, cancellationToken);

        if (history is null)
        {
            db.SeedHistories.Add(new SeedHistory
            {
                Id = 1,
                Version = SeedConstants.CurrentVersion,
                AppliedAtUtc = DateTime.UtcNow
            });
        }
        else
        {
            history.Version = SeedConstants.CurrentVersion;
            history.AppliedAtUtc = DateTime.UtcNow;
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
