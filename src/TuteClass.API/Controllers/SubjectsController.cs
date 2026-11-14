using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TuteClass.Application.Services.Admin.Models;
using TuteClass.Application.Services.Subjects;
using TuteClass.Application.Services.Subjects.Models;
using TuteClass.Domain.Enums;

namespace TuteClass.API.Controllers;

[Authorize]
[ApiController]
[Route("api/subjects")]
public sealed class SubjectsController(ISubjectService service) : ControllerBase
{
    [HttpGet("active")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(IReadOnlyList<SubjectDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetActiveSubjects(CancellationToken cancellationToken)
    {
        var list = await service.GetAllActiveAsync(cancellationToken);
        return Ok(list);
    }

    [HttpGet]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType(typeof(AdminPagedResult<SubjectDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetPagedSubjects(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string? search = null,
        [FromQuery] string? status = null,
        CancellationToken cancellationToken = default)
    {
        var result = await service.GetPagedSubjectsAsync(page, pageSize, search, status, cancellationToken);
        return Ok(result);
    }

    [HttpPost]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType(typeof(SubjectDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateSubject([FromBody] CreateSubjectInput input, CancellationToken cancellationToken)
    {
        var result = await service.CreateSubjectAsync(input, cancellationToken);
        return Ok(result);
    }

    [HttpPut("{id:guid}")]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType(typeof(SubjectDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> UpdateSubject(Guid id, [FromBody] UpdateSubjectInput input, CancellationToken cancellationToken)
    {
        var result = await service.UpdateSubjectAsync(id, input, cancellationToken);
        if (result == null) return NotFound();
        return Ok(result);
    }

    [HttpDelete("{id:guid}")]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteSubject(Guid id, CancellationToken cancellationToken)
    {
        var success = await service.DeleteSubjectAsync(id, cancellationToken);
        if (!success) return NotFound();
        return NoContent();
    }

    [HttpGet("requests")]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType(typeof(AdminPagedResult<SubjectRequestDto>), StatusCodes.Status200OK)]
    public async Task<IActionResult> GetSubjectRequests(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 10,
        [FromQuery] string? status = null,
        CancellationToken cancellationToken = default)
    {
        var result = await service.GetSubjectRequestsAsync(page, pageSize, status, cancellationToken);
        return Ok(result);
    }

    [HttpPost("requests")]
    [Authorize(Roles = RoleNames.Teacher)]
    [ProducesResponseType(typeof(SubjectRequestDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CreateSubjectRequest([FromBody] CreateSubjectRequestInput input, CancellationToken cancellationToken)
    {
        var result = await service.CreateSubjectRequestAsync(input, cancellationToken);
        return Ok(result);
    }

    [HttpPost("requests/{id:guid}/approve")]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> ApproveSubjectRequest(Guid id, CancellationToken cancellationToken)
    {
        var success = await service.ApproveSubjectRequestAsync(id, cancellationToken);
        if (!success) return NotFound(new { title = "Yêu cầu không tồn tại hoặc đã được xử lý." });
        return Ok(new { success = true, message = "Duyệt môn học thành công." });
    }

    [HttpPost("requests/{id:guid}/reject")]
    [Authorize(Roles = RoleNames.Admin)]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> RejectSubjectRequest(Guid id, [FromBody] RejectSubjectRequestPayload? payload, CancellationToken cancellationToken)
    {
        var success = await service.RejectSubjectRequestAsync(id, payload?.ReviewNote, cancellationToken);
        if (!success) return NotFound(new { title = "Yêu cầu không tồn tại hoặc đã được xử lý." });
        return Ok(new { success = true, message = "Từ chối yêu cầu môn học." });
    }
}

public sealed record RejectSubjectRequestPayload(string? ReviewNote);
