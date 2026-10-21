using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TuteClass.Application.Services.Curriculum;
using TuteClass.Application.Services.Curriculum.Models;
using TuteClass.Domain.Enums;

namespace TuteClass.API.Controllers;

[Authorize(Roles = RoleNames.Teacher)]
[ApiController]
[Route("api/curriculum")]
public sealed class CurriculumController(ICurriculumCatalog curriculumCatalog) : ControllerBase
{
    [HttpGet("series")]
    [ProducesResponseType(typeof(IReadOnlyList<TextbookSeriesItemDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<TextbookSeriesItemDto>>> ListSeries(
        [FromQuery] Guid subjectId,
        [FromQuery] string gradeId,
        CancellationToken cancellationToken)
    {
        var series = await curriculumCatalog.ListSeriesAsync(subjectId, gradeId, cancellationToken);
        return Ok(series);
    }

    [HttpGet("tree")]
    [ProducesResponseType(typeof(CurriculumTreeDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<CurriculumTreeDto>> GetTree(
        [FromQuery] Guid subjectId,
        [FromQuery] string gradeId,
        [FromQuery] Guid textbookSeriesId,
        CancellationToken cancellationToken)
    {
        var tree = await curriculumCatalog.GetTreeAsync(subjectId, gradeId, textbookSeriesId, cancellationToken);
        return Ok(tree);
    }
}
