using TuteClass.API.Contracts.Classes;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TuteClass.Application.Services.ClassTerms;
using TuteClass.Application.Services.ClassTerms.Models;
using TuteClass.Domain.Enums;

namespace TuteClass.API.Controllers;

/// <summary>Kỳ / đợt dạy của giáo viên — gốc của cây quản lý lớp (Kỳ → Khối → Lớp).</summary>
[Authorize(Roles = RoleNames.Teacher)]
[ApiController]
[Route("api/class-terms")]
public sealed class ClassTermsController(IClassTermService service) : ControllerBase
{
    [HttpGet]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<ClassTermDto>>> GetMine(CancellationToken cancellationToken)
        => Ok(await service.GetMyTermsAsync(cancellationToken));

    [HttpPost]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<ClassTermDto>> Create([FromBody] SaveClassTermRequest request, CancellationToken cancellationToken)
        => StatusCode(StatusCodes.Status201Created,
            await service.CreateAsync(new SaveClassTermInput(request.Name, request.StartDate, request.EndDate), cancellationToken));

    [HttpPut("{termId:guid}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<ClassTermDto>> Update(Guid termId, [FromBody] SaveClassTermRequest request, CancellationToken cancellationToken)
        => Ok(await service.UpdateAsync(termId, new SaveClassTermInput(request.Name, request.StartDate, request.EndDate), cancellationToken));

    [HttpDelete("{termId:guid}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<DeleteClassTermResultDto>> Delete(Guid termId, CancellationToken cancellationToken)
        => Ok(await service.DeleteAsync(termId, cancellationToken));

    [HttpPut("classes/{classId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> AssignClass(Guid classId, [FromBody] AssignClassTermRequest request, CancellationToken cancellationToken)
    {
        await service.AssignClassAsync(classId, request.TermId, cancellationToken);
        return NoContent();
    }
}
