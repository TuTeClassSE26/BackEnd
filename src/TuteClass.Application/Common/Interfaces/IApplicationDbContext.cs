using Microsoft.EntityFrameworkCore;
using TuteClass.Domain.Entities;

namespace TuteClass.Application.Common.Interfaces;

public interface IApplicationDbContext
{
    DbSet<Role> Roles { get; }
    DbSet<User> Users { get; }
    DbSet<RefreshToken> RefreshTokens { get; }
    DbSet<TeacherProfile> TeacherProfiles { get; }
    DbSet<StudentProfile> StudentProfiles { get; }
    DbSet<Subject> Subjects { get; }
    DbSet<TeacherSubject> TeacherSubjects { get; }
    DbSet<SubjectRequest> SubjectRequests { get; }
    DbSet<ClassEntity> Classes { get; }
    DbSet<ClassStudent> ClassStudents { get; }
    DbSet<ClassInvitation> ClassInvitations { get; }
    DbSet<SchedulePattern> SchedulePatterns { get; }
    DbSet<ClassSession> ClassSessions { get; }
    DbSet<Lesson> Lessons { get; }
    DbSet<Attendance> Attendances { get; }
    DbSet<TuitionInvoice> TuitionInvoices { get; }
    DbSet<TuitionPayment> TuitionPayments { get; }
    DbSet<LearningMaterial> LearningMaterials { get; }
    DbSet<Assignment> Assignments { get; }
    DbSet<AssignmentAttachment> AssignmentAttachments { get; }
    DbSet<AssignmentQuestion> AssignmentQuestions { get; }
    DbSet<AssignmentQuestionOption> AssignmentQuestionOptions { get; }
    DbSet<AssignmentSubmission> AssignmentSubmissions { get; }
    DbSet<AssignmentAttempt> AssignmentAttempts { get; }
    DbSet<StudentAnswer> StudentAnswers { get; }
    DbSet<Grade> Grades { get; }
    DbSet<QuestionBankItem> QuestionBankItems { get; }
    DbSet<QuestionBankAttachment> QuestionBankAttachments { get; }
    DbSet<QuestionBankQuestion> QuestionBankQuestions { get; }
    DbSet<QuestionBankQuestionOption> QuestionBankQuestionOptions { get; }
    DbSet<Topic> Topics { get; }
    DbSet<QuestionTopic> QuestionTopics { get; }
    DbSet<StudentTopicPerformance> StudentTopicPerformances { get; }
    DbSet<StudentRiskAlert> StudentRiskAlerts { get; }
    DbSet<Comment> Comments { get; }
    DbSet<Notification> Notifications { get; }
    DbSet<NotificationTemplate> NotificationTemplates { get; }
    DbSet<AIRequest> AIRequests { get; }
    DbSet<AIUsageLimit> AIUsageLimits { get; }
    DbSet<ActivityLog> ActivityLogs { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
