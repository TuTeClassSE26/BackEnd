using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.ClassTerms.Models;
using TuteClass.Domain.Entities.Classes;

namespace TuteClass.Application.Services.ClassTerms;

public sealed class ClassTermService(
    IClassTermRepository termRepository,
    IUserRepository userRepository,
    IUnitOfWork unitOfWork,
    ICurrentUser currentUser) : IClassTermService
{
    private const string DuplicateNameCode = "ClassTerm.DuplicateName";
    private const int MaxNameLength = 120;

    public async Task<IReadOnlyList<ClassTermDto>> GetMyTermsAsync(CancellationToken cancellationToken = default)
    {
        var teacherId = await RequireTeacherIdAsync(cancellationToken);
        return await termRepository.GetByTeacherAsync(teacherId, cancellationToken);
    }

    public async Task<ClassTermDto> CreateAsync(SaveClassTermInput input, CancellationToken cancellationToken = default)
    {
        var teacherId = await RequireTeacherIdAsync(cancellationToken);
        var (name, normalized) = Validate(input);

        if (await termRepository.ExistsByNormalizedNameAsync(teacherId, normalized, null, cancellationToken))
        {
            throw new ConflictException("Bạn đã có một kỳ trùng tên.", DuplicateNameCode);
        }

        var term = new ClassTerm
        {
            TermId = Guid.NewGuid(),
            TeacherId = teacherId,
            Name = name,
            NormalizedName = normalized,
            StartDate = input.StartDate,
            EndDate = input.EndDate,
        };
        await termRepository.AddAsync(term, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return new ClassTermDto(term.TermId, term.Name, term.StartDate, term.EndDate, 0);
    }

    public async Task<ClassTermDto> UpdateAsync(Guid termId, SaveClassTermInput input, CancellationToken cancellationToken = default)
    {
        var teacherId = await RequireTeacherIdAsync(cancellationToken);
        var (name, normalized) = Validate(input);

        var term = await termRepository.GetOwnedAsync(termId, teacherId, cancellationToken)
            ?? throw new NotFoundException("ClassTerm", termId);

        if (await termRepository.ExistsByNormalizedNameAsync(teacherId, normalized, termId, cancellationToken))
        {
            throw new ConflictException("Bạn đã có một kỳ trùng tên.", DuplicateNameCode);
        }

        term.Name = name;
        term.NormalizedName = normalized;
        term.StartDate = input.StartDate;
        term.EndDate = input.EndDate;
        await unitOfWork.SaveChangesAsync(cancellationToken);

        var terms = await termRepository.GetByTeacherAsync(teacherId, cancellationToken);
        return terms.First(t => t.TermId == termId);
    }

    public async Task<DeleteClassTermResultDto> DeleteAsync(Guid termId, CancellationToken cancellationToken = default)
    {
        var teacherId = await RequireTeacherIdAsync(cancellationToken);
        var term = await termRepository.GetOwnedAsync(termId, teacherId, cancellationToken)
            ?? throw new NotFoundException("ClassTerm", termId);

        var unassigned = 0;
        await unitOfWork.ExecuteInTransactionAsync(async ct =>
        {
            unassigned = await termRepository.UnassignClassesAsync(termId, ct);
            term.IsDeleted = true;
            term.DeletedAt = DateTime.UtcNow;
            term.DeletedByUserId = currentUser.UserId;
            await unitOfWork.SaveChangesAsync(ct);
        }, cancellationToken);

        return new DeleteClassTermResultDto(unassigned);
    }

    public async Task AssignClassAsync(Guid classId, Guid? termId, CancellationToken cancellationToken = default)
    {
        var teacherId = await RequireTeacherIdAsync(cancellationToken);
        var classEntity = await termRepository.GetOwnedClassAsync(classId, teacherId, cancellationToken)
            ?? throw new NotFoundException("Class", classId);

        if (termId is not null)
        {
            _ = await termRepository.GetOwnedAsync(termId.Value, teacherId, cancellationToken)
                ?? throw new NotFoundException("ClassTerm", termId.Value);
        }

        classEntity.TermId = termId;
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    private static (string Name, string Normalized) Validate(SaveClassTermInput input)
    {
        var name = (input.Name ?? string.Empty).Trim();
        if (name.Length == 0)
        {
            throw new BadRequestException("Tên kỳ không được để trống.", "ClassTerm.NameRequired");
        }
        if (name.Length > MaxNameLength)
        {
            throw new BadRequestException($"Tên kỳ tối đa {MaxNameLength} ký tự.", "ClassTerm.NameTooLong");
        }
        if (input.EndDate is { } end && end < input.StartDate)
        {
            throw new BadRequestException("Ngày kết thúc phải sau ngày bắt đầu.", "ClassTerm.InvalidDateRange");
        }
        return (name, ClassNameNormalizer.Normalize(name));
    }

    private async Task<Guid> RequireTeacherIdAsync(CancellationToken cancellationToken)
    {
        if (!currentUser.IsAuthenticated || currentUser.UserId is null)
        {
            throw new UnauthorizedException();
        }
        var profile = await userRepository.GetTeacherProfileByUserIdAsync(currentUser.UserId.Value, cancellationToken)
            ?? throw new ForbiddenException("Only teachers can manage class terms.");
        return profile.TeacherId;
    }
}
