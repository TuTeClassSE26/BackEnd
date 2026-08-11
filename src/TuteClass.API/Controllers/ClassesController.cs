using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TuteClass.API.Contracts.Classes;
using TuteClass.Application.Services.Classes;
using TuteClass.Application.Services.Classes.Models;

namespace TuteClass.API.Controllers;

/// <summary>
/// Skeleton HTTP API for Classes. Add endpoints here - do not create another controller for this module.
/// </summary>
[Authorize]
[ApiController]
[Route("api/classes")]
public sealed class ClassesController(IClassService service) : ControllerBase
{
    [HttpPost("{classId:guid}/invitations")]
    [ProducesResponseType(typeof(ClassInvitationDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ClassInvitationDto>> GenerateInvitation(
        Guid classId,
        [FromBody] GenerateClassInvitationRequest request,
        CancellationToken cancellationToken)
    {
        var result = await service.GenerateInvitationAsync(
            classId,
            new GenerateClassInvitationInput(request.MaxUses, request.ExpiresAt),
            cancellationToken);

        return CreatedAtAction(
            nameof(GenerateInvitation),
            new { classId, invitationId = result.InvitationId },
            result);
    }
}
