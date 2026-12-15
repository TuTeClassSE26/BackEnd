using System.Security.Cryptography;
using System.Text;
using FluentValidation;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.Validation;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Analytics;
using TuteClass.Application.Services.Classes.Models;
using TuteClass.Application.Services.Communication;
using TuteClass.Application.Services.Notifications.Outbox;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Classes;

/// <summary>
/// Service implementation for Classes use cases.
/// </summary>
public sealed class ClassService(
    IClassRepository classRepository,
    ISubjectRepository subjectRepository,
    IUserRepository userRepository,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IFileStorage fileStorage,
    IValidator<CreateClassInput> createClassInputValidator,
    IValidator<UploadClassImageInput> uploadClassImageInputValidator,
    IValidator<GenerateClassInvitationInput> generateInvitationValidator,
    IValidator<UpdateClassInvitationInput> updateInvitationValidator,
    IValidator<JoinClassInput> joinClassInputValidator,
    IValidator<CreateClassNoteInput> createClassNoteInputValidator,
    IValidator<UpdateClassNoteInput> updateClassNoteInputValidator,
    IValidator<CreateClassTodoInput> createClassTodoInputValidator,
    IValidator<UpdateClassTodoInput> updateClassTodoInputValidator,
    IValidator<UpdateClassSettingsInput> updateClassSettingsInputValidator,
    IValidator<ChangeStudentClassInput> changeStudentClassInputValidator,
    ISecureTokenGenerator tokenGenerator,
    IAuthLinkBuilder authLinkBuilder,
    IDateTime dateTime,
    ILogger<ClassService> logger,
    INotificationOutboxWriter notificationOutboxWriter,
    ICommunicationService communicationService,
    TuteClass.Application.Services.Tuition.ITuitionService? tuitionService = null,
    IStudentAssessmentService? studentAssessmentService = null) : IClassService
{
    private const long MaxClassImageSizeBytes = 5 * 1024 * 1024; // 5 MB
    private const string DuplicateClassNameCode = "Class.DuplicateName";
    private const int DefaultStudentPageSize = 20;
    private const int MaxStudentPageSize = 100;

    public async Task<CreateClassOptionsDto> GetCreateClassOptionsAsync(
        CancellationToken cancellationToken = default)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
        {
            throw new UnauthorizedException();
        }

        var userId = currentUser.UserId.Value;
        var teacherProfile = await userRepository.GetTeacherProfileByUserIdAsync(userId, cancellationToken);
        if (teacherProfile is null)
        {
            var user = await userRepository.GetByIdWithProfilesAsync(
                userId,
                asNoTracking: true,
                cancellationToken);

            if (user is null)
            {
                throw new NotFoundException("TeacherProfile", userId);
            }

            if (user.Role?.RoleName != RoleNames.Teacher)
            {
                throw new ForbiddenException(
                    "Only teachers are authorized to retrieve class creation options.");
            }

            throw new NotFoundException("TeacherProfile", userId);
        }

        var subjects = await subjectRepository.GetAllActiveAsync(cancellationToken);
        var subjectOptions = subjects
            .Select(subject => new SubjectOptionDto(subject.SubjectId, subject.SubjectName))
            .ToList();
        var gradeLevelOptions = ClassGradeLevels.CreateClassOptions
            .Select(level => new GradeLevelOptionDto(
                level.ToContractValue(),
                level.ToCreateOptionLabel()))
            .ToList();

        logger.LogInformation(
            "Create class options retrieved for teacher {TeacherId}; " +
            "SubjectCount={SubjectCount}, GradeLevelCount={GradeLevelCount}",
            teacherProfile.TeacherId,
            subjectOptions.Count,
            gradeLevelOptions.Count);

        return new CreateClassOptionsDto(subjectOptions, gradeLevelOptions);
    }

    public async Task<IReadOnlyList<TeacherClassMineDto>> GetMyClassesAsync(
        string? status = null,
        CancellationToken cancellationToken = default)
    {
        string? validatedStatus = null;
        if (status is not null)
        {
            var activeStr = ClassStatus.Active.ToString();
            var completedStr = ClassStatus.Completed.ToString();

            if (string.Equals(status, activeStr, StringComparison.Ordinal))
            {
                validatedStatus = activeStr;
            }
            else if (string.Equals(status, completedStr, StringComparison.Ordinal))
            {
                validatedStatus = completedStr;
            }
            else
            {
                throw new BadRequestException("Status filter must be Active or Completed.", "ClassStatus.Invalid");
            }
        }

        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
        {
            throw new UnauthorizedException();
        }

        var userId = currentUser.UserId.Value;
        var teacherProfile = await userRepository.GetTeacherProfileByUserIdAsync(userId, cancellationToken);
        if (teacherProfile is null)
        {
            var user = await userRepository.GetByIdWithProfilesAsync(
                userId,
                asNoTracking: true,
                cancellationToken);

            if (user is null)
            {
                throw new NotFoundException("TeacherProfile", userId);
            }

            if (user.Role?.RoleName != RoleNames.Teacher)
            {
                throw new ForbiddenException("Only teachers are authorized to view their classes.");
            }

            throw new NotFoundException("TeacherProfile", userId);
        }

        var classes = await classRepository.GetOwnedClassesWithStudentCountsAsync(
            teacherProfile.TeacherId,
            validatedStatus,
            cancellationToken);

        logger.LogInformation(
            "Teacher classes retrieved; RequestedByUserId={RequestedByUserId}, TeacherId={TeacherId}, StatusFilter={StatusFilter}, ClassCount={ClassCount}",
            userId,
            teacherProfile.TeacherId,
            validatedStatus ?? "All",
            classes.Count);

        return classes;
    }

    public async Task<CreateClassResultDto> CreateClassAsync(
        CreateClassInput input,
        CancellationToken cancellationToken = default)
    {
        await createClassInputValidator.ValidateAndThrowAppAsync(input, cancellationToken);

        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
        {
            throw new UnauthorizedException();
        }

        var userId = currentUser.UserId.Value;

        var teacherProfile = await userRepository.GetTeacherProfileByUserIdAsync(userId, cancellationToken);
        if (teacherProfile is null)
        {
            var user = await userRepository.GetByIdWithProfilesAsync(userId, asNoTracking: true, cancellationToken);
            if (user is null)
            {
                throw new NotFoundException("TeacherProfile", userId);
            }

            if (user.Role?.RoleName != RoleNames.Teacher)
            {
                throw new ForbiddenException("Only teachers are authorized to create classes.");
            }

            throw new NotFoundException("TeacherProfile", userId);
        }

        var subject = await subjectRepository.GetByIdAsync(input.SubjectId, cancellationToken)
            ?? throw new NotFoundException("Subject", input.SubjectId);

        var trimmedClassName = input.ClassName.Trim();
        var normalizedClassName = ClassNameNormalizer.Normalize(trimmedClassName);
        var classNameFingerprint = GetClassNameFingerprint(normalizedClassName);
        ClassGradeLevels.TryParse(input.GradeLevel.Trim(), out var parsedGradeLevel);

        var duplicateClassName = await classRepository.ExistsByTeacherAndNormalizedNameAsync(
            teacherProfile.TeacherId,
            normalizedClassName,
            cancellationToken);
        if (duplicateClassName)
        {
            logger.LogWarning(
                "Class creation rejected because the teacher already has an active class with the same name; " +
                "RequestedByUserId={RequestedByUserId}, TeacherId={TeacherId}, SubjectId={SubjectId}, " +
                "GradeLevel={GradeLevel}, ClassNameLength={ClassNameLength}, " +
                "ClassNameFingerprint={ClassNameFingerprint}, Outcome={Outcome}",
                userId,
                teacherProfile.TeacherId,
                input.SubjectId,
                parsedGradeLevel.ToStorageValue(),
                trimmedClassName.Length,
                classNameFingerprint,
                DuplicateClassNameCode);

            throw new ConflictException(
                "You already have a class with this name.",
                DuplicateClassNameCode);
        }

        var settingsInput = input.Settings ?? new ClassSettingsInput();

        var classEntity = new ClassEntity
        {
            ClassId = Guid.NewGuid(),
            TeacherId = teacherProfile.TeacherId,
            SubjectId = subject.SubjectId,
            ClassName = trimmedClassName,
            NormalizedClassName = normalizedClassName,
            ImageUrl = string.IsNullOrWhiteSpace(input.ImageUrl) ? null : input.ImageUrl.Trim(),
            GradeLevel = parsedGradeLevel.ToStorageValue(),
            Description = string.IsNullOrWhiteSpace(input.Description) ? null : input.Description.Trim(),
            FeeType = ClassFeeType.Free.ToString(),
            FeeAmount = 0m,
            Status = ClassStatus.Active.ToString(),
            ClassSettings = new ClassSettings
            {
                RequireStudentApproval = settingsInput.RequireStudentApproval,
                AllowStudentLeave = settingsInput.AllowStudentLeave,
                AllowFeedActivity = settingsInput.AllowFeedActivity,
                SessionDurationMinutes = settingsInput.SessionDurationMinutes,
                TuitionCycleMonths = settingsInput.TuitionCycleMonths,
                TuitionStartMonth = settingsInput.TuitionStartMonth,
                TuitionStartDate = settingsInput.TuitionStartDate,
                TuitionEndDate = settingsInput.TuitionEndDate,
                TuitionPerSessionPricing = false,
                TuitionEffectiveFrom = null,
                TuitionCycleSessions = settingsInput.TuitionCycleSessions
            }
        };

        try
        {
            await classRepository.AddAsync(classEntity, cancellationToken);
            await unitOfWork.SaveChangesAsync(cancellationToken);
        }
        catch (ConflictException exception) when (exception.Code == DuplicateClassNameCode)
        {
            logger.LogWarning(
                "Class creation rejected by the database uniqueness constraint; " +
                "RequestedByUserId={RequestedByUserId}, TeacherId={TeacherId}, SubjectId={SubjectId}, " +
                "GradeLevel={GradeLevel}, ClassNameLength={ClassNameLength}, " +
                "ClassNameFingerprint={ClassNameFingerprint}, Outcome={Outcome}",
                userId,
                teacherProfile.TeacherId,
                classEntity.SubjectId,
                classEntity.GradeLevel,
                trimmedClassName.Length,
                classNameFingerprint,
                exception.Code);
            throw;
        }

        logger.LogInformation(
            "Class creation completed for {ClassId} by teacher {TeacherId}; " +
            "RequestedByUserId={RequestedByUserId}, SubjectId={SubjectId}, GradeLevel={GradeLevel}, " +
            "ClassNameLength={ClassNameLength}, ClassNameFingerprint={ClassNameFingerprint}, HasImage={HasImage}, " +
            "RequireStudentApproval={RequireStudentApproval}, AllowStudentLeave={AllowStudentLeave}, " +
            "AllowFeedActivity={AllowFeedActivity}, " +
            "SessionDurationMinutes={SessionDurationMinutes}",
            classEntity.ClassId,
            teacherProfile.TeacherId,
            userId,
            classEntity.SubjectId,
            classEntity.GradeLevel,
            trimmedClassName.Length,
            classNameFingerprint,
            classEntity.ImageUrl is not null,
            classEntity.ClassSettings.RequireStudentApproval,
            classEntity.ClassSettings.AllowStudentLeave,
            classEntity.ClassSettings.AllowFeedActivity,
            classEntity.ClassSettings.SessionDurationMinutes);

        var settings = classEntity.ClassSettings!;

        return new CreateClassResultDto(
            classEntity.ClassId,
            classEntity.ClassName,
            classEntity.ImageUrl,
            new SubjectSummaryDto(subject.SubjectId, subject.SubjectName),
            classEntity.GradeLevel,
            classEntity.Description,
            classEntity.Status,
            new ClassSettingsDto(
                settings.RequireStudentApproval,
                settings.AllowStudentLeave,
                settings.AllowFeedActivity,
                settings.SessionDurationMinutes, settings.TuitionCycleMonths, settings.TuitionStartMonth, settings.TuitionCycleSessions, settings.TuitionPerSessionPricing,
                settings.TuitionStartDate, settings.TuitionEndDate, settings.TuitionEffectiveFrom),
            classEntity.CreatedAt);
    }

    public async Task<UploadClassImageResultDto> UploadClassImageAsync(
        UploadClassImageInput input,
        CancellationToken cancellationToken = default)
    {
        await uploadClassImageInputValidator.ValidateAndThrowAppAsync(input, cancellationToken);

        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
        {
            throw new UnauthorizedException();
        }

        var userId = currentUser.UserId.Value;

        var teacherProfile = await userRepository.GetTeacherProfileByUserIdAsync(userId, cancellationToken);
        if (teacherProfile is null)
        {
            var user = await userRepository.GetByIdWithProfilesAsync(userId, asNoTracking: true, cancellationToken);
            if (user is null)
            {
                throw new NotFoundException("TeacherProfile", userId);
            }

            if (user.Role?.RoleName != RoleNames.Teacher)
            {
                throw new ForbiddenException("Only teachers are authorized to upload class images.");
            }

            throw new NotFoundException("TeacherProfile", userId);
        }

        if (input.Content.CanSeek && input.Content.Length > MaxClassImageSizeBytes)
        {
            throw new BadRequestException(
                "Class image file size must be 5 MB or smaller.",
                "ClassImage.TooLarge");
        }

        await using var verifiedContent = await BufferAndValidateImageAsync(input, cancellationToken);
        var imageFormat = DetectImageFormat(
            verifiedContent.GetBuffer().AsSpan(0, checked((int)verifiedContent.Length)));

        var imageUrl = await fileStorage.UploadAsync(
            verifiedContent,
            input.FileName,
            input.ContentType,
            subFolder: "classes",
            cancellationToken: cancellationToken);

        logger.LogInformation(
            "Class image upload completed for teacher {TeacherId}; " +
            "SizeBytes={SizeBytes}, ImageFormat={ImageFormat}, ImagePath={ImagePath}",
            teacherProfile.TeacherId,
            verifiedContent.Length,
            imageFormat,
            GetSafePublicPath(imageUrl));

        return new UploadClassImageResultDto(imageUrl);
    }

    public async Task<StudentClassOverviewDto> GetStudentClassOverviewAsync(
        GetStudentClassOverviewInput input,
        CancellationToken cancellationToken = default)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
        {
            throw new UnauthorizedException();
        }

        var userId = currentUser.UserId.Value;

        var user = await userRepository.GetByIdWithProfilesAsync(userId, asNoTracking: true, cancellationToken)
            ?? throw new NotFoundException("User", userId);

        if (user.StudentProfile is null)
        {
            throw new ForbiddenException("Only students can view the student class overview.");
        }

        string? validatedStatus = null;
        if (input.Status is not null)
        {
            var activeStr = ClassStatus.Active.ToString();
            var completedStr = ClassStatus.Completed.ToString();

            if (string.Equals(input.Status, activeStr, StringComparison.Ordinal))
            {
                validatedStatus = activeStr;
            }
            else if (string.Equals(input.Status, completedStr, StringComparison.Ordinal))
            {
                validatedStatus = completedStr;
            }
            else
            {
                throw new BadRequestException("Status filter must be Active or Completed.", "ClassStatus.Invalid");
            }
        }

        var studentId = user.StudentProfile.StudentId;
        var enrollments = await classRepository.GetActiveEnrollmentsForStudentAsync(studentId, validatedStatus, cancellationToken);

        if (enrollments.Count == 0)
        {
            logger.LogInformation(
                "Student class overview empty; RequestedByUserId={RequestedByUserId}, StudentId={StudentId}, StatusFilter={StatusFilter}",
                userId,
                studentId,
                validatedStatus ?? "All");
            return new StudentClassOverviewDto(
                SelectedClassId: null,
                Classes: [],
                Overview: null);
        }

        ClassStudent selected;
        if (input.ClassId is Guid classId)
        {
            selected = enrollments.FirstOrDefault(e => e.ClassId == classId)
                ?? throw new NotFoundException("Class enrollment", classId);
        }
        else
        {
            // Ưu tiên lớp đang hoạt động; chỉ chọn lớp đã hoàn thành khi không còn lớp nào hoạt động.
            selected = enrollments.FirstOrDefault(e => e.Class?.Status == ClassStatus.Active.ToString())
                ?? enrollments[0];
        }

        var classDtos = enrollments.Select(MapEnrollment).ToList();
        var attendanceCounts = CountAttendance([selected], await classRepository.GetAttendanceFactsAsync(
            selected.ClassId, [selected.StudentId], dateTime.UtcNow, cancellationToken));
        var counts = attendanceCounts.TryGetValue(studentId, out var studentCounts)
            ? studentCounts : new ClassStudentAttendanceCountsDto(0, 0);
        var overview = MapOverview(selected, counts);

        logger.LogInformation(
            "Student class overview loaded; RequestedByUserId={RequestedByUserId}, StudentId={StudentId}, " +
            "SelectedClassId={SelectedClassId}, EnrollmentCount={EnrollmentCount}, RequestedClassId={RequestedClassId}, StatusFilter={StatusFilter}",
            userId,
            studentId,
            selected.ClassId,
            enrollments.Count,
            input.ClassId,
            validatedStatus ?? "All");

        return new StudentClassOverviewDto(
            SelectedClassId: selected.ClassId,
            Classes: classDtos,
            Overview: overview);
    }

    private static StudentEnrolledClassDto MapEnrollment(ClassStudent enrollment)
    {
        var cls = GetLoadedClass(enrollment);
        var subject = cls.Subject
            ?? throw new NotFoundException("Class subject", cls.SubjectId);
        var teacher = cls.Teacher
            ?? throw new NotFoundException("Class teacher", cls.TeacherId);
        var teacherUser = teacher.User
            ?? throw new NotFoundException("Teacher user", teacher.UserId);

        return new StudentEnrolledClassDto(
            ClassId: cls.ClassId,
            ClassName: cls.ClassName,
            SubjectName: subject.SubjectName,
            GradeLevel: cls.GradeLevel,
            TeacherDisplayName: teacherUser.FullName,
            EnrollmentStatus: ClassStudentStatus.Active.ToString(),
            ClassStatus: cls.Status);
    }

    private static StudentClassOverviewDetailDto MapOverview(
        ClassStudent enrollment, ClassStudentAttendanceCountsDto attendanceCounts)
    {
        var cls = GetLoadedClass(enrollment);
        var subject = cls.Subject
            ?? throw new NotFoundException("Class subject", cls.SubjectId);
        var teacher = cls.Teacher
            ?? throw new NotFoundException("Class teacher", cls.TeacherId);
        var teacherUser = teacher.User
            ?? throw new NotFoundException("Teacher user", teacher.UserId);
        var unavailable = new AvailabilityStubDto(Available: false);

        return new StudentClassOverviewDetailDto(
            ClassId: cls.ClassId,
            ClassName: cls.ClassName,
            SubjectName: subject.SubjectName,
            GradeLevel: cls.GradeLevel,
            TeacherDisplayName: teacherUser.FullName,
            Kpis: new StudentOverviewKpisDto(
                Grades: unavailable,
                Tuition: unavailable,
                NextDueAssignment: unavailable,
                NextSession: unavailable,
                Attendance: new StudentOverviewAttendanceMetricDto(
                    Available: true,
                    Value: $"{attendanceCounts.PresentSessions}/{attendanceCounts.CompletedSessions}",
                    Detail: "Số buổi có mặt/đã học")),
            UpcomingSchedule: [],
            UpcomingAssignments: [],
            StudyPlan: new StudentStudyPlanStubDto(Available: false, Items: []),
            Modals: new StudentOverviewModalsStubDto(
                Grades: unavailable,
                Tuition: unavailable,
                Attendance: unavailable,
                DueAssignments: unavailable,
                ScheduleCalendar: new ScheduleCalendarStubDto(
                    Available: false,
                    Events: [],
                    Upcoming: [])));
    }

    private static ClassEntity GetLoadedClass(ClassStudent enrollment)
    {
        return enrollment.Class
            ?? throw new NotFoundException("Class enrollment class", enrollment.ClassId);
    }

    public async Task<ClassStudentsListDto> GetClassStudentsAsync(
        GetClassStudentsInput input,
        CancellationToken cancellationToken = default)
    {
        var classEntity = await EnsureTeacherOwnsClassAsync(input.ClassId, cancellationToken);

        var statusFilter = NormalizeEnrollmentStatusFilter(input.Status);
        if (statusFilter is not null && !StudentListStatuses.Contains(statusFilter))
        {
            throw new BadRequestException(
                "Status must be Active, Left, or Removed.",
                "ClassStudent.InvalidStatus");
        }

        var academicLevelFilter = NormalizeAcademicLevelFilter(input.AcademicLevel);
        var (sortBy, descending) = NormalizeStudentSort(input.SortBy, input.SortDirection);
        var page = input.Page < 1 ? 1 : input.Page;
        var pageSize = input.PageSize < 1
            ? DefaultStudentPageSize
            : Math.Min(input.PageSize, MaxStudentPageSize);
        var skip = (page - 1) * pageSize;

        var (total, active, inactive) = await classRepository.GetEnrollmentCountsForClassAsync(
            input.ClassId,
            cancellationToken);

        // Academic level and average score are computed, not stored, so filtering or sorting by them
        // loads every matching enrollment (a class is small) and pages in memory.
        var usesComputedFields = academicLevelFilter is not null
            || sortBy == ClassStudentListQueryValues.SortByAverageScore;
        var repositorySortBy = usesComputedFields || (sortBy == ClassStudentListQueryValues.SortByName && !descending)
            ? null
            : sortBy;

        var (items, totalCount) = await classRepository.GetEnrollmentsForClassAsync(
            input.ClassId,
            statusFilter,
            statuses: StudentListStatuses,
            input.Q,
            usesComputedFields ? 0 : skip,
            usesComputedFields ? int.MaxValue : pageSize,
            sortBy: repositorySortBy,
            sortDirection: repositorySortBy is null ? null : descending
                ? ClassStudentListQueryValues.Descending
                : ClassStudentListQueryValues.Ascending,
            cancellationToken);

        var attendanceCounts = items.Count == 0
            ? new Dictionary<Guid, ClassStudentAttendanceCountsDto>()
            : CountAttendance(items, await classRepository.GetAttendanceFactsAsync(
                input.ClassId, items.Select(item => item.StudentId).Distinct().ToArray(),
                dateTime.UtcNow, cancellationToken));

        var assessmentFields = studentAssessmentService is null || items.Count == 0
            ? new Dictionary<Guid, StudentListAssessmentFields>()
            : (await studentAssessmentService.GetListFieldsForStudentsAsync(
                input.ClassId,
                items.Select(i => i.StudentId).Distinct().ToArray(),
                attendanceCounts.ToDictionary(
                    kv => kv.Key,
                    kv => (kv.Value.PresentSessions, kv.Value.CompletedSessions)),
                cancellationToken)).ToDictionary(kv => kv.Key, kv => kv.Value);

        if (usesComputedFields)
        {
            var matching = FilterAndSortByAssessment(items, assessmentFields, academicLevelFilter, sortBy, descending);
            totalCount = matching.Count;
            items = matching.Skip(skip).Take(pageSize).ToList();
        }

        var unavailable = new AvailabilityStubDto(Available: false);

        logger.LogInformation(
            "Class student list loaded; RequestedByUserId={RequestedByUserId}, TeacherId={TeacherId}, " +
            "ClassId={ClassId}, Page={Page}, PageSize={PageSize}, TotalCount={TotalCount}, " +
            "ClassWideTotal={ClassWideTotal}, ActiveCount={ActiveCount}, InactiveCount={InactiveCount}, " +
            "StatusFilter={StatusFilter}, AcademicLevelFilter={AcademicLevelFilter}, SortBy={SortBy}, " +
            "SortDescending={SortDescending}, HasQuery={HasQuery}",
            currentUser.UserId,
            classEntity.TeacherId,
            classEntity.ClassId,
            page,
            pageSize,
            totalCount,
            total,
            active,
            inactive,
            statusFilter,
            academicLevelFilter,
            sortBy,
            descending,
            !string.IsNullOrWhiteSpace(input.Q));

        return new ClassStudentsListDto(
            ClassId: classEntity.ClassId,
            ClassName: classEntity.ClassName,
            Summary: new ClassStudentsSummaryDto(
                TotalStudents: total,
                ActiveCount: active,
                InactiveCount: inactive,
                AvgAttendance: unavailable,
                AvgScore: unavailable),
            Items: items.Select(item => MapListItem(item, attendanceCounts, assessmentFields)).ToList(),
            Page: page,
            PageSize: pageSize,
            TotalCount: totalCount);
    }

    public async Task<ClassStudentDetailDto> GetClassStudentDetailAsync(
        GetClassStudentDetailInput input,
        CancellationToken cancellationToken = default)
    {
        var classEntity = await EnsureTeacherOwnsClassAsync(input.ClassId, cancellationToken);

        var enrollment = await classRepository.GetEnrollmentAsync(
            input.ClassId,
            input.StudentId,
            cancellationToken)
            ?? throw new NotFoundException("Class enrollment", input.StudentId);

        logger.LogInformation(
            "Class student detail loaded; RequestedByUserId={RequestedByUserId}, TeacherId={TeacherId}, " +
            "ClassId={ClassId}, StudentId={StudentId}, EnrollmentStatus={EnrollmentStatus}",
            currentUser.UserId,
            classEntity.TeacherId,
            classEntity.ClassId,
            enrollment.StudentId,
            enrollment.Status);

        return MapDetail(classEntity, enrollment);
    }

    public async Task<ClassJoinRequestsDto> GetJoinRequestsAsync(
        ClassJoinRequestsInput input,
        CancellationToken cancellationToken = default)
    {
        var classEntity = await EnsureTeacherOwnsClassAsync(input.ClassId, cancellationToken);

        var page = input.Page < 1 ? 1 : input.Page;
        var pageSize = input.PageSize < 1
            ? DefaultStudentPageSize
            : Math.Min(input.PageSize, MaxStudentPageSize);
        var skip = (page - 1) * pageSize;
        var statusFilter = NormalizeEnrollmentStatusFilter(input.Status);
        var statusFilters = statusFilter is null
            ? GetDefaultJoinRequestStatusFilters()
            : null;

        var (items, totalCount) = await classRepository.GetEnrollmentsForClassAsync(
            input.ClassId,
            statusFilter,
            statusFilters,
            input.Q,
            skip,
            pageSize,
            input.SortBy,
            input.SortDirection,
            cancellationToken);

        logger.LogInformation(
            "Class join requests loaded; RequestedByUserId={RequestedByUserId}, TeacherId={TeacherId}, " +
            "ClassId={ClassId}, Page={Page}, PageSize={PageSize}, TotalCount={TotalCount}, HasQuery={HasQuery}",
            currentUser.UserId,
            classEntity.TeacherId,
            classEntity.ClassId,
            page,
            pageSize,
            totalCount,
            !string.IsNullOrWhiteSpace(input.Q));

        return new ClassJoinRequestsDto(
            classEntity.ClassId,
            classEntity.ClassName,
            items.Select(MapJoinRequestItem).ToList(),
            page,
            pageSize,
            totalCount);
    }

    public async Task<ChangeStudentClassResultDto> ChangeStudentClassAsync(
        Guid classId,
        Guid studentId,
        ChangeStudentClassInput input,
        CancellationToken cancellationToken = default)
    {
        await changeStudentClassInputValidator.ValidateAndThrowAppAsync(input, cancellationToken);

        if (input.TargetClassId == classId)
        {
            throw new BadRequestException(
                "Target class must be different from the source class.",
                "ClassStudent.SameClass");
        }

        var sourceClass = await EnsureTeacherOwnsClassAsync(classId, cancellationToken);
        var targetClass = await EnsureTeacherOwnsClassAsync(input.TargetClassId, cancellationToken);

        if (sourceClass.SubjectId != targetClass.SubjectId)
        {
            logger.LogWarning(
                "Student class change rejected; different subject. RequestedByUserId={RequestedByUserId}, " +
                "StudentId={StudentId}, SourceClassId={SourceClassId}, TargetClassId={TargetClassId}, " +
                "SourceSubjectId={SourceSubjectId}, TargetSubjectId={TargetSubjectId}",
                currentUser.UserId,
                studentId,
                sourceClass.ClassId,
                targetClass.ClassId,
                sourceClass.SubjectId,
                targetClass.SubjectId);
            throw new ConflictException(
                "Students can only be transferred between classes with the same subject.",
                "ClassStudent.DifferentSubject");
        }

        if (!string.Equals(sourceClass.GradeLevel, targetClass.GradeLevel, StringComparison.Ordinal))
        {
            logger.LogWarning(
                "Student class change rejected; different grade level. RequestedByUserId={RequestedByUserId}, " +
                "StudentId={StudentId}, SourceClassId={SourceClassId}, TargetClassId={TargetClassId}, " +
                "SourceGradeLevel={SourceGradeLevel}, TargetGradeLevel={TargetGradeLevel}",
                currentUser.UserId,
                studentId,
                sourceClass.ClassId,
                targetClass.ClassId,
                sourceClass.GradeLevel,
                targetClass.GradeLevel);
            throw new ConflictException(
                "Students can only be transferred between classes with the same grade level.",
                "ClassStudent.DifferentGradeLevel");
        }

        if (!string.Equals(targetClass.Status, ClassStatus.Active.ToString(), StringComparison.Ordinal))
        {
            logger.LogWarning(
                "Student class change rejected; target class not Active. RequestedByUserId={RequestedByUserId}, " +
                "StudentId={StudentId}, SourceClassId={SourceClassId}, TargetClassId={TargetClassId}, TargetStatus={TargetStatus}",
                currentUser.UserId,
                studentId,
                sourceClass.ClassId,
                targetClass.ClassId,
                targetClass.Status);
            throw new ConflictException(
                "Target class must be Active before accepting a transferred student.",
                "Class.NotActive");
        }

        await classRepository.LockClassesForUpdateAsync(
            [sourceClass.ClassId, targetClass.ClassId],
            cancellationToken);

        ClassStudent? sourceEnrollment = null;
        ClassStudent? targetEnrollment = null;
        foreach (var lockedClassId in new[] { sourceClass.ClassId, targetClass.ClassId }.OrderBy(id => id))
        {
            var enrollment = await classRepository.GetEnrollmentForUpdateAsync(
                lockedClassId,
                studentId,
                cancellationToken);
            if (lockedClassId == sourceClass.ClassId)
            {
                sourceEnrollment = enrollment;
            }
            else
            {
                targetEnrollment = enrollment;
            }
        }

        if (sourceEnrollment is null)
        {
            throw new NotFoundException("Class student enrollment", studentId);
        }

        if (!string.Equals(sourceEnrollment.Status, ClassStudentStatus.Active.ToString(), StringComparison.Ordinal))
        {
            logger.LogWarning(
                "Student class change rejected; source enrollment not Active. RequestedByUserId={RequestedByUserId}, " +
                "StudentId={StudentId}, SourceClassId={SourceClassId}, TargetClassId={TargetClassId}, " +
                "EnrollmentStatus={EnrollmentStatus}",
                currentUser.UserId,
                studentId,
                sourceClass.ClassId,
                targetClass.ClassId,
                sourceEnrollment.Status);
            throw new ConflictException(
                "Only Active students can be transferred to another class.",
                "ClassStudent.NotActive");
        }

        var joinedAt = dateTime.UtcNow;
        if (targetEnrollment is null)
        {
            targetEnrollment = new ClassStudent
            {
                ClassStudentId = Guid.NewGuid(),
                ClassId = input.TargetClassId,
                StudentId = studentId,
                JoinedAt = joinedAt,
                Status = ClassStudentStatus.Active.ToString(),
                IsDeleted = false
            };
            await classRepository.AddEnrollmentAsync(targetEnrollment, cancellationToken);
        }
        else if (string.Equals(targetEnrollment.Status, ClassStudentStatus.Active.ToString(), StringComparison.Ordinal))
        {
            logger.LogWarning(
                "Student class change rejected; already Active on target. RequestedByUserId={RequestedByUserId}, " +
                "StudentId={StudentId}, SourceClassId={SourceClassId}, TargetClassId={TargetClassId}",
                currentUser.UserId,
                studentId,
                sourceClass.ClassId,
                targetClass.ClassId);
            throw new ConflictException(
                "Student is already an Active member of the target class.",
                "ClassStudent.AlreadyJoined");
        }
        else
        {
            PrepareReEnrollment(targetEnrollment, joinedAt);
            targetEnrollment.Status = ClassStudentStatus.Active.ToString();
        }

        sourceEnrollment.Status = ClassStudentStatus.Removed.ToString();
        sourceEnrollment.TuitionEndDate = DateOnly.FromDateTime(dateTime.UtcNow.AddHours(7));

        var transferredUserId = sourceEnrollment.Student?.UserId;
        if (transferredUserId is Guid studentUserId)
        {
            await communicationService.OnStudentTransferredAsync(
                sourceClass.ClassId,
                targetClass.ClassId,
                studentUserId,
                targetEnrollment.ClassStudentId,
                cancellationToken);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Student class changed; RequestedByUserId={RequestedByUserId}, StudentId={StudentId}, " +
            "SourceClassId={SourceClassId}, TargetClassId={TargetClassId}, SubjectId={SubjectId}, " +
            "SourceStatus={SourceStatus}, TargetStatus={TargetStatus}",
            currentUser.UserId,
            studentId,
            sourceClass.ClassId,
            targetClass.ClassId,
            sourceClass.SubjectId,
            sourceEnrollment.Status,
            targetEnrollment.Status);

        return new ChangeStudentClassResultDto(
            studentId,
            sourceClass.ClassId,
            sourceClass.ClassName,
            sourceEnrollment.Status,
            targetClass.ClassId,
            targetClass.ClassName,
            targetEnrollment.Status,
            targetEnrollment.JoinedAt);
    }

    public Task<ManageJoinRequestResultDto> ApproveJoinRequestAsync(
        ManageJoinRequestInput input,
        CancellationToken cancellationToken = default)
    {
        return UpdateJoinRequestStatusAsync(input, ClassStudentStatus.Active, cancellationToken);
    }

    public Task<ManageJoinRequestResultDto> RejectJoinRequestAsync(
        ManageJoinRequestInput input,
        CancellationToken cancellationToken = default)
    {
        return UpdateJoinRequestStatusAsync(input, ClassStudentStatus.Rejected, cancellationToken);
    }

    private async Task<ManageJoinRequestResultDto> UpdateJoinRequestStatusAsync(
        ManageJoinRequestInput input,
        ClassStudentStatus targetStatus,
        CancellationToken cancellationToken)
    {
        var classEntity = await EnsureTeacherOwnsClassAsync(input.ClassId, cancellationToken);
        await classRepository.LockClassesForUpdateAsync([input.ClassId], cancellationToken);
        var enrollment = await classRepository.GetEnrollmentForUpdateAsync(
            input.ClassId,
            input.StudentId,
            cancellationToken)
            ?? throw new NotFoundException("Class join request", input.StudentId);

        if (!string.Equals(enrollment.Status, ClassStudentStatus.Pending.ToString(), StringComparison.Ordinal))
        {
            throw new ConflictException(
                "Only pending join requests can be approved or rejected.",
                "ClassJoinRequest.NotPending");
        }

        var updatedAt = dateTime.UtcNow;
        enrollment.Status = targetStatus.ToString();

        var studentUserId = enrollment.Student?.UserId;
        if (studentUserId is Guid resolvedStudentUserId)
        {
            await notificationOutboxWriter.EnqueueAsync(
                NotificationEvents.MembershipResolved(
                    enrollment.ClassStudentId,
                    classEntity.ClassId,
                    classEntity.ClassName,
                    resolvedStudentUserId,
                    approved: targetStatus == ClassStudentStatus.Active),
                cancellationToken);

            if (targetStatus == ClassStudentStatus.Active)
            {
                await communicationService.OnStudentBecameActiveAsync(
                    classEntity.ClassId,
                    resolvedStudentUserId,
                    enrollment.ClassStudentId,
                    cancellationToken);
            }
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Class join request status updated; RequestedByUserId={RequestedByUserId}, TeacherId={TeacherId}, " +
            "ClassId={ClassId}, StudentId={StudentId}, ClassStudentId={ClassStudentId}, EnrollmentStatus={EnrollmentStatus}",
            currentUser.UserId,
            classEntity.TeacherId,
            classEntity.ClassId,
            enrollment.StudentId,
            enrollment.ClassStudentId,
            enrollment.Status);

        return new ManageJoinRequestResultDto(
            enrollment.ClassId,
            enrollment.StudentId,
            enrollment.ClassStudentId,
            enrollment.Status,
            enrollment.JoinedAt,
            updatedAt);
    }

    private async Task<ClassEntity> EnsureTeacherOwnsClassAsync(
        Guid classId,
        CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
        {
            throw new UnauthorizedException();
        }

        var userId = currentUser.UserId.Value;
        var user = await userRepository.GetByIdWithProfilesAsync(userId, asNoTracking: true, cancellationToken)
            ?? throw new NotFoundException("User", userId);

        if (user.TeacherProfile is null)
        {
            logger.LogWarning(
                "Class students access denied; missing teacher profile. RequestedByUserId={RequestedByUserId}, ClassId={ClassId}",
                userId,
                classId);
            throw new ForbiddenException("Only teachers can view class students.");
        }

        var classEntity = await classRepository.GetByIdAsync(classId, cancellationToken)
            ?? throw new NotFoundException("Class", classId);

        if (classEntity.TeacherId != user.TeacherProfile.TeacherId)
        {
            logger.LogWarning(
                "Class students access denied; teacher does not own class. " +
                "RequestedByUserId={RequestedByUserId}, TeacherId={TeacherId}, ClassId={ClassId}, OwnerTeacherId={OwnerTeacherId}",
                userId,
                user.TeacherProfile.TeacherId,
                classId,
                classEntity.TeacherId);
            throw new ForbiddenException("You can only view students for your own classes.");
        }

        return classEntity;
    }

    /// <summary>
    /// Teacher who owns the class, or an Active enrolled student.
    /// </summary>
    private async Task<(ClassEntity Class, Guid UserId)> EnsureClassParticipantAsync(
        Guid classId,
        CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
        {
            throw new UnauthorizedException();
        }

        var userId = currentUser.UserId.Value;
        var user = await userRepository.GetByIdWithProfilesAsync(userId, asNoTracking: true, cancellationToken)
            ?? throw new NotFoundException("User", userId);

        var classEntity = await classRepository.GetByIdAsync(classId, cancellationToken)
            ?? throw new NotFoundException(nameof(ClassEntity), classId);

        if (user.TeacherProfile is not null &&
            classEntity.TeacherId == user.TeacherProfile.TeacherId)
        {
            return (classEntity, userId);
        }

        if (user.StudentProfile is not null)
        {
            var enrolled = await classRepository.ActiveEnrollmentExistsAsync(
                classId,
                user.StudentProfile.StudentId,
                cancellationToken);
            if (enrolled)
            {
                return (classEntity, userId);
            }
        }

        logger.LogWarning(
            "Class access denied; user is not a participant. RequestedByUserId={RequestedByUserId}, ClassId={ClassId}",
            userId,
            classId);
        throw new ForbiddenException("You do not have access to this class.");
    }

    public async Task<IReadOnlyList<ClassNoteDto>> GetClassNotesAsync(
        Guid classId,
        CancellationToken cancellationToken = default)
    {
        await EnsureClassParticipantAsync(classId, cancellationToken);

        var notes = await classRepository.GetNotesForClassAsync(classId, cancellationToken);

        logger.LogInformation(
            "Class notes listed; RequestedByUserId={RequestedByUserId}, ClassId={ClassId}, NoteCount={NoteCount}",
            currentUser.UserId,
            classId,
            notes.Count);

        return notes.Select(MapNote).ToList();
    }

    public async Task<ClassNoteDto> CreateClassNoteAsync(
        Guid classId,
        CreateClassNoteInput input,
        CancellationToken cancellationToken = default)
    {
        await createClassNoteInputValidator.ValidateAndThrowAppAsync(input, cancellationToken);

        var classEntity = await EnsureTeacherOwnsClassAsync(classId, cancellationToken);
        var userId = currentUser.UserId!.Value;
        var content = input.Content.Trim();

        var note = new ClassNote
        {
            ClassId = classEntity.ClassId,
            Content = content,
            CreatedByUserId = userId,
            CreatedAt = dateTime.UtcNow
        };

        await classRepository.AddNoteAsync(note, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Class note created; RequestedByUserId={RequestedByUserId}, ClassId={ClassId}, NoteId={NoteId}, ContentLength={ContentLength}",
            userId,
            classId,
            note.ClassNoteId,
            content.Length);

        return MapNote(note);
    }

    public async Task<ClassNoteDto> UpdateClassNoteAsync(
        Guid classId,
        Guid noteId,
        UpdateClassNoteInput input,
        CancellationToken cancellationToken = default)
    {
        await updateClassNoteInputValidator.ValidateAndThrowAppAsync(input, cancellationToken);

        await EnsureTeacherOwnsClassAsync(classId, cancellationToken);
        var userId = currentUser.UserId!.Value;

        var note = await classRepository.GetNoteAsync(classId, noteId, cancellationToken)
            ?? throw new NotFoundException(nameof(ClassNote), noteId);

        note.Content = input.Content.Trim();
        note.UpdatedAt = dateTime.UtcNow;
        note.UpdatedByUserId = userId;

        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Class note updated; RequestedByUserId={RequestedByUserId}, ClassId={ClassId}, NoteId={NoteId}, ContentLength={ContentLength}",
            userId,
            classId,
            noteId,
            note.Content.Length);

        return MapNote(note);
    }

    public async Task DeleteClassNoteAsync(
        Guid classId,
        Guid noteId,
        CancellationToken cancellationToken = default)
    {
        await EnsureTeacherOwnsClassAsync(classId, cancellationToken);

        var note = await classRepository.GetNoteAsync(classId, noteId, cancellationToken)
            ?? throw new NotFoundException(nameof(ClassNote), noteId);

        classRepository.RemoveNote(note);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Class note hard-deleted; RequestedByUserId={RequestedByUserId}, ClassId={ClassId}, NoteId={NoteId}",
            currentUser.UserId,
            classId,
            noteId);
    }

    public async Task<IReadOnlyList<ClassTodoDto>> GetClassTodosAsync(
        Guid classId,
        CancellationToken cancellationToken = default)
    {
        var (_, userId) = await EnsureClassParticipantAsync(classId, cancellationToken);

        var todos = await classRepository.GetTodosForOwnerAsync(classId, userId, cancellationToken);

        logger.LogInformation(
            "Class todos listed; RequestedByUserId={RequestedByUserId}, ClassId={ClassId}, TodoCount={TodoCount}",
            userId,
            classId,
            todos.Count);

        return todos.Select(MapTodo).ToList();
    }

    public async Task<ClassTodoDto> CreateClassTodoAsync(
        Guid classId,
        CreateClassTodoInput input,
        CancellationToken cancellationToken = default)
    {
        await createClassTodoInputValidator.ValidateAndThrowAppAsync(input, cancellationToken);

        var (_, userId) = await EnsureClassParticipantAsync(classId, cancellationToken);
        var title = input.Title.Trim();

        var todo = new ClassTodo
        {
            ClassId = classId,
            OwnerUserId = userId,
            Title = title,
            IsCompleted = false,
            DueAt = input.DueAt,
            CreatedAt = dateTime.UtcNow
        };

        await classRepository.AddTodoAsync(todo, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Class todo created; RequestedByUserId={RequestedByUserId}, ClassId={ClassId}, TodoId={TodoId}, TitleLength={TitleLength}",
            userId,
            classId,
            todo.ClassTodoId,
            title.Length);

        return MapTodo(todo);
    }

    public async Task<ClassTodoDto> UpdateClassTodoAsync(
        Guid classId,
        Guid todoId,
        UpdateClassTodoInput input,
        CancellationToken cancellationToken = default)
    {
        await updateClassTodoInputValidator.ValidateAndThrowAppAsync(input, cancellationToken);

        var (_, userId) = await EnsureClassParticipantAsync(classId, cancellationToken);

        var todo = await classRepository.GetTodoAsync(classId, todoId, cancellationToken)
            ?? throw new NotFoundException(nameof(ClassTodo), todoId);

        if (todo.OwnerUserId != userId)
        {
            throw new NotFoundException(nameof(ClassTodo), todoId);
        }

        todo.Title = input.Title.Trim();
        todo.IsCompleted = input.IsCompleted;
        todo.DueAt = input.DueAt;
        todo.UpdatedAt = dateTime.UtcNow;

        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Class todo updated; RequestedByUserId={RequestedByUserId}, ClassId={ClassId}, TodoId={TodoId}, IsCompleted={IsCompleted}",
            userId,
            classId,
            todoId,
            todo.IsCompleted);

        return MapTodo(todo);
    }

    public async Task DeleteClassTodoAsync(
        Guid classId,
        Guid todoId,
        CancellationToken cancellationToken = default)
    {
        var (_, userId) = await EnsureClassParticipantAsync(classId, cancellationToken);

        var todo = await classRepository.GetTodoAsync(classId, todoId, cancellationToken)
            ?? throw new NotFoundException(nameof(ClassTodo), todoId);

        if (todo.OwnerUserId != userId)
        {
            throw new NotFoundException(nameof(ClassTodo), todoId);
        }

        classRepository.RemoveTodo(todo);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Class todo hard-deleted; RequestedByUserId={RequestedByUserId}, ClassId={ClassId}, TodoId={TodoId}",
            userId,
            classId,
            todoId);
    }

    private static ClassNoteDto MapNote(ClassNote note)
        => new(
            note.ClassNoteId,
            note.ClassId,
            note.Content,
            note.CreatedByUserId,
            note.CreatedAt,
            note.UpdatedAt);

    private static ClassTodoDto MapTodo(ClassTodo todo)
        => new(
            todo.ClassTodoId,
            todo.ClassId,
            todo.OwnerUserId,
            todo.Title,
            todo.IsCompleted,
            todo.DueAt,
            todo.CreatedAt,
            todo.UpdatedAt);

    // Danh sách học viên chỉ gồm học sinh đã vào lớp; yêu cầu chờ duyệt / bị từ chối nằm ở trang duyệt.
    private static readonly string[] StudentListStatuses =
    [
        ClassStudentStatus.Active.ToString(),
        ClassStudentStatus.Left.ToString(),
        ClassStudentStatus.Removed.ToString()
    ];

    private static string? NormalizeEnrollmentStatusFilter(string? status)
    {
        if (string.IsNullOrWhiteSpace(status))
        {
            return null;
        }

        var trimmed = status.Trim();
        if (Enum.TryParse<ClassStudentStatus>(trimmed, ignoreCase: true, out var parsed))
        {
            return parsed.ToString();
        }

        throw new BadRequestException(
            "Status must be Pending, Active, Rejected, Left, or Removed.",
            "ClassStudent.InvalidStatus");
    }

    private static readonly string[] AcademicLevelFilters =
    [
        Analytics.Models.StudentPopupCodes.Excellent,
        Analytics.Models.StudentPopupCodes.Good,
        Analytics.Models.StudentPopupCodes.Fair,
        Analytics.Models.StudentPopupCodes.Average,
        Analytics.Models.StudentPopupCodes.Weak,
        ClassStudentListQueryValues.NoAcademicLevel
    ];

    private static readonly string[] StudentSortFields =
    [
        ClassStudentListQueryValues.SortByName,
        ClassStudentListQueryValues.SortByAverageScore,
        ClassStudentListQueryValues.SortByJoinedAt
    ];

    private static string? NormalizeAcademicLevelFilter(string? academicLevel)
    {
        if (string.IsNullOrWhiteSpace(academicLevel))
        {
            return null;
        }

        return AcademicLevelFilters.FirstOrDefault(level =>
                string.Equals(level, academicLevel.Trim(), StringComparison.OrdinalIgnoreCase))
            ?? throw new BadRequestException(
                "Học lực phải là Excellent, Good, Fair, Average, Weak hoặc None.",
                "ClassStudent.InvalidAcademicLevel");
    }

    private static (string SortBy, bool Descending) NormalizeStudentSort(string? sortBy, string? sortDirection)
    {
        var field = string.IsNullOrWhiteSpace(sortBy)
            ? ClassStudentListQueryValues.SortByName
            : StudentSortFields.FirstOrDefault(value =>
                    string.Equals(value, sortBy.Trim(), StringComparison.OrdinalIgnoreCase))
                ?? throw new BadRequestException(
                    "Chỉ sắp xếp được theo name, averageScore hoặc joinedAt.",
                    "ClassStudent.InvalidSort");

        if (string.IsNullOrWhiteSpace(sortDirection)
            || string.Equals(sortDirection.Trim(), ClassStudentListQueryValues.Ascending, StringComparison.OrdinalIgnoreCase))
        {
            return (field, false);
        }

        if (string.Equals(sortDirection.Trim(), ClassStudentListQueryValues.Descending, StringComparison.OrdinalIgnoreCase))
        {
            return (field, true);
        }

        throw new BadRequestException(
            "Chiều sắp xếp phải là asc hoặc desc.",
            "ClassStudent.InvalidSortDirection");
    }

    /// <summary>
    /// Filters by academic level and orders by average score. Enrollments arrive ordered by name,
    /// so equal scores keep that order; students without a score always go last.
    /// </summary>
    internal static List<ClassStudent> FilterAndSortByAssessment(
        IReadOnlyList<ClassStudent> enrollments,
        IReadOnlyDictionary<Guid, StudentListAssessmentFields> assessmentFields,
        string? academicLevelFilter,
        string sortBy,
        bool descending)
    {
        StudentListAssessmentFields? FieldsOf(ClassStudent enrollment) =>
            assessmentFields.TryGetValue(enrollment.StudentId, out var fields) ? fields : null;

        IEnumerable<ClassStudent> result = enrollments;
        if (academicLevelFilter is not null)
        {
            result = result.Where(enrollment =>
            {
                var level = FieldsOf(enrollment)?.AcademicLevel;
                return academicLevelFilter == ClassStudentListQueryValues.NoAcademicLevel
                    ? string.IsNullOrEmpty(level)
                    : string.Equals(level, academicLevelFilter, StringComparison.Ordinal);
            });
        }

        if (sortBy == ClassStudentListQueryValues.SortByAverageScore)
        {
            var withScoreFirst = result.OrderBy(enrollment => FieldsOf(enrollment)?.AverageScore is null);
            result = descending
                ? withScoreFirst.ThenByDescending(enrollment => FieldsOf(enrollment)?.AverageScore)
                : withScoreFirst.ThenBy(enrollment => FieldsOf(enrollment)?.AverageScore);
        }
        else if (sortBy == ClassStudentListQueryValues.SortByJoinedAt)
        {
            result = descending
                ? result.OrderByDescending(enrollment => enrollment.JoinedAt)
                : result.OrderBy(enrollment => enrollment.JoinedAt);
        }
        else if (descending)
        {
            result = result.Reverse();
        }

        return result.ToList();
    }

    private static IReadOnlyCollection<string> GetDefaultJoinRequestStatusFilters()
        =>
        [
            ClassStudentStatus.Pending.ToString(),
            ClassStudentStatus.Active.ToString(),
            ClassStudentStatus.Rejected.ToString()
        ];

    internal static Dictionary<Guid, ClassStudentAttendanceCountsDto> CountAttendance(
        IReadOnlyList<ClassStudent> enrollments, ClassAttendanceFactsDto facts)
    {
        var present = facts.PresentPairs.Select(pair => (pair.StudentId, pair.SessionId)).ToHashSet();
        var recorded = (facts.RecordedPairs ?? []).Select(pair => (pair.StudentId, pair.SessionId)).ToHashSet();
        var counts = new Dictionary<Guid, ClassStudentAttendanceCountsDto>(enrollments.Count);
        foreach (var enrollment in enrollments)
        {
            if (enrollment.Status is not ("Active" or "Left" or "Removed"))
            {
                counts[enrollment.StudentId] = new(0, 0);
                continue;
            }

            var leftAt = enrollment.Status is "Left" or "Removed"
                ? enrollment.UpdatedAt ?? enrollment.JoinedAt : (DateTime?)null;
            var eligible = facts.Sessions.Where(session => session.StartDateTime >= enrollment.JoinedAt
                && (leftAt is null || session.EndDateTime <= leftAt.Value)
                // Before the current stint only sessions that took attendance for this student count,
                // so sessions held while they were out of the class are not reported as absences.
                && (enrollment.TuitionStartDate is not DateOnly stintStart
                    || DateOnly.FromDateTime(session.StartDateTime.AddHours(7)) >= stintStart
                    || recorded.Contains((enrollment.StudentId, session.SessionId)))).ToList();
            counts[enrollment.StudentId] = new(
                eligible.Count(session => present.Contains((enrollment.StudentId, session.SessionId))),
                eligible.Count);
        }
        return counts;
    }

    private static ClassStudentListItemDto MapListItem(
        ClassStudent enrollment,
        IReadOnlyDictionary<Guid, ClassStudentAttendanceCountsDto> attendanceCounts,
        IReadOnlyDictionary<Guid, StudentListAssessmentFields> assessmentFields)
    {
        var user = enrollment.Student.User;
        var unavailable = new AvailabilityStubDto(Available: false);
        assessmentFields.TryGetValue(enrollment.StudentId, out var fields);

        return new ClassStudentListItemDto(
            StudentId: enrollment.StudentId,
            FullName: user.FullName,
            Email: user.Email,
            AvatarUrl: user.AvatarUrl,
            EnrollmentStatus: enrollment.Status,
            JoinedAt: enrollment.JoinedAt,
            Metrics: new ClassStudentListMetricsDto(
                Attendance: unavailable,
                AttendanceCounts: attendanceCounts.TryGetValue(enrollment.StudentId, out var counts)
                    ? counts : new ClassStudentAttendanceCountsDto(0, 0),
                Score: unavailable,
                Homework: unavailable,
                Fee: unavailable,
                Insight: unavailable),
            AverageScore: fields?.AverageScore,
            AcademicLevel: fields?.AcademicLevel,
            AttentionReasons: fields?.AttentionReasons ?? [],
            HasNote: fields?.HasNote ?? false,
            Phone: user.Phone);
    }

    private static ClassJoinRequestItemDto MapJoinRequestItem(ClassStudent enrollment)
    {
        var user = enrollment.Student.User;

        return new ClassJoinRequestItemDto(
            enrollment.StudentId,
            user.FullName,
            user.Email,
            user.AvatarUrl,
            enrollment.JoinedAt,
            enrollment.Status);
    }

    private static ClassStudentDetailDto MapDetail(ClassEntity classEntity, ClassStudent enrollment)
    {
        var student = enrollment.Student;
        var user = student.User;
        var unavailable = new AvailabilityStubDto(Available: false);

        return new ClassStudentDetailDto(
            ClassId: classEntity.ClassId,
            ClassName: classEntity.ClassName,
            GradeLevel: classEntity.GradeLevel,
            StudentId: enrollment.StudentId,
            FullName: user.FullName,
            Email: user.Email,
            Phone: user.Phone,
            AvatarUrl: user.AvatarUrl,
            EnrollmentStatus: enrollment.Status,
            JoinedAt: enrollment.JoinedAt,
            Profile: new ClassStudentProfileDto(
                DateOfBirth: student.DateOfBirth,
                SchoolName: student.SchoolName,
                ParentName: student.ParentName,
                ParentPhone: student.ParentPhone),
            Summary: new ClassStudentDetailSummaryDto(
                Score: unavailable,
                Attendance: unavailable,
                Rank: unavailable),
            Tabs: new ClassStudentDetailTabsDto(
                Overview: unavailable,
                Progress: unavailable,
                Homework: unavailable,
                Messages: unavailable,
                Notes: unavailable,
                Tuition: unavailable));
    }

    private static async Task<MemoryStream> BufferAndValidateImageAsync(
        UploadClassImageInput input,
        CancellationToken cancellationToken)
    {
        var bufferedContent = new MemoryStream();
        var buffer = new byte[81920];

        try
        {
            while (true)
            {
                var bytesRead = await input.Content.ReadAsync(buffer, cancellationToken);
                if (bytesRead == 0)
                {
                    break;
                }

                if (bufferedContent.Length + bytesRead > MaxClassImageSizeBytes)
                {
                    throw new BadRequestException(
                        "Class image file size must be 5 MB or smaller.",
                        "ClassImage.TooLarge");
                }

                await bufferedContent.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken);
            }

            if (bufferedContent.Length == 0)
            {
                throw new BadRequestException(
                    "Class image file is required.",
                    "ClassImage.Empty");
            }

            ValidateImageSignature(
                bufferedContent.GetBuffer().AsSpan(0, checked((int)bufferedContent.Length)),
                input.FileName,
                input.ContentType);

            bufferedContent.Position = 0;
            return bufferedContent;
        }
        catch
        {
            await bufferedContent.DisposeAsync();
            throw;
        }
    }

    private static void ValidateImageSignature(
        ReadOnlySpan<byte> content,
        string fileName,
        string contentType)
    {
        var detectedFormat = DetectImageFormat(content);
        var extension = Path.GetExtension(fileName);

        var declarationsMatch = detectedFormat switch
        {
            ClassImageFormat.Jpeg =>
                extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
                extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase),
            ClassImageFormat.Png => extension.Equals(".png", StringComparison.OrdinalIgnoreCase),
            ClassImageFormat.WebP => extension.Equals(".webp", StringComparison.OrdinalIgnoreCase),
            _ => false
        };

        var normalizedContentType = contentType.Trim();
        declarationsMatch = declarationsMatch &&
            (detectedFormat switch
            {
                ClassImageFormat.Jpeg =>
                    normalizedContentType.Equals("image/jpeg", StringComparison.OrdinalIgnoreCase) ||
                    normalizedContentType.Equals("image/jpg", StringComparison.OrdinalIgnoreCase),
                ClassImageFormat.Png => normalizedContentType.Equals("image/png", StringComparison.OrdinalIgnoreCase),
                ClassImageFormat.WebP => normalizedContentType.Equals("image/webp", StringComparison.OrdinalIgnoreCase),
                _ => false
            });

        if (!declarationsMatch)
        {
            throw new BadRequestException(
                "Class image content must match its JPEG, PNG, or WebP file extension and content type.",
                "ClassImage.ContentMismatch");
        }
    }

    private static string GetSafePublicPath(string imageUrl)
    {
        string publicPath;

        if (Uri.TryCreate(imageUrl, UriKind.Absolute, out var absoluteUri))
        {
            publicPath = absoluteUri.AbsolutePath;
        }
        else
        {
            var queryIndex = imageUrl.IndexOfAny(['?', '#']);
            publicPath = queryIndex >= 0 ? imageUrl[..queryIndex] : imageUrl;
        }

        return new string(publicPath
            .Where(character => !char.IsControl(character))
            .Take(1024)
            .ToArray());
    }

    private static string GetClassNameFingerprint(string normalizedClassName)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(normalizedClassName));
        return Convert.ToHexString(hash.AsSpan(0, 8));
    }

    private static ClassImageFormat DetectImageFormat(ReadOnlySpan<byte> content)
    {
        if (content.Length >= 3 &&
            content[0] == 0xFF &&
            content[1] == 0xD8 &&
            content[2] == 0xFF)
        {
            return ClassImageFormat.Jpeg;
        }

        if (content.Length >= 8 &&
            content[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
        {
            return ClassImageFormat.Png;
        }

        if (content.Length >= 12 &&
            content[..4].SequenceEqual("RIFF"u8) &&
            content.Slice(8, 4).SequenceEqual("WEBP"u8))
        {
            return ClassImageFormat.WebP;
        }

        return ClassImageFormat.Unknown;
    }

    private enum ClassImageFormat
    {
        Unknown,
        Jpeg,
        Png,
        WebP
    }
    private const int InviteCodeLength = 8;
    private const int InviteTokenByteLength = 48;
    private const int MaxGenerateAttempts = 5;

    public async Task<ClassInvitationDto> GenerateInvitationAsync(
        Guid classId,
        GenerateClassInvitationInput input,
        CancellationToken cancellationToken = default)
    {
        await generateInvitationValidator.ValidateAndThrowAppAsync(input, cancellationToken);

        var userId = RequireUserId(currentUser);

        var user = await userRepository.GetByIdWithProfilesAsync(userId, asNoTracking: true, cancellationToken)
            ?? throw new NotFoundException(nameof(User), userId);

        if (user.TeacherProfile is null)
        {
            logger.LogWarning(
                "Invitation generation rejected; missing teacher profile. " +
                "RequestedByUserId={RequestedByUserId}, ClassId={ClassId}, Outcome={Outcome}",
                userId,
                classId,
                "Invitation.NotTeacher");
            throw new BadRequestException("Only teachers can generate class invitations.");
        }

        var classEntity = await classRepository.GetByIdAsync(classId, cancellationToken)
            ?? throw new NotFoundException(nameof(ClassEntity), classId);

        if (classEntity.TeacherId != user.TeacherProfile.TeacherId)
        {
            logger.LogWarning(
                "Invitation generation rejected; teacher does not own class. " +
                "RequestedByUserId={RequestedByUserId}, TeacherId={TeacherId}, ClassId={ClassId}, " +
                "OwnerTeacherId={OwnerTeacherId}, Outcome={Outcome}",
                userId,
                user.TeacherProfile.TeacherId,
                classId,
                classEntity.TeacherId,
                "Invitation.Forbidden");
            throw new ForbiddenException("You can only generate invitations for your own classes.");
        }

        var invitation = new ClassInvitation
        {
            ClassId = classId,
            InviteCode = await GenerateUniqueInviteCodeAsync(cancellationToken),
            InviteToken = await GenerateUniqueInviteTokenAsync(cancellationToken),
            MaxUses = input.MaxUses,
            UsedCount = 0,
            ExpiresAt = input.ExpiresAt,
            IsActive = true,
            CreatedByUserId = userId
        };

        await classRepository.AddInvitationAsync(invitation, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Invitation generated; RequestedByUserId={RequestedByUserId}, TeacherId={TeacherId}, " +
            "ClassId={ClassId}, InvitationId={InvitationId}, MaxUses={MaxUses}, HasExpiry={HasExpiry}",
            userId,
            user.TeacherProfile.TeacherId,
            classId,
            invitation.InvitationId,
            invitation.MaxUses,
            invitation.ExpiresAt is not null);

        return Map(invitation);
    }

    public async Task<ClassInvitationsListDto> GetInvitationsAsync(
        Guid classId,
        CancellationToken cancellationToken = default)
    {
        var classEntity = await EnsureTeacherOwnsClassAsync(classId, cancellationToken);
        var invitations = await classRepository.GetInvitationsForClassAsync(classId, cancellationToken);

        logger.LogInformation(
            "Class invitations loaded; RequestedByUserId={RequestedByUserId}, TeacherId={TeacherId}, " +
            "ClassId={ClassId}, InvitationCount={InvitationCount}",
            currentUser.UserId,
            classEntity.TeacherId,
            classEntity.ClassId,
            invitations.Count);

        return new ClassInvitationsListDto(
            classEntity.ClassId,
            classEntity.ClassName,
            invitations.Select(Map).ToList());
    }

    public async Task<ClassInvitationDto> UpdateInvitationAsync(
        Guid classId,
        Guid invitationId,
        UpdateClassInvitationInput input,
        CancellationToken cancellationToken = default)
    {
        await updateInvitationValidator.ValidateAndThrowAppAsync(input, cancellationToken);

        var classEntity = await EnsureTeacherOwnsClassAsync(classId, cancellationToken);
        var invitation = await classRepository.GetInvitationByIdAsync(
            classId,
            invitationId,
            cancellationToken)
            ?? throw new NotFoundException(nameof(ClassInvitation), invitationId);

        if (input.MaxUses is { } maxUses &&
            maxUses < invitation.UsedCount)
        {
            throw new BadRequestException(
                "MaxUses cannot be less than the invitation's used count.",
                "ClassInvitation.MaxUsesBelowUsedCount");
        }

        invitation.MaxUses = input.MaxUses;
        invitation.ExpiresAt = input.ExpiresAt;
        invitation.IsActive = input.IsActive;

        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Class invitation updated; RequestedByUserId={RequestedByUserId}, TeacherId={TeacherId}, " +
            "ClassId={ClassId}, InvitationId={InvitationId}, MaxUses={MaxUses}, UsedCount={UsedCount}, " +
            "HasExpiry={HasExpiry}, IsActive={IsActive}",
            currentUser.UserId,
            classEntity.TeacherId,
            classEntity.ClassId,
            invitation.InvitationId,
            invitation.MaxUses,
            invitation.UsedCount,
            invitation.ExpiresAt is not null,
            invitation.IsActive);

        return Map(invitation);
    }

    private async Task<string> GenerateUniqueInviteCodeAsync(CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < MaxGenerateAttempts; attempt++)
        {
            var code = tokenGenerator.GenerateNumericCode(InviteCodeLength);
            if (!await classRepository.InviteCodeExistsAsync(code, cancellationToken))
            {
                return code;
            }
        }

        throw new ConflictException("Could not generate a unique invitation code. Please try again.");
    }

    private async Task<string> GenerateUniqueInviteTokenAsync(CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < MaxGenerateAttempts; attempt++)
        {
            var token = tokenGenerator.GenerateToken(InviteTokenByteLength);
            if (!await classRepository.InviteTokenExistsAsync(token, cancellationToken))
            {
                return token;
            }
        }

        throw new ConflictException("Could not generate a unique invitation token. Please try again.");
    }

    private static Guid RequireUserId(ICurrentUser currentUser)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
        {
            throw new UnauthorizedException();
        }

        return currentUser.UserId.Value;
    }

    private ClassInvitationDto Map(ClassInvitation invitation)
        => new(
            invitation.InvitationId,
            invitation.ClassId,
            invitation.InviteCode,
            invitation.InviteToken,
            authLinkBuilder.BuildClassInvitationLink(invitation.InviteToken),
            invitation.MaxUses,
            invitation.UsedCount,
            invitation.ExpiresAt,
            invitation.IsActive,
            invitation.CreatedByUserId,
            invitation.CreatedAt);

    public async Task<JoinClassPreviewDto> PreviewJoinClassAsync(
        JoinClassInput input,
        CancellationToken cancellationToken = default)
    {
        await joinClassInputValidator.ValidateAndThrowAppAsync(input, cancellationToken);

        var userId = RequireUserId(currentUser);
        var user = await userRepository.GetByIdWithProfilesAsync(userId, asNoTracking: true, cancellationToken)
            ?? throw new NotFoundException(nameof(User), userId);

        if (user.StudentProfile is null)
        {
            throw new ForbiddenException("Only students can preview class invitations.");
        }

        var invitationValue = NormalizeInvitationValue(input.Invitation);
        var invitation = await classRepository.GetInvitationByCodeOrTokenAsync(invitationValue, cancellationToken)
            ?? throw new NotFoundException(nameof(ClassInvitation), invitationValue);

        EnsureInvitationCanBeUsed(invitation);

        var classEntity = invitation.Class
            ?? throw new NotFoundException(nameof(ClassEntity), invitation.ClassId);

        EnsureClassCanBeJoined(classEntity);

        var studentId = user.StudentProfile.StudentId;
        var existingEnrollment = await classRepository.GetEnrollmentAsync(
            classEntity.ClassId,
            studentId,
            cancellationToken);

        var previewStatus = existingEnrollment?.Status switch
        {
            var status when string.Equals(status, ClassStudentStatus.Active.ToString(), StringComparison.Ordinal) =>
                "AlreadyJoined",
            var status when string.Equals(status, ClassStudentStatus.Pending.ToString(), StringComparison.Ordinal) =>
                "Pending",
            _ => "Available"
        };

        var subject = classEntity.Subject
            ?? throw new NotFoundException("Class subject", classEntity.SubjectId);
        var teacher = classEntity.Teacher
            ?? throw new NotFoundException("Class teacher", classEntity.TeacherId);
        var teacherUser = teacher.User
            ?? throw new NotFoundException("Teacher user", teacher.UserId);

        logger.LogInformation(
            "Join class preview loaded; RequestedByUserId={RequestedByUserId}, StudentId={StudentId}, " +
            "ClassId={ClassId}, InvitationId={InvitationId}, PreviewStatus={PreviewStatus}",
            userId,
            studentId,
            classEntity.ClassId,
            invitation.InvitationId,
            previewStatus);

        return new JoinClassPreviewDto(
            classEntity.ClassId,
            classEntity.ClassName,
            subject.SubjectName,
            classEntity.GradeLevel,
            teacherUser.FullName,
            classEntity.ImageUrl,
            classEntity.ClassSettings?.RequireStudentApproval == true,
            previewStatus);
    }

    public async Task<JoinClassResultDto> JoinClassAsync(
        JoinClassInput input,
        CancellationToken cancellationToken = default)
    {
        await joinClassInputValidator.ValidateAndThrowAppAsync(input, cancellationToken);

        var userId = RequireUserId(currentUser);
        var invitationFingerprint = GetInvitationFingerprint(input.Invitation.Trim());

        logger.LogInformation(
            "Join class requested; RequestedByUserId={RequestedByUserId}, InvitationFingerprint={InvitationFingerprint}",
            userId,
            invitationFingerprint);

        var user = await userRepository.GetByIdWithProfilesAsync(userId, asNoTracking: true, cancellationToken)
            ?? throw new NotFoundException(nameof(User), userId);

        if (user.StudentProfile is null)
        {
            logger.LogWarning(
                "Join class rejected because current user has no student profile; " +
                "RequestedByUserId={RequestedByUserId}, RoleName={RoleName}, InvitationFingerprint={InvitationFingerprint}",
                userId,
                user.Role?.RoleName,
                invitationFingerprint);

            throw new ForbiddenException("Only students can join classes.");
        }

        var invitationValue = NormalizeInvitationValue(input.Invitation);
        var invitation = await classRepository.GetInvitationByCodeOrTokenAsync(invitationValue, cancellationToken)
            ?? throw new NotFoundException(nameof(ClassInvitation), invitationValue);

        logger.LogInformation(
            "Join class invitation resolved; RequestedByUserId={RequestedByUserId}, StudentId={StudentId}, " +
            "InvitationId={InvitationId}, ClassId={ClassId}, IsActive={IsActive}, UsedCount={UsedCount}, " +
            "MaxUses={MaxUses}, ExpiresAt={ExpiresAt}, HasLoadedClass={HasLoadedClass}, InvitationFingerprint={InvitationFingerprint}",
            userId,
            user.StudentProfile.StudentId,
            invitation.InvitationId,
            invitation.ClassId,
            invitation.IsActive,
            invitation.UsedCount,
            invitation.MaxUses,
            invitation.ExpiresAt,
            invitation.Class is not null,
            invitationFingerprint);

        EnsureInvitationCanBeUsed(invitation);

        var classEntity = invitation.Class
            ?? throw new NotFoundException(nameof(ClassEntity), invitation.ClassId);

        EnsureClassCanBeJoined(classEntity);

        await classRepository.LockClassesForUpdateAsync([classEntity.ClassId], cancellationToken);

        var studentId = user.StudentProfile.StudentId;
        var existingEnrollment = await classRepository.GetEnrollmentForUpdateAsync(
            classEntity.ClassId,
            studentId,
            cancellationToken);

        if (existingEnrollment is not null)
        {
            if (string.Equals(
                existingEnrollment.Status,
                ClassStudentStatus.Pending.ToString(),
                StringComparison.Ordinal))
            {
                logger.LogInformation(
                    "Join class returned existing pending enrollment; RequestedByUserId={RequestedByUserId}, " +
                    "StudentId={StudentId}, ClassId={ClassId}, ClassStudentId={ClassStudentId}, InvitationId={InvitationId}",
                    userId,
                    studentId,
                    classEntity.ClassId,
                    existingEnrollment.ClassStudentId,
                    invitation.InvitationId);

                return new JoinClassResultDto(
                    classEntity.ClassId,
                    existingEnrollment.ClassStudentId,
                    studentId,
                    classEntity.ClassName,
                    existingEnrollment.Status,
                    existingEnrollment.JoinedAt);
            }

            if (string.Equals(
                existingEnrollment.Status,
                ClassStudentStatus.Active.ToString(),
                StringComparison.Ordinal)
                || !CanRestoreEnrollment(existingEnrollment.Status))
            {
                logger.LogWarning(
                    "Join class rejected because enrollment already exists; RequestedByUserId={RequestedByUserId}, " +
                    "StudentId={StudentId}, ClassId={ClassId}, InvitationId={InvitationId}, EnrollmentStatus={EnrollmentStatus}",
                    userId,
                    studentId,
                    classEntity.ClassId,
                    invitation.InvitationId,
                    existingEnrollment.Status);

                throw new ConflictException(
                    "You have already joined this class.",
                    "ClassStudent.AlreadyJoined");
            }
        }

        var joinedAt = dateTime.UtcNow;
        var enrollmentStatus = classEntity.ClassSettings?.RequireStudentApproval == true
            ? ClassStudentStatus.Pending
            : ClassStudentStatus.Active;
        ClassStudent enrollment;
        if (existingEnrollment is null)
        {
            enrollment = new ClassStudent
            {
                ClassId = classEntity.ClassId,
                StudentId = studentId,
                JoinedAt = joinedAt,
                Status = enrollmentStatus.ToString()
            };
            await classRepository.AddEnrollmentAsync(enrollment, cancellationToken);
        }
        else
        {
            enrollment = existingEnrollment;
            PrepareReEnrollment(enrollment, joinedAt);
            enrollment.Status = enrollmentStatus.ToString();
        }

        invitation.UsedCount++;

        logger.LogInformation(
            "Join class enrollment prepared; RequestedByUserId={RequestedByUserId}, StudentId={StudentId}, " +
            "ClassId={ClassId}, ClassStudentId={ClassStudentId}, InvitationId={InvitationId}, NewUsedCount={NewUsedCount}, " +
            "RequireStudentApproval={RequireStudentApproval}, EnrollmentStatus={EnrollmentStatus}",
            userId,
            studentId,
            classEntity.ClassId,
            enrollment.ClassStudentId,
            invitation.InvitationId,
            invitation.UsedCount,
            classEntity.ClassSettings?.RequireStudentApproval == true,
            enrollment.Status);

        if (enrollmentStatus == ClassStudentStatus.Pending)
        {
            var teacherUserId = classEntity.Teacher?.UserId;
            if (teacherUserId is Guid resolvedTeacherUserId)
            {
                await notificationOutboxWriter.EnqueueAsync(
                    NotificationEvents.MembershipRequested(
                        enrollment.ClassStudentId,
                        classEntity.ClassId,
                        classEntity.ClassName,
                        resolvedTeacherUserId),
                    cancellationToken);
            }
        }
        else
        {
            await communicationService.OnStudentBecameActiveAsync(
                classEntity.ClassId,
                userId,
                enrollment.ClassStudentId,
                cancellationToken);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Student join class request completed; RequestedByUserId={RequestedByUserId}, StudentId={StudentId}, " +
            "ClassId={ClassId}, InvitationId={InvitationId}, EnrollmentStatus={EnrollmentStatus}",
            userId,
            studentId,
            classEntity.ClassId,
            invitation.InvitationId,
            enrollment.Status);

        return new JoinClassResultDto(
            classEntity.ClassId,
            enrollment.ClassStudentId,
            studentId,
            classEntity.ClassName,
            enrollment.Status,
            joinedAt);
    }

    public async Task<LeaveClassResultDto> LeaveClassAsync(
        Guid classId,
        CancellationToken cancellationToken = default)
    {
        var userId = RequireUserId(currentUser);
        var user = await userRepository.GetByIdWithProfilesAsync(userId, asNoTracking: true, cancellationToken)
            ?? throw new NotFoundException(nameof(User), userId);

        if (user.StudentProfile is null)
        {
            throw new ForbiddenException("Only students can leave classes.");
        }

        await classRepository.LockClassesForUpdateAsync([classId], cancellationToken);

        var classEntity = await classRepository.GetByIdWithSettingsAsync(classId, cancellationToken)
            ?? throw new NotFoundException(nameof(ClassEntity), classId);

        var studentId = user.StudentProfile.StudentId;
        var enrollment = await classRepository.GetEnrollmentForUpdateAsync(
            classId,
            studentId,
            cancellationToken)
            ?? throw new NotFoundException("Class student enrollment", studentId);

        if (string.Equals(enrollment.Status, ClassStudentStatus.Left.ToString(), StringComparison.Ordinal))
        {
            throw new ConflictException(
                "You have already left this class.",
                "ClassStudent.AlreadyLeft");
        }

        if (!string.Equals(enrollment.Status, ClassStudentStatus.Active.ToString(), StringComparison.Ordinal))
        {
            throw new ConflictException(
                "Only active students can leave the class.",
                "ClassStudent.NotActive");
        }

        if (classEntity.ClassSettings?.AllowStudentLeave == false)
        {
            throw new ConflictException(
                "This class does not allow students to leave on their own.",
                "ClassStudent.LeaveNotAllowed");
        }

        var leftAt = dateTime.UtcNow;
        enrollment.Status = ClassStudentStatus.Left.ToString();
        enrollment.TuitionEndDate = DateOnly.FromDateTime(dateTime.UtcNow.AddHours(7));

        await communicationService.OnStudentLeftAsync(classEntity.ClassId, userId, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Student left class; RequestedByUserId={RequestedByUserId}, StudentId={StudentId}, " +
            "ClassId={ClassId}, ClassStudentId={ClassStudentId}, EnrollmentStatus={EnrollmentStatus}",
            userId,
            studentId,
            classEntity.ClassId,
            enrollment.ClassStudentId,
            enrollment.Status);

        return new LeaveClassResultDto(
            classEntity.ClassId,
            enrollment.StudentId,
            enrollment.ClassStudentId,
            enrollment.Status,
            leftAt);
    }

    /// <summary>
    /// Call before changing the status of a reused enrollment. JoinedAt is where the student's history
    /// in the class starts (scores, assessments, attendance are read from it), so a returning member keeps it.
    /// The new stint is recorded in TuitionStartDate, so the time away is not billed.
    /// </summary>
    private static void PrepareReEnrollment(ClassStudent enrollment, DateTime now)
    {
        // A rejected re-join request still carries the TuitionStartDate of an earlier return.
        var wasMember = enrollment.Status == ClassStudentStatus.Left.ToString()
            || enrollment.Status == ClassStudentStatus.Removed.ToString()
            || enrollment.TuitionStartDate is not null;
        if (!wasMember)
        {
            enrollment.JoinedAt = now;
        }

        enrollment.TuitionStartDate = wasMember ? DateOnly.FromDateTime(now.AddHours(7)) : null;
        enrollment.TuitionEndDate = null;
    }

    private static bool CanRestoreEnrollment(string? status)
        => string.Equals(status, ClassStudentStatus.Left.ToString(), StringComparison.Ordinal)
            || string.Equals(status, ClassStudentStatus.Removed.ToString(), StringComparison.Ordinal)
            || string.Equals(status, ClassStudentStatus.Rejected.ToString(), StringComparison.Ordinal);

    private void EnsureInvitationCanBeUsed(ClassInvitation invitation)
    {
        if (!invitation.IsActive)
        {
            throw new BadRequestException(
                "Invitation is inactive.",
                "ClassInvitation.Inactive");
        }

        if (invitation.ExpiresAt is { } expiresAt && expiresAt <= dateTime.UtcNow)
        {
            throw new BadRequestException(
                "Invitation has expired.",
                "ClassInvitation.Expired");
        }

        if (invitation.MaxUses is { } maxUses && invitation.UsedCount >= maxUses)
        {
            throw new BadRequestException(
                "Invitation usage limit has been reached.",
                "ClassInvitation.MaxUsesReached");
        }
    }

    private static void EnsureClassCanBeJoined(ClassEntity classEntity)
    {
        if (!string.Equals(classEntity.Status, ClassStatus.Active.ToString(), StringComparison.Ordinal))
        {
            throw new BadRequestException(
                "Only active classes can be joined.",
                "Class.NotActive");
        }
    }

    private static string GetInvitationFingerprint(string invitation)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(invitation));
        return Convert.ToHexString(hash.AsSpan(0, 8));
    }

    private static string NormalizeInvitationValue(string invitation)
    {
        var value = invitation.Trim();
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri))
        {
            return value;
        }

        var query = uri.Query;
        if (string.IsNullOrWhiteSpace(query))
        {
            return value;
        }

        var parameters = query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries);
        foreach (var parameter in parameters)
        {
            var parts = parameter.Split('=', 2);
            if (parts.Length == 2 &&
                parts[0].Equals("token", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(parts[1]))
            {
                return Uri.UnescapeDataString(parts[1].Replace("+", " "));
            }
        }

        return value;
    }

    public async Task<ClassSettingsDetailDto> GetClassSettingsAsync(
        Guid classId,
        CancellationToken cancellationToken = default)
    {
        var (classEntity, teacherProfile) = await EnsureTeacherOwnsClassWithDetailsAsync(classId, cancellationToken);
        var result = MapToClassSettingsDetailDto(classEntity);

        logger.LogInformation(
            "Class settings loaded; RequestedByUserId={RequestedByUserId}, TeacherId={TeacherId}, ClassId={ClassId}, " +
            "SessionDurationMinutes={SessionDurationMinutes}",
            currentUser.UserId,
            teacherProfile.TeacherId,
            classId,
            result.Settings.SessionDurationMinutes);

        return result;
    }

    public async Task<ClassSettingsDetailDto> UpdateClassSettingsAsync(
        Guid classId,
        UpdateClassSettingsInput input,
        CancellationToken cancellationToken = default)
    {
        await updateClassSettingsInputValidator.ValidateAndThrowAppAsync(input, cancellationToken);

        await using var settingsTransaction = await unitOfWork.BeginTransactionAsync(cancellationToken);
        await classRepository.LockClassesForUpdateAsync([classId], cancellationToken);
        var (classEntity, teacherProfile) = await EnsureTeacherOwnsClassWithDetailsAsync(classId, cancellationToken);
        if (tuitionService is not null && (classEntity.FeeType == "PerSession" || input.FeeType == "PerSession"))
            await tuitionService.ListAsync(classId, cancellationToken);

        var trimmedClassName = input.ClassName.Trim();
        var normalizedClassName = ClassNameNormalizer.Normalize(trimmedClassName);
        ClassGradeLevels.TryParse(input.GradeLevel.Trim(), out var parsedGradeLevel);

        if (!string.Equals(classEntity.NormalizedClassName, normalizedClassName, StringComparison.Ordinal))
        {
            var duplicateClassName = await classRepository.ExistsByTeacherAndNormalizedNameAsync(
                teacherProfile.TeacherId,
                normalizedClassName,
                cancellationToken);

            if (duplicateClassName)
            {
                var classNameFingerprint = GetClassNameFingerprint(normalizedClassName);
                logger.LogWarning(
                    "Class settings update rejected because teacher already has a class with the same name; " +
                    "RequestedByUserId={RequestedByUserId}, TeacherId={TeacherId}, ClassId={ClassId}, " +
                    "ClassNameFingerprint={ClassNameFingerprint}, Outcome={Outcome}",
                    currentUser.UserId,
                    teacherProfile.TeacherId,
                    classId,
                    classNameFingerprint,
                    DuplicateClassNameCode);

                throw new ConflictException(
                    "You already have a class with this name.",
                    DuplicateClassNameCode);
            }
        }

        classEntity.ClassName = trimmedClassName;
        classEntity.NormalizedClassName = normalizedClassName;
        classEntity.ImageUrl = string.IsNullOrWhiteSpace(input.ImageUrl) ? null : input.ImageUrl.Trim();
        classEntity.GradeLevel = parsedGradeLevel.ToStorageValue();
        classEntity.Description = string.IsNullOrWhiteSpace(input.Description) ? null : input.Description.Trim();
        classEntity.FeeType = input.FeeType.Trim();
        classEntity.FeeAmount = input.FeeAmount;
        var completedStatus = ClassStatus.Completed.ToString();
        var becameCompleted = !string.Equals(classEntity.Status, completedStatus, StringComparison.Ordinal)
            && string.Equals(input.Status.Trim(), completedStatus, StringComparison.Ordinal);
        classEntity.Status = input.Status.Trim();
        if (becameCompleted)
        {
            // Báo cho học sinh đang học trong lớp qua chuông thông báo; giáo viên không nhận.
            var studentUserIds = await classRepository.GetActiveStudentUserIdsForClassAsync(classId, cancellationToken);
            await notificationOutboxWriter.EnqueueAsync(
                NotificationEvents.ClassCompleted(classId, trimmedClassName, dateTime.UtcNow, studentUserIds ?? []),
                cancellationToken);
        }

        if (classEntity.ClassSettings is null)
        {
            classEntity.ClassSettings = new ClassSettings
            {
                ClassId = classEntity.ClassId
            };
        }

        classEntity.ClassSettings.RequireStudentApproval = input.Settings.RequireStudentApproval;
        classEntity.ClassSettings.AllowStudentLeave = input.Settings.AllowStudentLeave;
        classEntity.ClassSettings.AllowFeedActivity = input.Settings.AllowFeedActivity;
        classEntity.ClassSettings.SessionDurationMinutes = input.Settings.SessionDurationMinutes;
        classEntity.ClassSettings.TuitionCycleMonths = input.Settings.TuitionCycleMonths;
        classEntity.ClassSettings.TuitionStartMonth = input.Settings.TuitionStartMonth;
        var perSessionPricing = input.FeeType == "PerSession";
        classEntity.ClassSettings.TuitionStartDate = input.FeeType is "Monthly" or "PerSession" ? input.Settings.TuitionStartDate : null;
        classEntity.ClassSettings.TuitionEndDate = input.FeeType == "Monthly" ? input.Settings.TuitionEndDate : null;
        classEntity.ClassSettings.TuitionCycleSessions = input.Settings.TuitionCycleSessions;
        if (perSessionPricing && input.Settings.TuitionStartDate is DateOnly periodStart)
            classEntity.ClassSettings.TuitionEffectiveFrom = DateTime.SpecifyKind(periodStart.ToDateTime(TimeOnly.MinValue).AddHours(-7), DateTimeKind.Utc);
        else if (perSessionPricing && !classEntity.ClassSettings.TuitionPerSessionPricing)
            classEntity.ClassSettings.TuitionEffectiveFrom = DateTime.SpecifyKind(dateTime.UtcNow.AddHours(7).Date.AddHours(-7), DateTimeKind.Utc);
        classEntity.ClassSettings.TuitionPerSessionPricing = perSessionPricing;

        await unitOfWork.SaveChangesAsync(cancellationToken);
        if (tuitionService is not null) await tuitionService.ListAsync(classId, cancellationToken);
        if (settingsTransaction is not null) await settingsTransaction.CommitAsync(cancellationToken);

        logger.LogInformation(
            "Class settings updated; RequestedByUserId={RequestedByUserId}, TeacherId={TeacherId}, ClassId={ClassId}, " +
            "GradeLevel={GradeLevel}, FeeType={FeeType}, Status={Status}, " +
            "RequireStudentApproval={RequireStudentApproval}, AllowStudentLeave={AllowStudentLeave}, " +
            "AllowFeedActivity={AllowFeedActivity}, " +
            "SessionDurationMinutes={SessionDurationMinutes}",
            currentUser.UserId,
            teacherProfile.TeacherId,
            classEntity.ClassId,
            classEntity.GradeLevel,
            classEntity.FeeType,
            classEntity.Status,
            classEntity.ClassSettings.RequireStudentApproval,
            classEntity.ClassSettings.AllowStudentLeave,
            classEntity.ClassSettings.AllowFeedActivity,
            classEntity.ClassSettings.SessionDurationMinutes);

        return MapToClassSettingsDetailDto(classEntity);
    }

    public async Task DeleteClassAsync(
        Guid classId,
        CancellationToken cancellationToken = default)
    {
        var classEntity = await EnsureTeacherOwnsClassAsync(classId, cancellationToken);

        classEntity.IsDeleted = true;

        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Class soft deleted for ClassId {ClassId} by TeacherId {TeacherId}",
            classEntity.ClassId,
            classEntity.TeacherId);
    }

    private async Task<(ClassEntity Class, TeacherProfile Teacher)> EnsureTeacherOwnsClassWithDetailsAsync(
        Guid classId,
        CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
        {
            throw new UnauthorizedException();
        }

        var userId = currentUser.UserId.Value;
        var user = await userRepository.GetByIdWithProfilesAsync(userId, asNoTracking: true, cancellationToken)
            ?? throw new NotFoundException("User", userId);

        if (user.TeacherProfile is null)
        {
            logger.LogWarning(
                "Class settings access denied; missing teacher profile. RequestedByUserId={RequestedByUserId}, ClassId={ClassId}",
                userId,
                classId);
            throw new ForbiddenException("Only teachers can access class settings.");
        }

        var classEntity = await classRepository.GetByIdWithDetailsAsync(classId, cancellationToken)
            ?? throw new NotFoundException(nameof(ClassEntity), classId);

        if (classEntity.TeacherId != user.TeacherProfile.TeacherId)
        {
            logger.LogWarning(
                "Class settings access denied; teacher does not own class. " +
                "RequestedByUserId={RequestedByUserId}, TeacherId={TeacherId}, ClassId={ClassId}, OwnerTeacherId={OwnerTeacherId}",
                userId,
                user.TeacherProfile.TeacherId,
                classId,
                classEntity.TeacherId);
            throw new ForbiddenException("You can only manage settings for your own classes.");
        }

        return (classEntity, user.TeacherProfile);
    }

    private static ClassSettingsDetailDto MapToClassSettingsDetailDto(ClassEntity classEntity)
    {
        var subject = classEntity.Subject
            ?? throw new NotFoundException("Class subject", classEntity.SubjectId);

        var settings = classEntity.ClassSettings ?? new ClassSettings
        {
            ClassId = classEntity.ClassId,
            RequireStudentApproval = false,
            AllowStudentLeave = true,
            AllowFeedActivity = true,
            SessionDurationMinutes = TeachingScheduleDefaults.DefaultSessionDurationMinutes
        };

        var gradeLevelContractValue = ClassGradeLevels.TryParse(classEntity.GradeLevel, out var parsedGradeLevel)
            ? parsedGradeLevel.ToContractValue()
            : classEntity.GradeLevel;

        return new ClassSettingsDetailDto(
            ClassId: classEntity.ClassId,
            ClassName: classEntity.ClassName,
            ImageUrl: classEntity.ImageUrl,
            Subject: new SubjectSummaryDto(subject.SubjectId, subject.SubjectName),
            GradeLevel: gradeLevelContractValue,
            Description: classEntity.Description,
            FeeType: classEntity.FeeType,
            FeeAmount: classEntity.FeeAmount,
            Status: classEntity.Status,
            Settings: new ClassSettingsDto(
                settings.RequireStudentApproval,
                settings.AllowStudentLeave,
                settings.AllowFeedActivity,
                settings.SessionDurationMinutes, settings.TuitionCycleMonths, settings.TuitionStartMonth, settings.TuitionCycleSessions, settings.TuitionPerSessionPricing,
                settings.TuitionStartDate, settings.TuitionEndDate, settings.TuitionEffectiveFrom));
    }

    public async Task<ClassMembersDto> GetClassMembersAsync(
        Guid classId,
        CancellationToken cancellationToken = default)
    {
        await EnsureClassParticipantAsync(classId, cancellationToken);

        var classEntity = await classRepository.GetByIdWithDetailsAsync(classId, cancellationToken)
            ?? throw new NotFoundException(nameof(ClassEntity), classId);

        var (activeEnrollments, totalCount) = await classRepository.GetEnrollmentsForClassAsync(
            classId,
            status: ClassStudentStatus.Active.ToString(),
            statuses: null,
            search: null,
            skip: 0,
            take: int.MaxValue,
            sortBy: null,
            sortDirection: null,
            cancellationToken);

        var teacherUser = classEntity.Teacher.User
            ?? throw new NotFoundException("Teacher user", classEntity.Teacher.UserId);

        var teacherDto = new ClassMemberTeacherDto(
            TeacherId: classEntity.Teacher.TeacherId,
            UserId: teacherUser.UserId,
            FullName: teacherUser.FullName,
            AvatarUrl: teacherUser.AvatarUrl);

        var studentDtos = activeEnrollments
            .Select(e => new ClassMemberStudentDto(
                StudentId: e.StudentId,
                UserId: e.Student.User.UserId,
                FullName: e.Student.User.FullName,
                AvatarUrl: e.Student.User.AvatarUrl,
                JoinedAt: e.JoinedAt))
            .ToList();

        logger.LogInformation(
            "Class members loaded; RequestedByUserId={RequestedByUserId}, ClassId={ClassId}, StudentCount={StudentCount}",
            currentUser.UserId,
            classId,
            studentDtos.Count);

        return new ClassMembersDto(
            ClassId: classEntity.ClassId,
            ClassName: classEntity.ClassName,
            Teacher: teacherDto,
            Students: studentDtos,
            TotalStudents: totalCount);
    }

    public async Task<ClassGradesDto> GetClassGradesAsync(
        Guid classId,
        CancellationToken cancellationToken = default)
    {
        var (classEntity, userId) = await EnsureClassParticipantAsync(classId, cancellationToken);

        var user = await userRepository.GetByIdWithProfilesAsync(userId, asNoTracking: true, cancellationToken)
            ?? throw new NotFoundException("User", userId);

        var isTeacher = user.TeacherProfile is not null && classEntity.TeacherId == user.TeacherProfile.TeacherId;

        var (activeEnrollments, _) = await classRepository.GetEnrollmentsForClassAsync(
            classId,
            status: ClassStudentStatus.Active.ToString(),
            statuses: null,
            search: null,
            skip: 0,
            take: int.MaxValue,
            sortBy: null,
            sortDirection: null,
            cancellationToken);

        var unavailable = new AvailabilityStubDto(Available: false);

        IReadOnlyList<ClassStudentGradeSummaryDto> grades;
        if (isTeacher)
        {
            grades = activeEnrollments
                .Select(e => new ClassStudentGradeSummaryDto(
                    StudentId: e.StudentId,
                    StudentName: e.Student.User.FullName,
                    GradesSummary: unavailable))
                .ToList();
        }
        else
        {
            var studentId = user.StudentProfile!.StudentId;
            var myEnrollment = activeEnrollments.FirstOrDefault(e => e.StudentId == studentId);
            grades = myEnrollment is not null
                ? [new ClassStudentGradeSummaryDto(studentId, myEnrollment.Student.User.FullName, unavailable)]
                : [];
        }

        logger.LogInformation(
            "Class grades loaded; RequestedByUserId={RequestedByUserId}, ClassId={ClassId}, IsTeacher={IsTeacher}",
            userId,
            classId,
            isTeacher);

        return new ClassGradesDto(
            ClassId: classEntity.ClassId,
            ClassName: classEntity.ClassName,
            Grades: grades);
    }

    public async Task<RemoveStudentFromClassResultDto> RemoveStudentFromClassAsync(
        Guid classId,
        Guid studentId,
        CancellationToken cancellationToken = default)
    {
        var classEntity = await EnsureTeacherOwnsClassAsync(classId, cancellationToken);
        await classRepository.LockClassesForUpdateAsync([classId], cancellationToken);

        var enrollment = await classRepository.GetEnrollmentForUpdateAsync(
            classId,
            studentId,
            cancellationToken)
            ?? throw new NotFoundException("Class student enrollment", studentId);

        if (string.Equals(enrollment.Status, ClassStudentStatus.Removed.ToString(), StringComparison.Ordinal))
        {
            throw new ConflictException(
                "Student is already removed from this class.",
                "ClassStudent.AlreadyRemoved");
        }

        if (!string.Equals(enrollment.Status, ClassStudentStatus.Active.ToString(), StringComparison.Ordinal))
        {
            throw new ConflictException(
                "Only active students can be removed from the class.",
                "ClassStudent.NotActive");
        }

        var removedAt = dateTime.UtcNow;
        enrollment.Status = ClassStudentStatus.Removed.ToString();
        enrollment.TuitionEndDate = DateOnly.FromDateTime(dateTime.UtcNow.AddHours(7));

        var removedUserId = enrollment.Student?.UserId;
        if (removedUserId is Guid studentUserId)
        {
            await communicationService.OnStudentRemovedAsync(
                classEntity.ClassId,
                studentUserId,
                cancellationToken);
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);

        logger.LogInformation(
            "Student removed from class; RequestedByUserId={RequestedByUserId}, TeacherId={TeacherId}, " +
            "ClassId={ClassId}, StudentId={StudentId}, ClassStudentId={ClassStudentId}, EnrollmentStatus={EnrollmentStatus}",
            currentUser.UserId,
            classEntity.TeacherId,
            classEntity.ClassId,
            enrollment.StudentId,
            enrollment.ClassStudentId,
            enrollment.Status);

        return new RemoveStudentFromClassResultDto(
            classEntity.ClassId,
            enrollment.StudentId,
            enrollment.ClassStudentId,
            enrollment.Status,
            removedAt);
    }
}
