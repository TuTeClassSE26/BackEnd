using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.Services.Assignments.Models.AiContracts;
using TuteClass.Application.Services.EssayGrading;
using TuteClass.Application.Services.EssayGrading.Models;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Users;

namespace TuteClass.Application.UnitTests.Services.EssayGrading;

public sealed class TeacherReferenceTests
{
    private readonly Guid assignmentId = Guid.NewGuid(), questionId = Guid.NewGuid(), teacherId = Guid.NewGuid();
    private readonly Mock<IAssignmentRepository> repository = new();
    private readonly Mock<IEssayGradingAiClient> ai = new();
    private readonly Mock<IObjectStorageService> storage = new();
    private readonly Mock<IOutboxRepository> outbox = new();
    private readonly Mock<IExamImportJobRepository> imports = new();
    private readonly EssayGradingService service;
    private string? persisted;
    private string? storedRubric;
    private readonly JsonSerializerOptions json = new(JsonSerializerDefaults.Web);

    public TeacherReferenceTests()
    {
        var user = new Mock<ICurrentUser>();
        user.SetupGet(u => u.IsAuthenticated).Returns(true);
        user.SetupGet(u => u.UserId).Returns(Guid.NewGuid());
        var users = new Mock<IUserRepository>();
        users.Setup(u => u.GetTeacherProfileByUserIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TeacherProfile { TeacherId = teacherId });
        repository.Setup(r => r.GetAssignmentByIdAsync(assignmentId, true, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new Assignment { AssignmentId = assignmentId, CreatedByTeacherId = teacherId,
                Questions = [new AssignmentQuestion { QuestionId = questionId, AssignmentId = assignmentId, QuestionType = "ESSAY", Content = "x² = 1", Score = 10, TeacherReferenceJson = persisted, Rubric = storedRubric }] });
        repository.Setup(r => r.CompareExchangeTeacherReferenceAsync(questionId, It.IsAny<string?>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid _, string? expected, string value, CancellationToken _) =>
            {
                if (persisted != expected) return false;
                persisted = value;
                return true;
            });
        ai.Setup(a => a.ExtractTeacherReferenceAsync(It.IsAny<ExtractTeacherReferenceRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ExtractTeacherReferenceRequest r, CancellationToken _) => Response(r));
        ai.Setup(a => a.GenerateRubricAsync(It.IsAny<GenerateRubricAiRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new GenerateRubricAiResponse(null, null, null, null, null, "x = ±1",
                new SolutionMethodAiDto("M01", "Solution", true, [new SemanticCheckpointAiDto(1, "Solve", "x = ±1", MaxScore: 10)])));
        service = new(repository.Object, imports.Object, outbox.Object, Mock.Of<IUnitOfWork>(), ai.Object,
            storage.Object, NullLogger<EssayGradingService>.Instance, user.Object, users.Object, Mock.Of<IAssignmentService>(),
            Mock.Of<IClassRepository>(), Options.Create(new ObjectStorageOptions { BucketName = "shared" }));
    }

    private static ExtractTeacherReferenceResponse Response(ExtractTeacherReferenceRequest r, string status = "ready", string? solution = "x = ±1")
        => new(1, r.JobId, r.AssignmentId, r.QuestionId, r.ReferenceVersion, status,
            JsonSerializer.SerializeToElement(new { text = r.TeacherReference.Text, attachments = new object[0] }), solution,
            JsonSerializer.SerializeToElement(new { key = $"content/{r.JobId}/teacher-reference.json" }));

    private async Task<TeacherReferenceState> Draft() => await service.UpdateTeacherReferenceAsync(assignmentId, questionId, new(0, "Teacher solution", []));
    private async Task<TeacherReferenceState> Approved()
    {
        var draft = await Draft();
        var result = await service.ExtractTeacherReferenceAsync(assignmentId, questionId, new(draft.ReferenceVersion));
        return await service.ApproveTeacherReferenceAsync(assignmentId, questionId, new(result.ReferenceVersion, result.JobId, "Reviewed x = ±1"));
    }

    [Fact]
    public async Task ReadyRequiresApproval_AndRegenerationReloadsApprovedText()
    {
        await Draft();
        var extracted = await service.ExtractTeacherReferenceAsync(assignmentId, questionId, new(1));
        Assert.Null(extracted.ApprovedSolution);
        await Assert.ThrowsAsync<BadRequestException>(() => service.GenerateRubricAsync(new("Problem", 10, null, assignmentId, questionId)));
        await service.ApproveTeacherReferenceAsync(assignmentId, questionId, new(1, extracted.JobId, "Reviewed solution"));
        await service.GenerateRubricAsync(new("Problem", 10, null, assignmentId, questionId, RawSolution: "Stale client text"));
        ai.Verify(a => a.GenerateRubricAsync(It.Is<GenerateRubricAiRequest>(r => r.RawSolution == "Reviewed solution"), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ReviewRequiredKeepsPartialOutput_AndNeedsExplicitCorrectedApproval()
    {
        await Draft();
        ai.Setup(a => a.ExtractTeacherReferenceAsync(It.IsAny<ExtractTeacherReferenceRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ExtractTeacherReferenceRequest r, CancellationToken _) => Response(r, "reviewRequired", null));
        var result = await service.ExtractTeacherReferenceAsync(assignmentId, questionId, new(1));
        Assert.Equal("reviewRequired", result.Status);
        Assert.Null(result.Extraction!.RawSolution);
        Assert.Equal("Teacher solution", result.Extraction.TeacherReference.GetProperty("text").GetString());
        await Assert.ThrowsAsync<ValidationException>(() => service.ApproveTeacherReferenceAsync(assignmentId, questionId, new(1, result.JobId, " ")));
        var approved = await service.ApproveTeacherReferenceAsync(assignmentId, questionId, new(1, result.JobId, "Manually corrected solution"));
        Assert.Equal("approved", approved.Status);
    }

    [Fact]
    public async Task SourceEditInvalidatesApproval_AndRejectsOldApproval()
    {
        var approved = await Approved();
        var changed = await service.UpdateTeacherReferenceAsync(assignmentId, questionId, new(1, "New text", []));
        Assert.Equal(2, changed.ReferenceVersion);
        Assert.NotEqual(approved.JobId, changed.JobId);
        Assert.Null(changed.ApprovedSolution);
        Assert.Null(changed.Extraction);
        await Assert.ThrowsAsync<ConflictException>(() => service.ApproveTeacherReferenceAsync(assignmentId, questionId, new(1, approved.JobId, "Old solution")));
    }

    [Fact]
    public async Task LateOcrResponseCannotReplaceNewRevision()
    {
        await Draft();
        ai.Setup(a => a.ExtractTeacherReferenceAsync(It.IsAny<ExtractTeacherReferenceRequest>(), It.IsAny<CancellationToken>()))
            .Returns(async (ExtractTeacherReferenceRequest r, CancellationToken _) =>
            {
                await service.UpdateTeacherReferenceAsync(assignmentId, questionId, new(1, "New revision", []));
                return Response(r);
            });
        await Assert.ThrowsAsync<ConflictException>(() => service.ExtractTeacherReferenceAsync(assignmentId, questionId, new(1)));
        var current = await service.GetTeacherReferenceAsync(assignmentId, questionId);
        Assert.Equal(2, current.ReferenceVersion);
        Assert.Equal("draft", current.Status);
        Assert.Null(current.Extraction);
    }

    [Fact]
    public async Task ExtractionFailurePreservesSources_AndCanRetrySameRevision()
    {
        var draft = await Draft();
        ai.SetupSequence(a => a.ExtractTeacherReferenceAsync(It.IsAny<ExtractTeacherReferenceRequest>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new ServiceUnavailableException("Unavailable"))
            .ReturnsAsync(Response(new(draft.JobId, assignmentId, questionId, 1, new(draft.Text, []))));
        await Assert.ThrowsAsync<ServiceUnavailableException>(() => service.ExtractTeacherReferenceAsync(assignmentId, questionId, new(1)));
        Assert.Equal("Teacher solution", (await service.GetTeacherReferenceAsync(assignmentId, questionId)).Text);
        Assert.Equal("ready", (await service.ExtractTeacherReferenceAsync(assignmentId, questionId, new(1))).Status);
    }

    [Fact]
    public async Task RejectsForeignAttachmentWithoutChangingRevision()
    {
        await Draft();
        await Assert.ThrowsAsync<BadRequestException>(() => service.UpdateTeacherReferenceAsync(assignmentId, questionId, new(1, "text", [Guid.NewGuid()])));
        Assert.Equal(1, (await service.GetTeacherReferenceAsync(assignmentId, questionId)).ReferenceVersion);
    }

    [Fact]
    public async Task UploadUsesImmutableServerKey_DeletionInvalidatesOcr()
    {
        using var file = new MemoryStream("%PDF-1.7\nreference"u8.ToArray());
        var uploaded = await service.UploadTeacherReferenceAsync(assignmentId, questionId, 0, file, "answer.pdf", file.Length);
        var attachment = Assert.Single(uploaded.Attachments);
        Assert.StartsWith($"teacher-references/{assignmentId:D}/{questionId:D}/revision-1/", attachment.Source.Key);
        storage.Verify(s => s.UploadAsync(It.IsAny<Stream>(), "shared", attachment.Source.Key, "application/pdf", It.IsAny<CancellationToken>()), Times.Once);
        var removed = await service.UpdateTeacherReferenceAsync(assignmentId, questionId, new(1, "", []));
        Assert.Empty(removed.Attachments);
        Assert.Equal(2, removed.ReferenceVersion);
        await Assert.ThrowsAsync<BadRequestException>(() => service.ExtractTeacherReferenceAsync(assignmentId, questionId, new(2)));
    }

    [Theory]
    [InlineData("answer.pdf")]
    [InlineData("answer.docx")]
    [InlineData("answer.png")]
    public async Task UploadRejectsFakeFileContent(string name)
    {
        using var file = new MemoryStream("not a document"u8.ToArray());
        await Assert.ThrowsAsync<BadRequestException>(() => service.UploadTeacherReferenceAsync(assignmentId, questionId, 0, file, name, file.Length));
        storage.Verify(s => s.UploadAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task UnauthorizedQuestionDoesNotUploadOrCallAi()
    {
        await Assert.ThrowsAsync<NotFoundException>(() => service.GetTeacherReferenceAsync(assignmentId, Guid.NewGuid()));
        ai.Verify(a => a.ExtractTeacherReferenceAsync(It.IsAny<ExtractTeacherReferenceRequest>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task BatchIncludesApprovedSolutionOnQuestion_AndSnapshotsReference()
    {
        await Approved();
        await service.GenerateRubricsBatchAsync(new(AssignmentId: assignmentId));
        outbox.Verify(o => o.AddAsync(It.Is<TuteClass.Domain.Entities.Messaging.OutboxMessage>(m => m.EventType == "RubricBatchGenerateRequested"
            && m.Payload.Contains("Reviewed x =") && m.Payload.Contains("rawSolution")), It.IsAny<CancellationToken>()), Times.Once);
        outbox.Verify(o => o.AddAsync(It.Is<TuteClass.Domain.Entities.Messaging.OutboxMessage>(m => m.EventType == "RubricGenerationSnapshot"
            && m.Payload.Contains("teacherReferenceJson")), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task BatchForEverything_SkipsOfficialRubric_ButExplicitQuestionRegenerates()
    {
        await Approved();
        storedRubric = JsonSerializer.Serialize(new RubricDto(Guid.NewGuid(), assignmentId, questionId, true, null,
            [new(1, "Teacher step", 10m)], 10m, DateTime.UtcNow), json);

        var all = await service.GenerateRubricsBatchAsync(new(AssignmentId: assignmentId));
        Assert.Equal(0, all.TotalQuestions);
        outbox.Verify(o => o.AddAsync(It.Is<TuteClass.Domain.Entities.Messaging.OutboxMessage>(m => m.EventType == "RubricBatchGenerateRequested"),
            It.IsAny<CancellationToken>()), Times.Never);

        await service.GenerateRubricsBatchAsync(new(AssignmentId: assignmentId, QuestionIds: [questionId.ToString()]));
        outbox.Verify(o => o.AddAsync(It.Is<TuteClass.Domain.Entities.Messaging.OutboxMessage>(m => m.EventType == "RubricBatchGenerateRequested"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task BatchToleratesMalformedStoredRubric()
    {
        await Approved();
        storedRubric = "{not json";
        await service.GenerateRubricsBatchAsync(new(AssignmentId: assignmentId));
        outbox.Verify(o => o.AddAsync(It.Is<TuteClass.Domain.Entities.Messaging.OutboxMessage>(m => m.EventType == "RubricBatchGenerateRequested"),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task BatchRejectsUnapprovedReferenceWithoutQueueing()
    {
        await Draft();
        await Assert.ThrowsAsync<BadRequestException>(() => service.GenerateRubricsBatchAsync(new(AssignmentId: assignmentId)));
        outbox.Verify(o => o.AddAsync(It.IsAny<TuteClass.Domain.Entities.Messaging.OutboxMessage>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ImportBatchReadsApprovedReferenceFromLinkedCanonicalDraft()
    {
        await Approved();
        var jobId = Guid.NewGuid();
        imports.Setup(r => r.GetByIdAsync(jobId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ExamImportJob { JobId = jobId, TeacherId = teacherId, AssignmentId = assignmentId,
                ResultBucket = "shared", ResultKey = "result.json" });
        imports.Setup(r => r.GetCorrectionsByJobIdAsync(jobId, It.IsAny<CancellationToken>())).ReturnsAsync([]);
        storage.Setup(s => s.DownloadAsync("shared", "result.json", It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(new { questions = new[] {
                new { questionId, questionType = "ESSAY", content = "x² = 1", score = 10, orderIndex = 0 } } })));
        var result = await service.GenerateRubricsBatchAsync(new(JobId: jobId));
        Assert.Equal(jobId, result.JobId);
        Assert.Null(result.AssignmentId);
        outbox.Verify(o => o.AddAsync(It.Is<TuteClass.Domain.Entities.Messaging.OutboxMessage>(m => m.EventType == "RubricBatchGenerateRequested"
            && m.Payload.Contains("Reviewed x =") && m.Payload.Contains("rawSolution")), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GenerationRejectsReferenceChangedWhileAiWasRunning()
    {
        await Approved();
        ai.Setup(a => a.GenerateRubricAsync(It.IsAny<GenerateRubricAiRequest>(), It.IsAny<CancellationToken>()))
            .Returns(async (GenerateRubricAiRequest _, CancellationToken _) =>
            {
                await service.UpdateTeacherReferenceAsync(assignmentId, questionId, new(1, "Changed solution", []));
                return new GenerateRubricAiResponse(null, null, null, null, null, "Old answer",
                    new SolutionMethodAiDto("M01", "Old solution", true, [new SemanticCheckpointAiDto(1, "Solve", "Old", MaxScore: 10)]));
            });
        await Assert.ThrowsAsync<ConflictException>(() => service.GenerateRubricAsync(new("Problem", 10, null, assignmentId, questionId)));
    }

    [Fact]
    public async Task ExtractionRejectsWrongResponseIdentity()
    {
        await Draft();
        ai.Setup(a => a.ExtractTeacherReferenceAsync(It.IsAny<ExtractTeacherReferenceRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ExtractTeacherReferenceRequest r, CancellationToken _) => Response(r) with { QuestionId = Guid.NewGuid() });
        await Assert.ThrowsAsync<ServiceUnavailableException>(() => service.ExtractTeacherReferenceAsync(assignmentId, questionId, new(1)));
        Assert.Equal("extractionFailed", (await service.GetTeacherReferenceAsync(assignmentId, questionId)).Status);
    }

    [Fact]
    public async Task OtherTeacherCannotReadReference()
    {
        repository.Setup(r => r.GetAssignmentByIdAsync(assignmentId, true, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Assignment { AssignmentId = assignmentId, CreatedByTeacherId = Guid.NewGuid() });
        await Assert.ThrowsAsync<ForbiddenException>(() => service.GetTeacherReferenceAsync(assignmentId, questionId));
    }

    [Fact]
    public async Task ClearedManagedReferenceDoesNotReuseStaleClientSolution()
    {
        await Approved();
        await service.UpdateTeacherReferenceAsync(assignmentId, questionId, new(1, "", []));
        await service.GenerateRubricAsync(new("Problem", 10, null, assignmentId, questionId,
            RawSolution: "Deleted OCR text", ExistingSolutionKey: "Deleted fallback"));
        ai.Verify(a => a.GenerateRubricAsync(It.Is<GenerateRubricAiRequest>(r => r.RawSolution == null && r.ExistingSolutionKey == null),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task PreviewSignsOnlyActiveOwnedAttachment()
    {
        using var file = new MemoryStream("%PDF-1.7\nreference"u8.ToArray());
        var state = await service.UploadTeacherReferenceAsync(assignmentId, questionId, 0, file, "answer.pdf", file.Length);
        var attachment = state.Attachments.Single();
        repository.Setup(r => r.FindTeacherReferenceQuestionAsync(attachment.AttachmentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AssignmentQuestion { AssignmentId = assignmentId, QuestionId = questionId });
        storage.Setup(s => s.ExistsAsync("shared", attachment.Source.Key, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        storage.Setup(s => s.GetPresignedUrlAsync("shared", attachment.Source.Key, TimeSpan.FromMinutes(15), It.IsAny<CancellationToken>()))
            .ReturnsAsync("https://storage.test/answer.pdf?signed=1");
        var preview = await service.GetTeacherReferencePreviewAsync(attachment.AttachmentId);
        Assert.Equal(attachment.AttachmentId, preview.AttachmentId);
        Assert.Equal("answer.pdf", preview.FileName);
        Assert.StartsWith("https://storage.test/", preview.Url);
        await service.UpdateTeacherReferenceAsync(assignmentId, questionId, new(1, "", []));
        await Assert.ThrowsAsync<NotFoundException>(() => service.GetTeacherReferencePreviewAsync(attachment.AttachmentId));
        storage.Verify(s => s.GetPresignedUrlAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task PreviewDoesNotSignAnotherTeachersAttachment()
    {
        var attachmentId = Guid.NewGuid();
        repository.Setup(r => r.FindTeacherReferenceQuestionAsync(attachmentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AssignmentQuestion { AssignmentId = assignmentId, QuestionId = questionId });
        repository.Setup(r => r.GetAssignmentByIdAsync(assignmentId, true, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Assignment { AssignmentId = assignmentId, CreatedByTeacherId = Guid.NewGuid() });
        await Assert.ThrowsAsync<ForbiddenException>(() => service.GetTeacherReferencePreviewAsync(attachmentId));
        storage.Verify(s => s.GetPresignedUrlAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()), Times.Never);
    }
}
