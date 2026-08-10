using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TuteClass.Application.Services.Subjects;

namespace TuteClass.API.Controllers;

/// <summary>
/// Skeleton HTTP API for Subjects. Add endpoints here — do not create another controller for this module.
/// </summary>
[Authorize]
[ApiController]
[Route("api/subjects")]
public sealed class SubjectsController(ISubjectService service) : ControllerBase
{
    // Injected for upcoming endpoints — extend this controller only.
    private readonly ISubjectService _service = service;
}
