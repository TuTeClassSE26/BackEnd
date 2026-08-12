using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TuteClass.API.Contracts.Classes;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Classes;
using TuteClass.Application.Services.Classes.Models;
using TuteClass.Domain.Enums;

namespace TuteClass.API.Controllers;

/// <summary>
/// REST API for Classes.
/// </summary>
[Authorize(Roles = RoleNames.Teacher)]
[ApiController]
[Route("api/classes")]
public sealed class ClassesController(IClassService service) : ControllerBase
{
    private readonly IClassService _service = service;

    [HttpGet("create-options")]
    [ProducesResponseType(typeof(CreateClassOptionsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<CreateClassOptionsDto>> GetCreateClassOptions(
        CancellationToken cancellationToken)
    {
        var result = await _service.GetCreateClassOptionsAsync(cancellationToken);
        return Ok(result);
    }

    [HttpPost]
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
                request.Settings.AllowStudentViewGrades,
                request.Settings.AllowFeedActivity);

        var input = new CreateClassInput(
            request.ClassName,
            request.ImageUrl,
            request.SubjectId,
            request.GradeLevel,
            request.Description,
            settingsInput);

        var result = await _service.CreateClassAsync(input, cancellationToken);

        return StatusCode(StatusCodes.Status201Created, result);
    }

    [HttpPost("images")]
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
        var result = await _service.UploadClassImageAsync(
            new UploadClassImageInput(stream, file.FileName, file.ContentType),
            cancellationToken);

        return Ok(new UploadClassImageResponse(result.ImageUrl));
    }
}
