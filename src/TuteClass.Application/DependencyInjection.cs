using System.Reflection;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Services.Admin;
using TuteClass.Application.Services.Ai;
using TuteClass.Application.Services.Analytics;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Validators;
using TuteClass.Application.Services.Auth;
using TuteClass.Application.Services.Classes;
using TuteClass.Application.Services.Communication;
using TuteClass.Application.Services.Curriculum;
using TuteClass.Application.Services.Health;
using TuteClass.Application.Services.Materials;
using TuteClass.Application.Services.Notifications.Dispatch;
using TuteClass.Application.Services.Notifications.Inbox;
using TuteClass.Application.Services.Notifications.Outbox;
using TuteClass.Application.Services.QuestionBank;
using TuteClass.Application.Services.Schedules;
using TuteClass.Application.Services.Subjects;
using TuteClass.Application.Services.Tuition;
using TuteClass.Application.Services.Users;

namespace TuteClass.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddApplication(this IServiceCollection services)
    {
        var assembly = Assembly.GetExecutingAssembly();

        services.AddValidatorsFromAssembly(assembly);

        services.AddScoped<IUserProfileService, UserProfileService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IHealthService, HealthService>();

        // Module skeletons — extend these types; do not register duplicates.
        services.AddScoped<IClassService, ClassService>();
        services.AddScoped<TuteClass.Application.Services.ClassTerms.IClassTermService, TuteClass.Application.Services.ClassTerms.ClassTermService>();
        services.AddScoped<IScheduleService, ScheduleService>();
        services.AddScoped<ISubjectService, SubjectService>();
        services.AddScoped<IAdminService, AdminService>();
        services.AddScoped<TuteClass.Application.Services.AiCredits.IAiCreditService, TuteClass.Application.Services.AiCredits.AiCreditService>();
        services.AddScoped<ICurriculumCatalog, CurriculumCatalogService>();
        services.AddScoped<ITuitionService, TuitionService>();
        services.AddScoped<IMaterialService, MaterialService>();
        services.AddScoped<IStemVisualService, StemVisualService>();
        services.AddScoped<AssignmentService>();
        services.AddScoped<IAssignmentService>(sp => sp.GetRequiredService<AssignmentService>());
        services.AddScoped<IQuestionBankService, QuestionBankService>();
        services.AddScoped<IAnalyticsService, AnalyticsService>();
        services.AddScoped<IStudentAssessmentService, StudentAssessmentService>();
        services.AddScoped<TuteClass.Application.Services.LearningPaths.ILearningPathService, TuteClass.Application.Services.LearningPaths.LearningPathService>();
        services.AddScoped<TuteClass.Application.Services.LearningPaths.ILearningKnowledgeCardService, TuteClass.Application.Services.LearningPaths.LearningKnowledgeCardService>();
        services.AddScoped<AssessmentDataNormalizer>();
        services.AddScoped<StudentAnalyticsCalculator>();
        services.AddScoped<StudentAssessmentProcessor>();
        services.AddScoped<AiInputProjector>();
        services.AddScoped<IAssessmentRawDataLoader, AssessmentRawDataLoader>();
        services.AddScoped<StudentAssessmentServiceV2>();
        services.AddScoped<IStudentAssessmentInsightCache, StudentAssessmentInsightCacheService>();
        services.AddScoped<StudentInsightMonthlyRefreshService>();
        services.AddScoped<ICommunicationService, CommunicationService>();
        services.AddScoped<INotificationService, NotificationService>();
        services.AddScoped<INotificationOutboxWriter, NotificationOutboxWriter>();
        services.AddScoped<INotificationDispatchService, NotificationDispatchService>();
        services.AddScoped<IAiOrchestrationService, AiOrchestrationService>();
        services.AddScoped<IExamImportFileValidator, ExamImportFileValidator>();
        services.AddScoped<IGradingService, GradingService>();
        services.AddScoped<IEssayGradingEventService, EssayGradingEventService>();
        services.AddScoped<TuteClass.Application.Services.EssayGrading.IEssayGradingService, TuteClass.Application.Services.EssayGrading.EssayGradingService>();
        services.AddScoped<Services.Subscriptions.ISubscriptionService, Services.Subscriptions.SubscriptionService>();
        services.AddScoped<Services.Subscriptions.ISubscriptionPaymentService, Services.Subscriptions.SubscriptionPaymentService>();

        return services;
    }
}


