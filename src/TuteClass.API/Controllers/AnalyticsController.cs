using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TuteClass.Application.Services.Analytics;

namespace TuteClass.API.Controllers;

/// <summary>
/// Skeleton HTTP API for Analytics. Add endpoints here — do not create another controller for this module.
/// </summary>
[Authorize]
[ApiController]
[Route("api/analytics")]
public sealed class AnalyticsController(IAnalyticsService service) : ControllerBase
{
    // Injected for upcoming endpoints — extend this controller only.
    private readonly IAnalyticsService _service = service;
}
