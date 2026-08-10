using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TuteClass.Application.Services.Materials;

namespace TuteClass.API.Controllers;

/// <summary>
/// Skeleton HTTP API for Materials. Add endpoints here — do not create another controller for this module.
/// </summary>
[Authorize]
[ApiController]
[Route("api/materials")]
public sealed class MaterialsController(IMaterialService service) : ControllerBase
{
    // Injected for upcoming endpoints — extend this controller only.
    private readonly IMaterialService _service = service;
}
