using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.LearningPaths.Content;
using TuteClass.Application.Services.LearningPaths.Models;
using TuteClass.Application.Services.LearningPaths.Planning;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.LearningPaths;

/// <summary>"Kho lộ trình mẫu": save a path as a template, list / delete templates, give a template to a student.</summary>
public sealed partial class LearningPathService
{
    public async Task<LearningPathTemplateDto> SaveAsTemplateAsync(
        Guid learningPathId, SaveLearningPathTemplateInput input, CancellationToken cancellationToken = default)
    {
        var path = await LoadForTeacherAsync(learningPathId, cancellationToken);
        var classEntity = await classRepository.GetByIdWithDetailsAsync(path.ClassId, cancellationToken)
                          ?? throw new NotFoundException("Class", path.ClassId);
        var snapshot = LearningPathTemplates.Snapshot(path);
        if (snapshot.Stages.Count == 0 || snapshot.Stages.All(s => s.Sessions.Count == 0))
            throw new BadRequestException("Lộ trình chưa có nội dung để lưu vào kho.");

        var template = new LearningPathTemplate
        {
            TeacherId = path.TeacherId,
            SubjectId = path.SubjectId,
            GradeLevel = classEntity.GradeLevel,
            Name = Clip(string.IsNullOrWhiteSpace(input.Name) ? path.Title : input.Name, MaxTitleLength)!,
            Description = Clip(input.Description ?? path.Description, MaxDescriptionLength),
            Goal = path.Goal,
            Weeks = path.Weeks,
            Weekdays = path.Weekdays,
            SessionMinutes = path.SessionMinutes,
            HasPreTest = path.HasPreTest,
            AdvancedTests = path.AdvancedTests,
            StageCount = snapshot.Stages.Count,
            SessionCount = snapshot.Stages.Sum(s => s.Sessions.Count),
            ActivityCount = snapshot.Stages.Sum(s => s.Sessions.Sum(x => x.Activities.Count)),
            SourceLearningPathId = path.LearningPathId,
            SnapshotJson = LearningPathTemplates.Serialize(snapshot),
            CreatedByUserId = currentUser.UserId
        };
        await learningPathRepository.AddTemplateAsync(template, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Learning path template saved: TemplateId={TemplateId}, PathId={PathId}", template.TemplateId, path.LearningPathId);
        return ToTemplateDto(template, snapshot);
    }

    public async Task<IReadOnlyList<LearningPathTemplateDto>> ListTemplatesAsync(
        Guid? subjectId, Guid? classId, CancellationToken cancellationToken = default)
    {
        var teacherId = await RequireTeacherIdAsync(cancellationToken);
        string? gradeLevel = null;
        if (classId is { } id)
        {
            var (classEntity, _) = await EnsureTeacherOwnsClassAsync(id, cancellationToken);
            subjectId = classEntity.SubjectId;
            gradeLevel = classEntity.GradeLevel;
        }

        var templates = await learningPathRepository.ListTemplatesAsync(teacherId, subjectId, gradeLevel, cancellationToken);
        return templates.Select(t => ToTemplateDto(t, LearningPathTemplates.Deserialize(t.SnapshotJson))).ToList();
    }

    /// <summary>The template being edited by the current request: its stages as a draft path (see <see cref="InTemplateScopeAsync{T}"/>).</summary>
    private sealed record TemplateEditScope(LearningPathTemplate Template, LearningPath Path);

    private static readonly AsyncLocal<TemplateEditScope?> TemplateEdit = new();

    /// <summary>
    /// Runs one of the activity edit operations (update, questions, bank, flashcards, matching) on the activities of a
    /// template instead of a real path: the template is shown as a draft path with stable ids, the operation edits it,
    /// and <see cref="SaveEditsAsync"/> writes the result back into the template.
    /// </summary>
    public async Task<T> InTemplateScopeAsync<T>(Guid templateId, Func<Task<T>> action, CancellationToken cancellationToken = default)
    {
        var template = await LoadTemplateAsync(templateId, cancellationToken);
        TemplateEdit.Value = new TemplateEditScope(template, BuildTemplatePath(template));
        try
        {
            return await action();
        }
        finally
        {
            TemplateEdit.Value = null;
        }
    }

    /// <summary>Saves an edit: a real path as it is, a template by re-taking its snapshot from the edited draft path.</summary>
    private async Task SaveEditsAsync(CancellationToken cancellationToken)
    {
        if (TemplateEdit.Value is { } scope)
        {
            scope.Template.SnapshotJson = LearningPathTemplates.Serialize(LearningPathTemplates.Snapshot(scope.Path));
            scope.Template.UpdatedAt = DateTime.UtcNow;
            scope.Template.UpdatedByUserId = currentUser.UserId;
        }

        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<LearningPathDetailDto> RenameAsync(Guid learningPathId, string title, CancellationToken cancellationToken = default)
    {
        var path = await LoadForTeacherAsync(learningPathId, cancellationToken);
        if (string.IsNullOrWhiteSpace(title))
            throw new BadRequestException("Tên lộ trình không được để trống.");
        path.Title = Clip(title, MaxTitleLength)!;
        path.UpdatedAt = DateTime.UtcNow;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return LearningPathMapping.ToDetail(path, forStudent: false);
    }

    public async Task<LearningPathDetailDto> UnarchiveAsync(Guid learningPathId, CancellationToken cancellationToken = default)
    {
        var path = await LoadForTeacherAsync(learningPathId, cancellationToken);
        if (path.Status != LearningPathStatuses.Archived)
            throw new BadRequestException("Lộ trình này không đang bị ẩn.");
        path.Status = path.CompletedAt is null ? LearningPathStatuses.Published : LearningPathStatuses.Completed;
        path.UpdatedAt = DateTime.UtcNow;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return LearningPathMapping.ToDetail(path, forStudent: false);
    }

    private LearningPath BuildTemplatePath(LearningPathTemplate template)
    {
        var start = VietnamToday().AddDays(1);
        var weekdays = ParseWeekdays(template.Weekdays).ToList();
        var path = new LearningPath
        {
            TeacherId = template.TeacherId,
            SubjectId = template.SubjectId,
            Title = template.Name,
            Description = template.Description,
            Goal = template.Goal,
            Status = LearningPathStatuses.Draft,
            StartDate = start,
            Weeks = template.Weeks,
            Weekdays = template.Weekdays,
            SessionMinutes = template.SessionMinutes,
            HasPreTest = template.HasPreTest,
            AdvancedTests = template.AdvancedTests
        };
        LearningPathTemplates.BuildTree(path, LearningPathTemplates.Deserialize(template.SnapshotJson), start, weekdays, template.TemplateId);
        return path;
    }

    public async Task<LearningPathDetailDto> GetTemplateDetailAsync(Guid templateId, CancellationToken cancellationToken = default) =>
        LearningPathMapping.ToDetail(BuildTemplatePath(await LoadTemplateAsync(templateId, cancellationToken)), forStudent: false);

    public async Task<LearningPathTemplateDto> RenameTemplateAsync(
        Guid templateId, SaveLearningPathTemplateInput input, CancellationToken cancellationToken = default)
    {
        var template = await LoadTemplateAsync(templateId, cancellationToken);
        if (string.IsNullOrWhiteSpace(input.Name))
            throw new BadRequestException("Tên lộ trình mẫu không được để trống.");
        template.Name = Clip(input.Name, MaxTitleLength)!;
        if (input.Description is not null)
            template.Description = Clip(input.Description, MaxDescriptionLength);
        template.UpdatedAt = DateTime.UtcNow;
        template.UpdatedByUserId = currentUser.UserId;
        await unitOfWork.SaveChangesAsync(cancellationToken);
        return ToTemplateDto(template, LearningPathTemplates.Deserialize(template.SnapshotJson));
    }

    public async Task DeleteTemplateAsync(Guid templateId, CancellationToken cancellationToken = default)
    {
        var template = await LoadTemplateAsync(templateId, cancellationToken);
        template.IsDeleted = true;
        template.DeletedAt = DateTime.UtcNow;
        template.DeletedByUserId = currentUser.UserId;
        await unitOfWork.SaveChangesAsync(cancellationToken);
    }

    public async Task<LearningPathDetailDto> ApplyTemplateAsync(
        Guid templateId, Guid classId, Guid studentId, ApplyLearningPathTemplateInput input,
        CancellationToken cancellationToken = default)
    {
        var template = await LoadTemplateAsync(templateId, cancellationToken);
        var (classEntity, teacherId) = await EnsureTeacherOwnsClassAsync(classId, cancellationToken);
        if (classEntity.SubjectId != template.SubjectId)
            throw new BadRequestException("Lộ trình mẫu này thuộc môn khác với lớp đã chọn.");
        if (template.GradeLevel.Length > 0 && template.GradeLevel != classEntity.GradeLevel)
            throw new BadRequestException("Lộ trình mẫu này thuộc khối lớp khác với lớp đã chọn.");

        var weekdays = (input.Weekdays is { Count: > 0 } ? input.Weekdays : ParseWeekdays(template.Weekdays)).ToList();
        if (weekdays.Count == 0 || weekdays.Any(d => d is < 1 or > 7) || weekdays.Distinct().Count() != weekdays.Count)
            throw new BadRequestException("Các thứ trong tuần không hợp lệ.");

        var snapshot = LearningPathTemplates.Deserialize(template.SnapshotJson);
        var signals = await assessmentService.GetLearningSignalsAsync(classId, studentId, cancellationToken);
        var path = new LearningPath
        {
            LearningPathId = Guid.NewGuid(),
            ClassId = classId,
            StudentId = studentId,
            SubjectId = template.SubjectId,
            TeacherId = teacherId,
            Title = Clip(string.IsNullOrWhiteSpace(input.Title) ? template.Name : input.Title, MaxTitleLength)!,
            Description = template.Description,
            Goal = template.Goal,
            Status = LearningPathStatuses.Draft,
            LearnerTier = LearningPathPlanner.ComputeTier(signals.Profile.AverageScoreOn10, signals.Profile.GradedAssignmentCount),
            StartDate = input.StartDate,
            Weeks = template.Weeks,
            Weekdays = string.Join(',', weekdays),
            SessionMinutes = template.SessionMinutes,
            HasPreTest = template.HasPreTest,
            AdvancedTests = template.AdvancedTests,
            InputHash = $"template:{template.TemplateId:N}",
            Rationale = $"Tạo từ lộ trình mẫu “{template.Name}”.",
            CreatedByUserId = currentUser.UserId
        };
        LearningPathTemplates.BuildTree(path, snapshot, input.StartDate, weekdays);
        path.Weeks = Math.Max(1, path.Stages.SelectMany(s => s.Sessions).Select(s => s.WeekIndex).DefaultIfEmpty(1).Max());
        await learningPathRepository.AddAsync(path, cancellationToken);
        await unitOfWork.SaveChangesAsync(cancellationToken);
        logger.LogInformation(
            "Learning path created from template: PathId={PathId}, TemplateId={TemplateId}, StudentId={StudentId}",
            path.LearningPathId, template.TemplateId, studentId);
        return LearningPathMapping.ToDetail(path, forStudent: false);
    }

    private async Task<LearningPathTemplate> LoadTemplateAsync(Guid templateId, CancellationToken cancellationToken)
    {
        var teacherId = await RequireTeacherIdAsync(cancellationToken);
        var template = await learningPathRepository.GetTemplateAsync(templateId, cancellationToken)
                       ?? throw new NotFoundException("LearningPathTemplate", templateId);
        if (template.TeacherId != teacherId)
            throw new ForbiddenException("Bạn chỉ dùng được lộ trình mẫu của mình.");
        return template;
    }

    private static IReadOnlyList<int> ParseWeekdays(string csv) =>
        csv.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(int.Parse)
            .ToList();

    private static LearningPathTemplateDto ToTemplateDto(LearningPathTemplate t, TemplateSnapshot snapshot) =>
        new(t.TemplateId, t.SubjectId, t.Name, t.Description, t.Goal, t.Weeks, ParseWeekdays(t.Weekdays), t.SessionMinutes,
            t.HasPreTest, t.AdvancedTests, t.StageCount, t.SessionCount, t.ActivityCount,
            snapshot.Stages.Select(s => s.Title).ToList(), t.SourceLearningPathId, t.CreatedAt, t.GradeLevel);
}
