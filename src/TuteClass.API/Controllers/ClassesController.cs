using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TuteClass.API.Contracts.Classes;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Classes;
using TuteClass.Application.Services.Classes.Models;
using TuteClass.Domain.Enums;

namespace TuteClass.API.Controllers;

/// <summary>
/// HTTP API for Classes. Add endpoints here — do not create another controller for this module.
/// </summary>
[Authorize]
[ApiController]
[Route("api/classes")]
public sealed class ClassesController(IClassService service) : ControllerBase
{
    [HttpGet("student-overview")]
    [Authorize(Roles = RoleNames.Student)]
    [ProducesResponseType(typeof(StudentClassOverviewDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StudentClassOverviewDto>> GetStudentClassOverview(
        [FromQuery] Guid? classId,
        [FromQuery] string? status,
        CancellationToken cancellationToken)
    {
        var result = await service.GetStudentClassOverviewAsync(
            new GetStudentClassOverviewInput(classId, status),
            cancellationToken);
        return Ok(result);
    }

    [HttpGet("create-options")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(CreateClassOptionsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<CreateClassOptionsDto>> GetCreateClassOptions(
        CancellationToken cancellationToken)
    {
        var result = await service.GetCreateClassOptionsAsync(cancellationToken);
        return Ok(result);
    }

    [HttpGet("mine")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(IReadOnlyList<TeacherClassMineDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<TeacherClassMineDto>>> GetMyClasses(
        [FromQuery] string? status,
        CancellationToken cancellationToken)
    {
        var result = await service.GetMyClassesAsync(status, cancellationToken);
        return Ok(result);
    }

    [HttpPost]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(CreateClassResultDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<CreateClassResultDto>> CreateClass(
        [FromBody] CreateClassRequest request,
        CancellationToken cancellationToken)
    {
        var settingsInput = request.Settings is null
            ? null
            : new ClassSettingsInput(
                request.Settings.RequireStudentApproval,
                request.Settings.AllowStudentLeave,
                request.Settings.AllowFeedActivity,
                request.Settings.SessionDurationMinutes,
                request.Settings.TuitionCycleMonths,
                request.Settings.TuitionStartMonth, request.Settings.TuitionCycleSessions, request.Settings.TuitionPerSessionPricing,
                request.Settings.TuitionStartDate, request.Settings.TuitionEndDate);

        var input = new CreateClassInput(
            request.ClassName,
            request.ImageUrl,
            request.SubjectId,
            request.GradeLevel,
            request.Description,
            settingsInput,
            request.TermId);

        var result = await service.CreateClassAsync(input, cancellationToken);

        return StatusCode(StatusCodes.Status201Created, result);
    }

    [HttpPost("images")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(UploadClassImageResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [RequestSizeLimit(6 * 1024 * 1024)]
    public async Task<ActionResult<UploadClassImageResponse>> UploadClassImage(
        IFormFile file,
        CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            throw new BadRequestException(
                "Class image file is required.",
                "ClassImage.Empty");
        }

        await using var stream = file.OpenReadStream();
        var result = await service.UploadClassImageAsync(
            new UploadClassImageInput(stream, file.FileName, file.ContentType),
            cancellationToken);

        return Ok(new UploadClassImageResponse(result.ImageUrl));
    }

    [HttpGet("{classId:guid}/students")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(ClassStudentsListDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ClassStudentsListDto>> GetClassStudents(
        Guid classId,
        [FromQuery] string? q,
        [FromQuery] string? status,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? academicLevel = null,
        [FromQuery] string? sortBy = null,
        [FromQuery] string? sortDirection = null,
        CancellationToken cancellationToken = default)
    {
        var result = await service.GetClassStudentsAsync(
            new GetClassStudentsInput(classId, q, status, page, pageSize, academicLevel, sortBy, sortDirection),
            cancellationToken);
        return Ok(result);
    }

    [HttpGet("{classId:guid}/students/{studentId:guid}")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(ClassStudentDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ClassStudentDetailDto>> GetClassStudentDetail(
        Guid classId,
        Guid studentId,
        CancellationToken cancellationToken)
    {
        var result = await service.GetClassStudentDetailAsync(
            new GetClassStudentDetailInput(classId, studentId),
            cancellationToken);
        return Ok(result);
    }

    [HttpPost("{classId:guid}/students/{studentId:guid}/change-class")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(ChangeStudentClassResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ChangeStudentClassResultDto>> ChangeStudentClass(
        Guid classId,
        Guid studentId,
        [FromBody] ChangeStudentClassRequest request,
        CancellationToken cancellationToken)
    {
        var result = await service.ChangeStudentClassAsync(
            classId,
            studentId,
            new ChangeStudentClassInput(request.TargetClassId),
            cancellationToken);
        return Ok(result);
    }

    [HttpPost("{classId:guid}/students/{studentId:guid}/remove")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(RemoveStudentFromClassResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<RemoveStudentFromClassResultDto>> RemoveStudentFromClass(
        Guid classId,
        Guid studentId,
        CancellationToken cancellationToken)
    {
        var result = await service.RemoveStudentFromClassAsync(
            classId,
            studentId,
            cancellationToken);
        return Ok(result);
    }

    [HttpGet("{classId:guid}/join-requests")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(ClassJoinRequestsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ClassJoinRequestsDto>> GetJoinRequests(
        Guid classId,
        [FromQuery] string? q,
        [FromQuery] string? status,
        [FromQuery] string? sortBy,
        [FromQuery] string? sortDirection,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        var result = await service.GetJoinRequestsAsync(
            new ClassJoinRequestsInput(classId, q, status, sortBy, sortDirection, page, pageSize),
            cancellationToken);
        return Ok(result);
    }

    [HttpPost("{classId:guid}/join-requests/{studentId:guid}/approve")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(ManageJoinRequestResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ManageJoinRequestResultDto>> ApproveJoinRequest(
        Guid classId,
        Guid studentId,
        CancellationToken cancellationToken)
    {
        var result = await service.ApproveJoinRequestAsync(
            new ManageJoinRequestInput(classId, studentId),
            cancellationToken);
        return Ok(result);
    }

    [HttpPost("{classId:guid}/join-requests/{studentId:guid}/reject")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(ManageJoinRequestResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ManageJoinRequestResultDto>> RejectJoinRequest(
        Guid classId,
        Guid studentId,
        CancellationToken cancellationToken)
    {
        var result = await service.RejectJoinRequestAsync(
            new ManageJoinRequestInput(classId, studentId),
            cancellationToken);
        return Ok(result);
    }

    [HttpPost("{classId:guid}/invitations")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(ClassInvitationDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ClassInvitationDto>> GenerateInvitation(
        Guid classId,
        [FromBody] GenerateClassInvitationRequest request,
        CancellationToken cancellationToken)
    {
        var result = await service.GenerateInvitationAsync(
            classId,
            new GenerateClassInvitationInput(request.MaxUses, request.ExpiresAt?.UtcDateTime),
            cancellationToken);

        return CreatedAtAction(
            nameof(GenerateInvitation),
            new { classId, invitationId = result.InvitationId },
            result);
    }

    [HttpGet("{classId:guid}/invitations")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(ClassInvitationsListDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ClassInvitationsListDto>> GetInvitations(
        Guid classId,
        CancellationToken cancellationToken)
    {
        var result = await service.GetInvitationsAsync(classId, cancellationToken);
        return Ok(result);
    }

    [HttpPut("{classId:guid}/invitations/{invitationId:guid}")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(ClassInvitationDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ClassInvitationDto>> UpdateInvitation(
        Guid classId,
        Guid invitationId,
        [FromBody] UpdateClassInvitationRequest request,
        CancellationToken cancellationToken)
    {
        var result = await service.UpdateInvitationAsync(
            classId,
            invitationId,
            new UpdateClassInvitationInput(
                request.MaxUses,
                request.ExpiresAt?.UtcDateTime,
                request.IsActive),
            cancellationToken);

        return Ok(result);
    }

    [HttpGet("{classId:guid}/notes")]
    [ProducesResponseType(typeof(IReadOnlyList<ClassNoteDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<ClassNoteDto>>> GetClassNotes(
        Guid classId,
        CancellationToken cancellationToken)
    {
        var result = await service.GetClassNotesAsync(classId, cancellationToken);
        return Ok(result);
    }

    [HttpPost("{classId:guid}/notes")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(ClassNoteDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ClassNoteDto>> CreateClassNote(
        Guid classId,
        [FromBody] CreateClassNoteRequest request,
        CancellationToken cancellationToken)
    {
        var result = await service.CreateClassNoteAsync(
            classId,
            new CreateClassNoteInput(request.Content),
            cancellationToken);

        return CreatedAtAction(
            nameof(GetClassNotes),
            new { classId },
            result);
    }

    [HttpPut("{classId:guid}/notes/{noteId:guid}")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(ClassNoteDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ClassNoteDto>> UpdateClassNote(
        Guid classId,
        Guid noteId,
        [FromBody] UpdateClassNoteRequest request,
        CancellationToken cancellationToken)
    {
        var result = await service.UpdateClassNoteAsync(
            classId,
            noteId,
            new UpdateClassNoteInput(request.Content),
            cancellationToken);
        return Ok(result);
    }

    [HttpDelete("{classId:guid}/notes/{noteId:guid}")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteClassNote(
        Guid classId,
        Guid noteId,
        CancellationToken cancellationToken)
    {
        await service.DeleteClassNoteAsync(classId, noteId, cancellationToken);
        return NoContent();
    }

    [HttpGet("{classId:guid}/todos")]
    [ProducesResponseType(typeof(IReadOnlyList<ClassTodoDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<ClassTodoDto>>> GetClassTodos(
        Guid classId,
        CancellationToken cancellationToken)
    {
        var result = await service.GetClassTodosAsync(classId, cancellationToken);
        return Ok(result);
    }

    [HttpPost("{classId:guid}/todos")]
    [ProducesResponseType(typeof(ClassTodoDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ClassTodoDto>> CreateClassTodo(
        Guid classId,
        [FromBody] CreateClassTodoRequest request,
        CancellationToken cancellationToken)
    {
        var result = await service.CreateClassTodoAsync(
            classId,
            new CreateClassTodoInput(request.Title, request.DueAt),
            cancellationToken);

        return CreatedAtAction(
            nameof(GetClassTodos),
            new { classId },
            result);
    }

    [HttpPut("{classId:guid}/todos/{todoId:guid}")]
    [ProducesResponseType(typeof(ClassTodoDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ClassTodoDto>> UpdateClassTodo(
        Guid classId,
        Guid todoId,
        [FromBody] UpdateClassTodoRequest request,
        CancellationToken cancellationToken)
    {
        var result = await service.UpdateClassTodoAsync(
            classId,
            todoId,
            new UpdateClassTodoInput(request.Title, request.IsCompleted, request.DueAt),
            cancellationToken);
        return Ok(result);
    }

    [HttpDelete("{classId:guid}/todos/{todoId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteClassTodo(
        Guid classId,
        Guid todoId,
        CancellationToken cancellationToken)
    {
        await service.DeleteClassTodoAsync(classId, todoId, cancellationToken);
        return NoContent();
    }

    [HttpPost("join/preview")]
    [Authorize(Roles = RoleNames.Student)]
    [ProducesResponseType(typeof(JoinClassPreviewDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<JoinClassPreviewDto>> PreviewJoinClass(
        [FromBody] JoinClassRequest request,
        CancellationToken cancellationToken)
    {
        var result = await service.PreviewJoinClassAsync(
            new JoinClassInput(request.Invitation),
            cancellationToken);

        return Ok(result);
    }

    [HttpPost("join")]
    [Authorize(Roles = RoleNames.Student)]
    [ProducesResponseType(typeof(JoinClassResultDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<JoinClassResultDto>> JoinClass(
        [FromBody] JoinClassRequest request,
        CancellationToken cancellationToken)
    {
        var result = await service.JoinClassAsync(
            new JoinClassInput(request.Invitation),
            cancellationToken);

        return StatusCode(StatusCodes.Status201Created, result);
    }

    [HttpPost("{classId:guid}/leave")]
    [Authorize(Roles = RoleNames.Student)]
    [ProducesResponseType(typeof(LeaveClassResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<LeaveClassResultDto>> LeaveClass(
        Guid classId,
        CancellationToken cancellationToken)
    {
        var result = await service.LeaveClassAsync(classId, cancellationToken);
        return Ok(result);
    }

    [HttpGet("{classId:guid}/settings")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(ClassSettingsDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ClassSettingsDetailDto>> GetClassSettings(
        Guid classId,
        CancellationToken cancellationToken)
    {
        var result = await service.GetClassSettingsAsync(classId, cancellationToken);
        return Ok(result);
    }

    [HttpPut("{classId:guid}/settings")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(ClassSettingsDetailDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ClassSettingsDetailDto>> UpdateClassSettings(
        Guid classId,
        [FromBody] UpdateClassSettingsRequest request,
        CancellationToken cancellationToken)
    {
        var input = new UpdateClassSettingsInput(
            request.ClassName,
            request.ImageUrl,
            request.GradeLevel,
            request.Description,
            request.FeeType,
            request.FeeAmount,
            request.Status,
            new ClassSettingsInput(
                request.Settings.RequireStudentApproval,
                request.Settings.AllowStudentLeave,
                request.Settings.AllowFeedActivity,
                request.Settings.SessionDurationMinutes,
                request.Settings.TuitionCycleMonths,
                request.Settings.TuitionStartMonth, request.Settings.TuitionCycleSessions, request.Settings.TuitionPerSessionPricing,
                request.Settings.TuitionStartDate, request.Settings.TuitionEndDate));

        var result = await service.UpdateClassSettingsAsync(classId, input, cancellationToken);
        return Ok(result);
    }

    [HttpDelete("{classId:guid}")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DeleteClass(
        Guid classId,
        CancellationToken cancellationToken)
    {
        await service.DeleteClassAsync(classId, cancellationToken);
        return NoContent();
    }

    [HttpGet("{classId:guid}/members")]
    [ProducesResponseType(typeof(ClassMembersDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ClassMembersDto>> GetClassMembers(
        Guid classId,
        CancellationToken cancellationToken)
    {
        var result = await service.GetClassMembersAsync(classId, cancellationToken);
        return Ok(result);
    }

    [HttpGet("{classId:guid}/grades")]
    [ProducesResponseType(typeof(ClassGradesDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ClassGradesDto>> GetClassGrades(
        Guid classId,
        CancellationToken cancellationToken)
    {
        var result = await service.GetClassGradesAsync(classId, cancellationToken);
        return Ok(result);
    }
}
