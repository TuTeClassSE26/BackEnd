using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TuteClass.Application.Services.QuestionBank;

namespace TuteClass.API.Controllers;

/// <summary>
/// Skeleton HTTP API for QuestionBank. Add endpoints here — do not create another controller for this module.
/// </summary>
[Authorize]
[ApiController]
[Route("api/question-bank")]
public sealed class QuestionBankController(IQuestionBankService service) : ControllerBase
{
    // Injected for upcoming endpoints — extend this controller only.
    private readonly IQuestionBankService _service = service;
}
