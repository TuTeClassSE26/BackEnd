using FluentValidation;
using TuteClass.Application.Common.Validation;
using TuteClass.Application.Services.Assignments.Validators;
using TuteClass.Application.Services.Assignments.Models;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Application.Services.Curriculum;
using TuteClass.Domain.Entities.Assignments;

namespace TuteClass.Application.Services.Assignments;

/// <summary>
/// Service implementation for Assignments use cases.
/// </summary>
public sealed partial class AssignmentService(
    ICurrentUser currentUser,
    IUserRepository userRepository,
    IClassRepository classRepository,
    IAssignmentRepository assignmentRepository,
    IScheduleRepository scheduleRepository,
    IExamImportJobRepository examImportJobRepository,
    ISubjectRepository subjectRepository,
    IOutboxRepository outboxRepository,
    IExamImportFileValidator fileValidator,
    IGradingService gradingService,
    IEssayGradingAiClient essayGradingAiClient,
    IUnitOfWork unitOfWork,
    IObjectStorageService objectStorageService,
    IOptions<ObjectStorageOptions> storageOptions,
    ILogger<AssignmentService> logger,
    INotificationOutboxWriter notificationOutboxWriter,
    TuteClass.Application.Services.Subscriptions.ISubscriptionService subscriptionService,
    IProcessedEventRepository processedEventRepository,
    IValidator<UploadExamImportInput>? uploadExamImportInputValidator = null,
    IValidator<UpdateExamImportQuestionInput>? updateExamImportQuestionInputValidator = null,
    IValidator<UpdateExamImportQuestionScoresInput>? updateExamImportQuestionScoresInputValidator = null,
    IValidator<RequestExamImportQuestionAiEditInput>? requestExamImportQuestionAiEditInputValidator = null,
    IValidator<PublishExamInput>? publishExamInputValidator = null,
    IValidator<SaveTeacherAttemptGradesInput>? saveTeacherAttemptGradesInputValidator = null,
    IValidator<ConfirmGradeAnswerInput>? confirmGradeAnswerInputValidator = null,
    IValidator<SaveAttemptAnnotationsInput>? saveAttemptAnnotationsInputValidator = null,
    IValidator<SaveStudentAnswerInput>? saveStudentAnswerInputValidator = null,
    IValidator<ReportViolationInput>? reportViolationInputValidator = null,
    IValidator<ExamImportFigureUploadInput>? examImportFigureUploadInputValidator = null,
    ICurriculumCatalog? curriculumCatalog = null,
    IStemVisualService? stemVisualService = null,
    IQuestionTagger? questionTagger = null,
    TuteClass.Application.Services.AiCredits.IAiCreditService? aiCreditService = null) : IAssignmentService
{
    public async Task<IReadOnlyList<TeacherAssignmentListItemDto>> GetTeacherAssignmentsByClassAsync(
        Guid classId,
        CancellationToken cancellationToken = default)
    {
        if (classId == Guid.Empty)
        {
            throw new BadRequestException("classId không hợp lệ.");
        }

        var teacher = await TeacherAuthorizationHelper.RequireTeacherAsync(
            currentUser,
            userRepository,
            logger,
            cancellationToken);

        var classEntity = await classRepository.GetByIdAsync(classId, cancellationToken)
            ?? throw new NotFoundException("Class", classId);

        if (classEntity.TeacherId != teacher.TeacherId)
        {
            logger.LogWarning(
                "Teacher {TeacherId} attempted to list assignments for class {ClassId} owned by teacher {OwnerTeacherId}",
                teacher.TeacherId,
                classId,
                classEntity.TeacherId);
            throw new ForbiddenException("Bạn chỉ có thể xem bài tập của lớp do mình quản lý.");
        }

        var queryResult = await assignmentRepository.GetTeacherAssignmentsByClassAsync(classId, cancellationToken);

        return queryResult.Assignments
            .Select(assignment => MapTeacherAssignmentListItem(
                assignment,
                queryResult.TotalStudentCount,
                queryResult.AttemptStatsByAssignmentId,
                queryResult.ImportJobIdByAssignmentId))
            .ToList();
    }

    private static TeacherAssignmentListItemDto MapTeacherAssignmentListItem(
        Assignment assignment,
        int totalStudentCount,
        IReadOnlyDictionary<Guid, TeacherAssignmentAttemptStats> attemptStatsByAssignmentId,
        IReadOnlyDictionary<Guid, Guid> importJobIdByAssignmentId)
    {
        attemptStatsByAssignmentId.TryGetValue(
            assignment.AssignmentId,
            out var attemptStats);

        var submittedCount = attemptStats?.SubmittedCount ?? 0;
        var needsGradingCount = attemptStats?.NeedsGradingCount ?? 0;
        Guid? importJobId = importJobIdByAssignmentId.TryGetValue(assignment.AssignmentId, out var linkedJobId)
            ? linkedJobId
            : null;

        TeacherAssignmentSessionDto? session = null;
        if (assignment.Session is not null)
        {
            TeacherAssignmentSessionLessonDto? sessionLesson = null;
            if (assignment.Session.Lesson is not null)
            {
                sessionLesson = new TeacherAssignmentSessionLessonDto(
                    assignment.Session.Lesson.LessonId,
                    LessonNumber: null,
                    string.IsNullOrWhiteSpace(assignment.Session.Lesson.Title)
                        ? null
                        : assignment.Session.Lesson.Title);
            }

            session = new TeacherAssignmentSessionDto(
                assignment.Session.SessionId,
                assignment.Session.StartDateTime,
                assignment.Session.EndDateTime,
                assignment.Session.Status,
                sessionLesson);
        }

        return new TeacherAssignmentListItemDto(
            AssignmentId: assignment.AssignmentId,
            ClassId: assignment.ClassId,
            SessionId: assignment.SessionId,
            LessonId: assignment.LessonId,
            Title: assignment.Title,
            AssignmentType: assignment.AssignmentType,
            IsExam: assignment.IsExam,
            Description: assignment.Description,
            Deadline: assignment.Deadline,
            DurationMinutes: assignment.DurationMinutes,
            AllowLateSubmission: assignment.AllowLateSubmission,
            Status: assignment.Status,
            SubmittedCount: submittedCount,
            TotalStudentCount: totalStudentCount,
            NeedsGradingCount: needsGradingCount,
            Session: session,
            ImportJobId: importJobId);
    }
}
