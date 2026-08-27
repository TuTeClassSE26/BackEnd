using System.Reflection;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using TuteClass.Application.Services.Ai;
using TuteClass.Application.Services.Analytics;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Auth;
using TuteClass.Application.Services.Classes;
using TuteClass.Application.Services.Communication;
using TuteClass.Application.Services.ExamImports;
using TuteClass.Application.Services.Health;
using TuteClass.Application.Services.Materials;
using TuteClass.Application.Services.QuestionBank;
using TuteClass.Application.Services.Schedules;
using TuteClass.Application.Services.StudentExams;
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
        services.AddScoped<IScheduleService, ScheduleService>();
        services.AddScoped<ISubjectService, SubjectService>();
        services.AddScoped<ITuitionService, TuitionService>();
        services.AddScoped<IMaterialService, MaterialService>();
        services.AddScoped<IAssignmentService, AssignmentService>();
        services.AddScoped<IQuestionBankService, QuestionBankService>();
        services.AddScoped<IAnalyticsService, AnalyticsService>();
        services.AddScoped<ICommunicationService, CommunicationService>();
        services.AddScoped<IAiOrchestrationService, AiOrchestrationService>();
        services.AddScoped<IExamImportFileValidator, ExamImportFileValidator>();
        services.AddScoped<IExamImportService, ExamImportService>();
        services.AddScoped<IExamImportEventService, ExamImportEventService>();
        services.AddScoped<IExamImportReviewService, ExamImportReviewService>();
        services.AddScoped<IExamPublishService, ExamPublishService>();
        services.AddScoped<IGradingService, GradingService>();
        services.AddScoped<IStudentExamService, StudentExamService>();

        return services;
    }
}
