using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TuteClass.Application.Services.Classes;
using TuteClass.Application.Services.Classes.Models;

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
    [ProducesResponseType(typeof(StudentClassOverviewDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StudentClassOverviewDto>> GetStudentClassOverview(
        [FromQuery] Guid? classId,
        CancellationToken cancellationToken)
    {
        var result = await service.GetStudentClassOverviewAsync(
            new GetStudentClassOverviewInput(classId),
            cancellationToken);
        return Ok(result);
    }
}
