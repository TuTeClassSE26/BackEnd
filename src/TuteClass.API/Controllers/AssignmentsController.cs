using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TuteClass.Application.Services.Assignments;

namespace TuteClass.API.Controllers;

/// <summary>
/// Skeleton HTTP API for Assignments. Add endpoints here — do not create another controller for this module.
/// </summary>
[Authorize]
[ApiController]
[Route("api/assignments")]
public sealed class AssignmentsController(IAssignmentService service) : ControllerBase
{
    // Injected for upcoming endpoints — extend this controller only.
    private readonly IAssignmentService _service = service;
}
