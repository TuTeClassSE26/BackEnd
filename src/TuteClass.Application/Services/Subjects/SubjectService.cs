using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Admin.Models;
using TuteClass.Application.Services.Subjects.Models;
using TuteClass.Domain.Entities.Subjects;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Subjects;

public sealed partial class SubjectService(
    ISubjectRepository subjectRepository,
    IUserRepository userRepository,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser,
    IDateTime clock
) : ISubjectService
{
    private const int MaxSubjectNameLength = 255;

    public async Task<IReadOnlyList<SubjectDto>> GetAllActiveAsync(CancellationToken cancellationToken = default)
    {
        var entities = await subjectRepository.GetAllActiveAsync(cancellationToken);
        return entities.Select(ToDto).ToList();
    }

    public async Task<AdminPagedResult<SubjectDto>> GetPagedSubjectsAsync(
        int page,
        int pageSize,
        string? search,
        string? status,
        CancellationToken cancellationToken = default)
    {
        AdminPaging.EnsureValid(page, pageSize);

        var (subjects, totalCount) = await subjectRepository.GetPagedSubjectsAsync(page, pageSize, search, status, cancellationToken);
        return AdminPagedResult<SubjectDto>.Create(subjects.Select(ToDto).ToList(), totalCount, page, pageSize);
    }

    public async Task<SubjectDto> CreateSubjectAsync(CreateSubjectInput input, CancellationToken cancellationToken = default)
    {
        var name = RequireSubjectName(input.SubjectName);
        var normalized = NormalizeName(name);
        var status = string.IsNullOrWhiteSpace(input.Status) ? SubjectStatus.Active : ParseSubjectStatus(input.Status);

        if (await subjectRepository.GetByNormalizedNameAsync(normalized, cancellationToken) != null)
            throw new ConflictException($"Môn học '{name}' đã tồn tại trong hệ thống.");

        var subject = new Subject
        {
            SubjectId = Guid.NewGuid(),
            SubjectName = name,
            NormalizedName = normalized,
            Description = input.Description,
            Status = status.ToString(),
            CreatedByUserId = currentUser.UserId,
            CreatedAt = clock.UtcNow
        };

        subjectRepository.Add(subject);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return ToDto(subject);
    }

    public async Task<SubjectDto?> UpdateSubjectAsync(Guid subjectId, UpdateSubjectInput input, CancellationToken cancellationToken = default)
    {
        var name = RequireSubjectName(input.SubjectName);
        var normalized = NormalizeName(name);
        var status = ParseSubjectStatus(input.Status);

        var subject = await subjectRepository.GetByIdAsync(subjectId, cancellationToken);
        if (subject == null)
            return null;

        if (subject.NormalizedName != normalized)
        {
            var duplicate = await subjectRepository.GetByNormalizedNameAsync(normalized, cancellationToken);
            if (duplicate != null && duplicate.SubjectId != subjectId)
                throw new ConflictException($"Môn học '{name}' đã tồn tại trong hệ thống.");
        }

        subject.SubjectName = name;
        subject.NormalizedName = normalized;
        subject.Description = input.Description;
        subject.Status = status.ToString();
        subject.UpdatedAt = clock.UtcNow;

        await unitOfWork.SaveChangesAsync(cancellationToken);

        return ToDto(subject);
    }

    public async Task<bool> DeleteSubjectAsync(Guid subjectId, CancellationToken cancellationToken = default)
    {
        var subject = await subjectRepository.GetByIdAsync(subjectId, cancellationToken);
        if (subject == null)
            return false;

        var classCount = await subjectRepository.CountClassesAsync(subjectId, cancellationToken);
        if (classCount > 0)
        {
            throw new ConflictException(
                $"Môn học đang được dùng bởi {classCount} lớp học. Hãy chuyển sang trạng thái Inactive thay vì xoá.",
                "SubjectInUse");
        }

        subject.IsDeleted = true;
        subject.DeletedAt = clock.UtcNow;
        subject.DeletedByUserId = currentUser.UserId;

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<AdminPagedResult<SubjectRequestDto>> GetSubjectRequestsAsync(
        int page,
        int pageSize,
        string? status,
        CancellationToken cancellationToken = default)
    {
        AdminPaging.EnsureValid(page, pageSize);

        var (requests, totalCount) = await subjectRepository.GetSubjectRequestsAsync(page, pageSize, status, cancellationToken);

        var dtos = requests.Select(r => ToDto(
            r,
            r.RequestedByTeacher?.User?.FullName ?? "Giáo viên",
            r.RequestedByTeacher?.User?.Email ?? "N/A",
            r.ReviewedByAdmin?.FullName)).ToList();

        return AdminPagedResult<SubjectRequestDto>.Create(dtos, totalCount, page, pageSize);
    }

    public async Task<SubjectRequestDto> CreateSubjectRequestAsync(CreateSubjectRequestInput input, CancellationToken cancellationToken = default)
    {
        var userId = currentUser.UserId ?? throw new UnauthorizedException("Cần đăng nhập để gửi yêu cầu tạo môn.");
        var teacher = await userRepository.GetTeacherProfileByUserIdAsync(userId, cancellationToken)
            ?? throw new ForbiddenException("Chỉ giáo viên mới có thể gửi yêu cầu tạo môn học.");

        var name = RequireSubjectName(input.SubjectName);
        var normalized = NormalizeName(name);

        if (await subjectRepository.GetByNormalizedNameAsync(normalized, cancellationToken) != null)
            throw new ConflictException($"Môn học '{name}' đã tồn tại trong hệ thống.");

        if (await subjectRepository.HasPendingSubjectRequestAsync(teacher.TeacherId, normalized, cancellationToken))
            throw new ConflictException($"Bạn đã gửi yêu cầu tạo môn '{name}' và đang chờ duyệt.");

        var request = new SubjectRequest
        {
            SubjectRequestId = Guid.NewGuid(),
            RequestedByTeacherId = teacher.TeacherId,
            SubjectName = name,
            NormalizedName = normalized,
            Description = input.Description,
            Status = nameof(SubjectRequestStatus.Pending),
            CreatedAt = clock.UtcNow
        };

        subjectRepository.AddSubjectRequest(request);
        await unitOfWork.SaveChangesAsync(cancellationToken);

        return ToDto(request, teacher.User.FullName, teacher.User.Email, adminName: null);
    }

    public async Task<bool> ApproveSubjectRequestAsync(Guid requestId, CancellationToken cancellationToken = default)
    {
        var request = await subjectRepository.GetSubjectRequestByIdAsync(requestId, cancellationToken);
        if (request == null || request.Status != nameof(SubjectRequestStatus.Pending))
            return false;

        var utcNow = clock.UtcNow;
        var subject = await subjectRepository.GetByNormalizedNameAsync(request.NormalizedName, cancellationToken);
        if (subject == null)
        {
            subject = new Subject
            {
                SubjectId = Guid.NewGuid(),
                SubjectName = request.SubjectName,
                NormalizedName = request.NormalizedName,
                Description = request.Description,
                Status = nameof(SubjectStatus.Active),
                CreatedByUserId = currentUser.UserId,
                CreatedAt = utcNow
            };
            subjectRepository.Add(subject);
        }

        request.Status = nameof(SubjectRequestStatus.Approved);
        request.ApprovedSubjectId = subject.SubjectId;
        request.ReviewedByAdminId = currentUser.UserId;
        request.ReviewedAt = utcNow;
        request.UpdatedAt = utcNow;

        // Subject creation and request approval are saved together.
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<bool> RejectSubjectRequestAsync(Guid requestId, string? reviewNote, CancellationToken cancellationToken = default)
    {
        var request = await subjectRepository.GetSubjectRequestByIdAsync(requestId, cancellationToken);
        if (request == null || request.Status != nameof(SubjectRequestStatus.Pending))
            return false;

        var utcNow = clock.UtcNow;
        request.Status = nameof(SubjectRequestStatus.Rejected);
        request.ReviewNote = reviewNote;
        request.ReviewedByAdminId = currentUser.UserId;
        request.ReviewedAt = utcNow;
        request.UpdatedAt = utcNow;

        await unitOfWork.SaveChangesAsync(cancellationToken);
        return true;
    }

    // Must match the seeded NormalizedName values (lower case, Vietnamese accents removed, "đ" -> "d"),
    // otherwise " TOÁN " is not detected as a duplicate of the seeded "toan".
    private static string NormalizeName(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        var decomposed = text.Trim().ToLowerInvariant().Normalize(NormalizationForm.FormD);
        var builder = new StringBuilder(decomposed.Length);
        foreach (var c in decomposed)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
                continue;
            builder.Append(c == 'đ' ? 'd' : c);
        }

        return WhitespaceRegex().Replace(builder.ToString().Normalize(NormalizationForm.FormC), " ");
    }

    private static string RequireSubjectName(string? name)
    {
        var trimmed = name?.Trim();
        if (string.IsNullOrEmpty(trimmed) || trimmed.Length > MaxSubjectNameLength)
            throw new BadRequestException($"Tên môn học không được để trống và tối đa {MaxSubjectNameLength} ký tự.");

        return WhitespaceRegex().Replace(trimmed, " ");
    }

    private static SubjectStatus ParseSubjectStatus(string? status)
    {
        if (string.IsNullOrWhiteSpace(status)
            || int.TryParse(status, out _)
            || !Enum.TryParse<SubjectStatus>(status.Trim(), ignoreCase: true, out var parsed))
        {
            throw new BadRequestException("Trạng thái môn học không hợp lệ.");
        }

        return parsed;
    }

    private static SubjectDto ToDto(Subject s) => new(
        s.SubjectId,
        s.SubjectName,
        s.NormalizedName,
        s.Description,
        s.Status,
        s.Classes?.Count ?? 0,
        s.TeacherSubjects?.Count ?? 0,
        s.CreatedAt);

    private static SubjectRequestDto ToDto(SubjectRequest r, string teacherName, string teacherEmail, string? adminName) => new(
        r.SubjectRequestId,
        r.RequestedByTeacherId,
        teacherName,
        teacherEmail,
        r.SubjectName,
        r.NormalizedName,
        r.Description,
        r.Status,
        r.ReviewedByAdminId,
        adminName,
        r.ReviewedAt,
        r.ReviewNote,
        r.ApprovedSubjectId,
        r.CreatedAt);

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRegex();
}
