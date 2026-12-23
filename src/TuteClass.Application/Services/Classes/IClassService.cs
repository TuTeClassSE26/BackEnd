using TuteClass.Application.Services.Classes.Models;

namespace TuteClass.Application.Services.Classes;

/// <summary>
/// Classes use cases. Add methods here — do not create another service for this module.
/// </summary>
public interface IClassService
{
    Task<CreateClassOptionsDto> GetCreateClassOptionsAsync(
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TeacherClassMineDto>> GetMyClassesAsync(
        string? status = null,
        CancellationToken cancellationToken = default);

    Task<CreateClassResultDto> CreateClassAsync(
        CreateClassInput input,
        CancellationToken cancellationToken = default);

    Task<UploadClassImageResultDto> UploadClassImageAsync(
        UploadClassImageInput input,
        CancellationToken cancellationToken = default);

    Task<StudentClassOverviewDto> GetStudentClassOverviewAsync(
        GetStudentClassOverviewInput input,
        CancellationToken cancellationToken = default);

    Task<ClassStudentsListDto> GetClassStudentsAsync(
        GetClassStudentsInput input,
        CancellationToken cancellationToken = default);

    Task<ClassStudentDetailDto> GetClassStudentDetailAsync(
        GetClassStudentDetailInput input,
        CancellationToken cancellationToken = default);

    Task<ChangeStudentClassResultDto> ChangeStudentClassAsync(
        Guid classId,
        Guid studentId,
        ChangeStudentClassInput input,
        CancellationToken cancellationToken = default);

    Task<ClassJoinRequestsDto> GetJoinRequestsAsync(
        ClassJoinRequestsInput input,
        CancellationToken cancellationToken = default);

    Task<ManageJoinRequestResultDto> ApproveJoinRequestAsync(
        ManageJoinRequestInput input,
        CancellationToken cancellationToken = default);

    Task<ManageJoinRequestResultDto> RejectJoinRequestAsync(
        ManageJoinRequestInput input,
        CancellationToken cancellationToken = default);

    Task<ClassInvitationDto> GenerateInvitationAsync(
        Guid classId,
        GenerateClassInvitationInput input,
        CancellationToken cancellationToken = default);

    Task<ClassInvitationsListDto> GetInvitationsAsync(
        Guid classId,
        CancellationToken cancellationToken = default);

    Task<ClassInvitationDto> UpdateInvitationAsync(
        Guid classId,
        Guid invitationId,
        UpdateClassInvitationInput input,
        CancellationToken cancellationToken = default);

    Task<JoinClassPreviewDto> PreviewJoinClassAsync(
        JoinClassInput input,
        CancellationToken cancellationToken = default);

    Task<JoinClassResultDto> JoinClassAsync(
        JoinClassInput input,
        CancellationToken cancellationToken = default);

    Task<LeaveClassResultDto> LeaveClassAsync(
        Guid classId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ClassNoteDto>> GetClassNotesAsync(
        Guid classId,
        CancellationToken cancellationToken = default);

    Task<ClassNoteDto> CreateClassNoteAsync(
        Guid classId,
        CreateClassNoteInput input,
        CancellationToken cancellationToken = default);

    Task<ClassNoteDto> UpdateClassNoteAsync(
        Guid classId,
        Guid noteId,
        UpdateClassNoteInput input,
        CancellationToken cancellationToken = default);

    Task DeleteClassNoteAsync(
        Guid classId,
        Guid noteId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ClassTodoDto>> GetClassTodosAsync(
        Guid classId,
        CancellationToken cancellationToken = default);

    Task<ClassTodoDto> CreateClassTodoAsync(
        Guid classId,
        CreateClassTodoInput input,
        CancellationToken cancellationToken = default);

    Task<ClassTodoDto> UpdateClassTodoAsync(
        Guid classId,
        Guid todoId,
        UpdateClassTodoInput input,
        CancellationToken cancellationToken = default);

    Task DeleteClassTodoAsync(
        Guid classId,
        Guid todoId,
        CancellationToken cancellationToken = default);

    Task<ClassSettingsDetailDto> GetClassSettingsAsync(
        Guid classId,
        CancellationToken cancellationToken = default);

    Task<ClassSettingsDetailDto> UpdateClassSettingsAsync(
        Guid classId,
        UpdateClassSettingsInput input,
        CancellationToken cancellationToken = default);

    Task DeleteClassAsync(
        Guid classId,
        CancellationToken cancellationToken = default);

    Task<ClassMembersDto> GetClassMembersAsync(
        Guid classId,
        CancellationToken cancellationToken = default);

    Task<ClassGradesDto> GetClassGradesAsync(
        Guid classId,
        CancellationToken cancellationToken = default);

    Task<RemoveStudentFromClassResultDto> RemoveStudentFromClassAsync(
        Guid classId,
        Guid studentId,
        CancellationToken cancellationToken = default);
}
