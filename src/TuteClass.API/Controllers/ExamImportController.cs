using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TuteClass.API.Contracts.ExamImports;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.ExamImports;
using TuteClass.Application.Services.ExamImports.Models;
using TuteClass.Domain.Enums;

namespace TuteClass.API.Controllers;

[Authorize(Roles = RoleNames.Teacher)]
[ApiController]
[Route("api/exam-imports")]
public sealed class ExamImportController(IExamImportService examImportService) : ControllerBase
{
    [HttpPost]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(typeof(ExamImportUploadResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<ExamImportUploadResponse>> UploadExamImport(
        [FromForm] ExamImportUploadRequest request,
        CancellationToken cancellationToken)
    {
        if (request.File is null || request.File.Length == 0)
        {
            throw new BadRequestException("Tệp đề thi không được để trống.", "EMPTY_EXAM_FILE");
        }

        await using var stream = request.File.OpenReadStream();
        var input = new UploadExamImportInput(
            stream,
            request.File.FileName,
            request.File.ContentType,
            request.File.Length,
            request.ExamName,
            request.SubjectId,
            request.GradeId,
            request.SessionId);

        var result = await examImportService.UploadExamImportAsync(input, cancellationToken);

        return Ok(new ExamImportUploadResponse(
            result.JobId,
            result.ExamName,
            result.SubjectId,
            result.GradeId,
            result.SessionId,
            result.FileName,
            result.FileSizeBytes,
            result.ContentType,
            result.Status,
            result.Progress,
            result.OriginalBucket,
            result.OriginalKey,
            result.Message));
    }

    [HttpGet("{jobId:guid}")]
    [ProducesResponseType(typeof(ExamImportJobStatusResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ExamImportJobStatusResponse>> GetJobStatus(
        [FromRoute] Guid jobId,
        CancellationToken cancellationToken)
    {
        var result = await examImportService.GetJobStatusAsync(jobId, cancellationToken);

        ExamImportJobErrorResponse? errorResponse = null;
        if (result.Error is not null)
        {
            errorResponse = new ExamImportJobErrorResponse(result.Error.Code, result.Error.Message);
        }

        return Ok(new ExamImportJobStatusResponse(
            JobId: result.JobId,
            Status: result.Status,
            Progress: result.Progress,
            CurrentStage: result.CurrentStage,
            PreviewAvailable: result.PreviewAvailable,
            CompletedAt: result.CompletedAt,
            Error: errorResponse));
    }
}
