using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using TuteClass.API.Contracts.Assignments;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.Services.Materials;
using TuteClass.Application.Services.Materials.Models;
using TuteClass.Domain.Enums;

namespace TuteClass.API.Controllers;

[Authorize(Roles = RoleNames.Student)]
[ApiController]
[Route("api/student")]
public sealed class StudentExamsController(IAssignmentService studentExamService, IMaterialService materialService) : ControllerBase
{
    [HttpPost("attempts/{attemptId:guid}/questions/{questionId:guid}/files/{attachmentId:guid}/ocr")]
    public async Task<ActionResult<TuteClass.Application.Services.EssayGrading.Models.OcrProcessResultDto>> OcrEssayAnswerAttachment(
        Guid attemptId, Guid questionId, Guid attachmentId, CancellationToken cancellationToken)
        => Ok(await studentExamService.OcrEssayAnswerAttachmentAsync(attemptId, questionId, attachmentId, cancellationToken));

    [HttpPost("attempts/{attemptId:guid}/violations")]
    [ProducesResponseType(typeof(ViolationResultDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<ViolationResultDto>> ReportViolation(
        [FromRoute] Guid attemptId,
        [FromHeader(Name = "Idempotency-Key")] Guid idempotencyKey,
        [FromBody] ReportViolationRequest request,
        CancellationToken cancellationToken)
        => Ok(await studentExamService.ReportViolationAsync(attemptId,
            new ReportViolationInput(request.Type, request.IncidentId, idempotencyKey, request.ClientOccurredAt), cancellationToken));

    [HttpGet("exams")]
    [ProducesResponseType(typeof(IReadOnlyList<StudentExamSummaryResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<StudentExamSummaryResponse>>> GetPublishedExams(
        CancellationToken cancellationToken,
        [FromQuery] Guid? classId = null)
    {
        var exams = classId.HasValue
            ? await studentExamService.GetPublishedExamsAsync(classId.Value, cancellationToken)
            : await studentExamService.GetPublishedExamsAsync(cancellationToken);

        var response = exams.Select(e => new StudentExamSummaryResponse(
            ExamId: e.ExamId,
            ClassId: e.ClassId,
            Name: e.Name,
            Description: e.Description,
            ClassName: e.ClassName,
            SubjectName: e.SubjectName,
            QuestionCount: e.QuestionCount,
            DurationMinutes: e.DurationMinutes,
            TotalScore: e.TotalScore,
            AvailableFrom: e.AvailableFrom,
            AvailableUntil: e.AvailableUntil,
            AttemptStatus: e.AttemptStatus,
            LatestAttemptId: e.LatestAttemptId, AllStudentsCompleted: e.AllStudentsCompleted, CanViewScore: e.CanViewScore, Score: e.Score)).ToList();

        return Ok(response);
    }

    [HttpGet("materials")]
    [ProducesResponseType(typeof(IReadOnlyList<StudentSharedMaterialDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<StudentSharedMaterialDto>>> GetSharedMaterials(
        CancellationToken cancellationToken,
        [FromQuery] Guid? classId = null)
        => Ok(await materialService.ListForStudentAsync(classId, cancellationToken));

    [HttpGet("dashboard")]
    [ProducesResponseType(typeof(StudentDashboardDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<StudentDashboardDto>> GetDashboard(
        CancellationToken cancellationToken,
        [FromQuery] Guid? classId = null,
        [FromQuery] string? range = null)
        => Ok(await studentExamService.GetStudentDashboardAsync(classId, range, cancellationToken));

    [HttpGet("exams/{examId:guid}")]
    [ProducesResponseType(typeof(StudentExamDetailResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StudentExamDetailResponse>> GetExamDetail(
        [FromRoute] Guid examId,
        CancellationToken cancellationToken)
    {
        var exam = await studentExamService.GetExamDetailAsync(examId, cancellationToken);

        return Ok(new StudentExamDetailResponse(
            ExamId: exam.ExamId,
            ClassId: exam.ClassId,
            Name: exam.Name,
            Description: exam.Description,
            ClassName: exam.ClassName,
            SubjectName: exam.SubjectName,
            DurationMinutes: exam.DurationMinutes,
            QuestionCount: exam.QuestionCount,
            TotalScore: exam.TotalScore,
            AvailableFrom: exam.AvailableFrom,
            AvailableUntil: exam.AvailableUntil,
            AttemptStatus: exam.AttemptStatus,
            CurrentAttemptId: exam.CurrentAttemptId));
    }

    [HttpPost("exams/{examId:guid}/attempts")]
    [ProducesResponseType(typeof(StudentAttemptStartResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<StudentAttemptStartResponse>> StartAttempt(
        [FromRoute] Guid examId,
        CancellationToken cancellationToken)
    {
        var result = await studentExamService.StartAttemptAsync(examId, cancellationToken);

        return Ok(new StudentAttemptStartResponse(
            AttemptId: result.AttemptId,
            ExamId: result.ExamId,
            ExamName: result.ExamName,
            StartedAt: result.StartedAt,
            ExpiresAt: result.ExpiresAt,
            DurationMinutes: result.DurationMinutes,
            Status: result.Status,
            ViolationCount: result.ViolationCount, SessionStatus: result.SessionStatus, SubmitReason: result.SubmitReason));
    }

    [HttpGet("attempts/{attemptId:guid}")]
    [ProducesResponseType(typeof(StudentAttemptResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StudentAttemptResponse>> GetAttemptQuestions(
        [FromRoute] Guid attemptId,
        CancellationToken cancellationToken)
    {
        var attempt = await studentExamService.GetAttemptQuestionsAsync(attemptId, cancellationToken);

        var questions = attempt.Questions.Select(q => new StudentQuestionResponse(
            QuestionId: q.QuestionId,
            OrderIndex: q.OrderIndex,
            QuestionType: q.QuestionType,
            Content: q.Content,
            Score: q.Score,
            Choices: q.Choices.Select(c => new StudentChoiceResponse(
                OptionId: c.OptionId,
                Content: c.Content,
                OrderIndex: c.OrderIndex)).ToList(),
            Visual: q.Visual)).ToList();

        var savedAnswers = attempt.SavedAnswers.Select(a => new StudentSavedAnswerResponse(
            QuestionId: a.QuestionId,
            SelectedOptionId: a.SelectedOptionId,
            AnswerText: a.AnswerText,
            Attachments: a.Attachments?.Select(file => new StudentAnswerAttachmentResponse(
                file.AttachmentId,
                file.FileName,
                file.OriginalName,
                file.ContentType,
                file.SizeBytes,
                file.Url,
                file.PreviewUrl)).ToList())).ToList();

        return Ok(new StudentAttemptResponse(
            AttemptId: attempt.AttemptId,
            ExamId: attempt.ExamId,
            ExamTitle: attempt.ExamTitle,
            StartedAt: attempt.StartedAt,
            ExpiresAt: attempt.ExpiresAt,
            DurationMinutes: attempt.DurationMinutes,
            Status: attempt.Status,
            Questions: questions,
            SavedAnswers: savedAnswers,
            ViolationCount: attempt.ViolationCount, SessionStatus: attempt.SessionStatus, SubmitReason: attempt.SubmitReason,
            FigureUrls: attempt.FigureUrls,
            FigurePreviewUrls: attempt.FigurePreviewUrls));
    }

    [HttpPut("attempts/{attemptId:guid}/answers/{questionId:guid}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult> SaveAnswer(
        [FromRoute] Guid attemptId,
        [FromRoute] Guid questionId,
        [FromBody] SaveStudentAnswerRequest request,
        CancellationToken cancellationToken)
    {
        var input = new SaveStudentAnswerInput(
            SelectedOptionId: request.SelectedOptionId,
            AnswerText: request.AnswerText);

        await studentExamService.SaveAnswerAsync(attemptId, questionId, input, cancellationToken);

        return Ok(new { Message = "Câu trả lời đã được lưu thành công." });
    }

    [HttpPost("attempts/{attemptId:guid}/answers/{questionId:guid}/files")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(6_000_000)]
    [ProducesResponseType(typeof(StudentAnswerAttachmentResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<StudentAnswerAttachmentResponse>> UploadEssayAnswerFile(
        [FromRoute] Guid attemptId,
        [FromRoute] Guid questionId,
        [FromForm] ExamImportFigureUploadRequest request,
        CancellationToken cancellationToken)
    {
        if (request.File is null || request.File.Length == 0)
        {
            throw new BadRequestException("Tệp đính kèm không được để trống.", "EMPTY_FIGURE_FILE");
        }

        await using var stream = request.File.OpenReadStream();
        var result = await studentExamService.UploadEssayAnswerFileAsync(
            attemptId,
            questionId,
            new ExamImportFigureUploadInput(
                stream,
                request.File.FileName,
                request.File.ContentType,
                request.File.Length),
            cancellationToken);

        return Ok(new StudentAnswerAttachmentResponse(
            result.AttachmentId,
            result.FileName,
            result.OriginalName,
            result.ContentType,
            result.SizeBytes,
            result.Url,
            result.PreviewUrl));
    }

    [HttpGet("attempts/{attemptId:guid}/questions/{questionId:guid}/files/{attachmentId:guid}/content")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetReviewAttachmentFile(
        [FromRoute] Guid attemptId,
        [FromRoute] Guid questionId,
        [FromRoute] Guid attachmentId,
        CancellationToken cancellationToken)
    {
        var file = await studentExamService.GetStudentAttemptAttachmentFileAsync(
            attemptId, questionId, attachmentId, cancellationToken);
        return File(file.Content, file.ContentType);
    }

    [HttpGet("attempts/{attemptId:guid}/questions/{questionId:guid}/files/{attachmentId:guid}/docx-preview")]
    [ProducesResponseType(typeof(DocxStructuredPreviewDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DocxStructuredPreviewDto>> GetReviewDocxPreview(
        [FromRoute] Guid attemptId,
        [FromRoute] Guid questionId,
        [FromRoute] Guid attachmentId,
        CancellationToken cancellationToken)
        => Ok(await studentExamService.GetStudentAttemptDocxPreviewAsync(
            attemptId, questionId, attachmentId, cancellationToken));

    [HttpDelete("attempts/{attemptId:guid}/answers/{questionId:guid}/files/{attachmentId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> DeleteEssayAnswerFile(
        [FromRoute] Guid attemptId,
        [FromRoute] Guid questionId,
        [FromRoute] Guid attachmentId,
        CancellationToken cancellationToken)
    {
        await studentExamService.DeleteEssayAnswerFileAsync(
            attemptId,
            questionId,
            attachmentId,
            cancellationToken);
        return NoContent();
    }

    [HttpPost("attempts/{attemptId:guid}/submit")]
    [ProducesResponseType(typeof(StudentAttemptResultResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<StudentAttemptResultResponse>> SubmitAttempt(
        [FromRoute] Guid attemptId,
        CancellationToken cancellationToken)
    {
        var result = await studentExamService.SubmitAttemptAsync(attemptId, cancellationToken);

        return Ok(new StudentAttemptResultResponse(
            AttemptId: result.AttemptId,
            ExamId: result.ExamId,
            ExamTitle: result.ExamTitle,
            Status: result.Status,
            Score: result.Score,
            TotalScore: result.TotalScore,
            CorrectCount: result.CorrectCount,
            WrongCount: result.WrongCount,
            UnansweredCount: result.UnansweredCount,
            TotalQuestions: result.TotalQuestions,
            StartedAt: result.StartedAt,
            SubmittedAt: result.SubmittedAt,
            DurationSeconds: result.DurationSeconds,
            ViolationCount: result.ViolationCount, SessionStatus: result.SessionStatus, SubmitReason: result.SubmitReason, AllStudentsCompleted: result.AllStudentsCompleted, CanViewScore: result.CanViewScore, Questions: result.Questions, TeacherFeedback: result.TeacherFeedback));
    }

    [HttpGet("attempts/{attemptId:guid}/result")]
    [ProducesResponseType(typeof(StudentAttemptResultResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<StudentAttemptResultResponse>> GetAttemptResult(
        [FromRoute] Guid attemptId,
        CancellationToken cancellationToken)
    {
        var result = await studentExamService.GetAttemptResultAsync(attemptId, cancellationToken);

        return Ok(new StudentAttemptResultResponse(
            AttemptId: result.AttemptId,
            ExamId: result.ExamId,
            ExamTitle: result.ExamTitle,
            Status: result.Status,
            Score: result.Score,
            TotalScore: result.TotalScore,
            CorrectCount: result.CorrectCount,
            WrongCount: result.WrongCount,
            UnansweredCount: result.UnansweredCount,
            TotalQuestions: result.TotalQuestions,
            StartedAt: result.StartedAt,
            SubmittedAt: result.SubmittedAt,
            DurationSeconds: result.DurationSeconds,
            ViolationCount: result.ViolationCount, SessionStatus: result.SessionStatus, SubmitReason: result.SubmitReason, AllStudentsCompleted: result.AllStudentsCompleted, CanViewScore: result.CanViewScore, Questions: result.Questions, TeacherFeedback: result.TeacherFeedback));
    }
}
