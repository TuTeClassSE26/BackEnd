using System.Security.Cryptography;
using System.Text;
using FluentValidation;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.Validation;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Classes.Models;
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
    ISecureTokenGenerator tokenGenerator,
    IAuthLinkBuilder authLinkBuilder,
    ILogger<ClassService> logger) : IClassService
{
    private const long MaxClassImageSizeBytes = 5 * 1024 * 1024; // 5 MB
    private const string DuplicateClassNameCode = "Class.DuplicateName";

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
                AllowStudentViewGrades = settingsInput.AllowStudentViewGrades,
                AllowFeedActivity = settingsInput.AllowFeedActivity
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
            "AllowStudentViewGrades={AllowStudentViewGrades}, AllowFeedActivity={AllowFeedActivity}",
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
            classEntity.ClassSettings.AllowStudentViewGrades,
            classEntity.ClassSettings.AllowFeedActivity);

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
                settings.AllowStudentViewGrades,
                settings.AllowFeedActivity),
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

        var studentId = user.StudentProfile.StudentId;
        var enrollments = await classRepository.GetActiveEnrollmentsForStudentAsync(studentId, cancellationToken);

        if (enrollments.Count == 0)
        {
            logger.LogInformation("Student {StudentId} has no active class enrollments.", studentId);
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
            selected = enrollments[0];
        }

        var classDtos = enrollments.Select(MapEnrollment).ToList();
        var overview = MapOverview(selected);

        return new StudentClassOverviewDto(
            SelectedClassId: selected.ClassId,
            Classes: classDtos,
            Overview: overview);
    }

    private static StudentEnrolledClassDto MapEnrollment(ClassStudent enrollment)
    {
        var cls = enrollment.Class;
        return new StudentEnrolledClassDto(
            ClassId: cls.ClassId,
            ClassName: cls.ClassName,
            SubjectName: cls.Subject.SubjectName,
            GradeLevel: cls.GradeLevel,
            TeacherDisplayName: cls.Teacher.User.FullName,
            EnrollmentStatus: ClassStudentStatus.Active.ToString());
    }

    private static StudentClassOverviewDetailDto MapOverview(ClassStudent enrollment)
    {
        var cls = enrollment.Class;
        var unavailable = new AvailabilityStubDto(Available: false);

        return new StudentClassOverviewDetailDto(
            ClassId: cls.ClassId,
            ClassName: cls.ClassName,
            SubjectName: cls.Subject.SubjectName,
            GradeLevel: cls.GradeLevel,
            TeacherDisplayName: cls.Teacher.User.FullName,
            Kpis: new StudentOverviewKpisDto(
                Grades: unavailable,
                Tuition: unavailable,
                NextDueAssignment: unavailable,
                NextSession: unavailable,
                Attendance: unavailable),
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
            throw new BadRequestException("Only teachers can generate class invitations.");
        }

        var classEntity = await classRepository.GetByIdAsync(classId, cancellationToken)
            ?? throw new NotFoundException(nameof(ClassEntity), classId);

        if (classEntity.TeacherId != user.TeacherProfile.TeacherId)
        {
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
            "Generated invitation {InvitationId} for class {ClassId} by user {UserId}",
            invitation.InvitationId,
            classId,
            userId);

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
}
