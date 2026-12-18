using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Application.Services.Assignments.Models.AiContracts;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.Messaging;
using TuteClass.Infrastructure.Persistence;
using TuteClass.Infrastructure.Repositories;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class StemVisualIntegrationTests : IAsyncLifetime
{
    private readonly ApplicationDbContext db = new(new DbContextOptionsBuilder<ApplicationDbContext>()
        .UseInMemoryDatabase(Guid.NewGuid().ToString()).ConfigureWarnings(w => w.Ignore(InMemoryEventId.TransactionIgnoredWarning, CoreEventId.ManyServiceProvidersCreatedWarning)).Options);
    private readonly Mock<IObjectStorageService> storage = new();
    private readonly Mock<ICurrentUser> current = new();
    private readonly Mock<IUserRepository> users = new();
    private readonly Dictionary<string, byte[]> objects = [];
    private readonly StemVisualOptions config = new() { Enabled = true, ProfilesAccepted = true, AcceptedTemplates = new() { ["test-template"] = "1" } };
    private readonly Guid userId = Guid.NewGuid();
    private readonly Guid teacherId = Guid.NewGuid();
    private ExamImportJob job = null!;
    private StemVisualService service = null!;
    private static readonly JsonSerializerOptions json = StemVisualContract.JsonOptions;

    public async Task InitializeAsync()
    {
        current.SetupGet(x => x.IsAuthenticated).Returns(true);
        current.SetupGet(x => x.UserId).Returns(userId);
        users.Setup(x => x.GetTeacherProfileByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new TeacherProfile { TeacherId = teacherId });
        storage.Setup(x => x.UploadImmutableAsync(It.IsAny<Stream>(), "test", It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Returns(async (Stream stream, string bucket, string key, string mime, CancellationToken ct) =>
            {
                using var output = new MemoryStream(); await stream.CopyToAsync(output, ct);
                objects.TryAdd(key, output.ToArray());
            });
        storage.Setup(x => x.DownloadAsync("test", It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string bucket, string key, CancellationToken ct) => objects.TryGetValue(key, out var bytes) ? new MemoryStream(bytes) : null);
        storage.Setup(x => x.GetPresignedUrlAsync("test", It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((string bucket, string key, TimeSpan expiry, CancellationToken ct) => "https://storage.test/" + key);
        job = new ExamImportJob { JobId = Guid.NewGuid(), TeacherId = teacherId, Source = ExamImportSource.AiGenerate, ExamName = "STEM", Status = ExamImportStatus.ReviewRequired };
        db.Add(job);
        db.Add(new TeacherProfile { TeacherId = teacherId, UserId = userId });
        await db.SaveChangesAsync();
        service = new(new StemVisualRepository(db), db, storage.Object, Options.Create(new ObjectStorageOptions { BucketName = "test" }),
            Options.Create(config), current.Object, users.Object, NullLogger<StemVisualService>.Instance);
    }
    public Task DisposeAsync() => db.DisposeAsync().AsTask();
    private static JsonElement Mcq(int sequence = 7) => JsonSerializer.SerializeToElement(new
    {
        sequence, questionType = "mcq", stem = "Cho tam giác vuông. Tính cạnh?", score = 1,
        verificationStatus = "passed", rejectReasons = Array.Empty<string>(),
        choices = new[] { new { label = "A", content = "3" }, new { label = "B", content = "4" } },
        correctLabels = new[] { "B" }, modelAnswer = "A", solution = "Cạnh bằng 4."
    });
    private static Assignment Publication(VisualOperation op) => new() { Questions = [new AssignmentQuestion
    {
        QuestionId = op.QuestionId, Content = Mcq().GetProperty("stem").GetString()!, QuestionType = "MCQ",
        Options = [new() { Content = "3", IsCorrect = false, OrderIndex = 1 }, new() { Content = "4", IsCorrect = true, OrderIndex = 2 }]
    }] };
    private async Task<(Guid QuestionId, string SnapshotHash)> GenerateNeedsReview()
    {
        var question = JsonSerializer.SerializeToElement(new
        {
            sequence = 8, questionType = "mcq", stem = "Cho tam giác vuông. Tính cạnh?", score = 1,
            verificationStatus = "needs_review", rejectReasons = new[] { "needs_review" },
            choices = new[] { new { label = "A", content = "3" }, new { label = "B", content = "4" } },
            correctLabels = new[] { "B" }, modelAnswer = "A", solution = "Cạnh bằng 4."
        });
        await service.PrepareGenerationAsync(job, [question], default); await db.SaveChangesAsync();
        var identity = await db.Set<ReviewQuestionIdentity>().SingleAsync();
        var revision = await db.Set<ReviewQuestionRevision>().SingleAsync(x => x.QuestionId == identity.QuestionId && x.QuestionVersion == 1);
        return (identity.QuestionId, revision.SnapshotHash);
    }
    private async Task<VisualOperation> Generate()
    {
        await service.PrepareGenerationAsync(job, [Mcq()], default); await db.SaveChangesAsync();
        return await db.Set<VisualOperation>().SingleAsync();
    }
    private static VisualBinding Binding(VisualOperation o) => new()
    {
        MessageId = Guid.NewGuid(), JobId = o.VisualJobId, RequestedAt = DateTime.UtcNow,
        OperationId = o.OperationId, AssignmentJobId = o.AssignmentJobId, SourceSequence = o.SourceSequence,
        QuestionId = o.QuestionId, QuestionVersion = o.QuestionVersion, QuestionSnapshotHash = o.SnapshotHash,
        SnapshotHashProfile = o.HashProfile, VisualId = o.VisualId, VisualVersion = o.VisualVersion
    };
    private VisualArtifactRef Artifact(VisualOperation op, string name, string mime, byte[] bytes)
    {
        var key = $"stem-visual/{op.OperationId}/{op.VisualId}/{op.VisualVersion}/{name}";
        objects[key] = bytes;
        return new(config.StorageProfileId, key, mime, StemSnapshotProfile.Hash(bytes), bytes.Length);
    }
    private async Task<VisualCompletedEvent> Completed(VisualOperation op, string[]? gates = null)
    {
        var output = Artifact(op, "output.svg", "image/svg+xml", Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\"/>"));
        var revision = await db.Set<ReviewQuestionRevision>().SingleAsync(x => x.QuestionId == op.QuestionId && x.QuestionVersion == op.QuestionVersion);
        var data = Artifact(op, "data.json", "application/json", Encoding.UTF8.GetBytes("{}"));
        var verificationReports = (gates ?? ["G7", "G8", "G9"]).Select(g => new
        {
            gateId = g, passed = true, verifierVersion = "test-1", op.OperationId, op.QuestionId, op.QuestionVersion,
            questionSnapshotHash = op.SnapshotHash, op.VisualId, op.VisualVersion, ruleCodes = new[] { "verified" }
        }).ToArray();
        var reportRef = Artifact(op, "reports.json", "application/json", JsonSerializer.SerializeToUtf8Bytes(verificationReports, json));
        var auditRef = Artifact(op, "audit.json", "application/json", JsonSerializer.SerializeToUtf8Bytes(new
        { op.OperationId, questionSnapshotHash = op.SnapshotHash, rendererVersion = "1", configVersion = "1" }, json));
        var manifest = JsonSerializer.SerializeToElement(new
        {
            op.OperationId, op.AssignmentJobId, op.SourceSequence, op.QuestionId, op.QuestionVersion, op.VisualId, op.VisualVersion,
            questionSnapshotHash = op.SnapshotHash, snapshotHashProfile = op.HashProfile,
            necessity = op.Policy == "required" ? "required" : "optional", status = "REVIEW_REQUIRED",
            templateId = "test-template", templateVersion = "1", schemaVersion = 2, rendererVersion = "1", configVersion = "1",
            problemHash = data.ChecksumSha256, requirementHash = data.ChecksumSha256, specHash = data.ChecksumSha256,
            inputHash = op.RequestHash, outputHash = output.ChecksumSha256,
            snapshotRef = JsonSerializer.Deserialize<VisualArtifactRef>(revision.SnapshotRefJson, json),
            problemRef = data, requirementRef = data, specRef = data, reportRef, auditRef, outputRef = output,
            verificationReports
        }, json);
        var manifestRef = Artifact(op, "manifest.json", "application/json", Encoding.UTF8.GetBytes(manifest.GetRawText()));
        return CopyBinding<VisualCompletedEvent>(Binding(op)) with { Necessity = op.Policy == "required" ? "required" : "optional", Manifest = manifest, ManifestRef = manifestRef };
    }
    private static T CopyBinding<T>(VisualBinding b) => JsonSerializer.Deserialize<T>(JsonSerializer.Serialize(b, json), json)!;
    private VisualSelectionInput Selection(VisualOperation op)
    {
        var output = JsonSerializer.Deserialize<VisualArtifactRef>(db.Set<VisualCandidate>().Single(x => x.OperationId == op.OperationId).OutputRefJson, json)!;
        return new(op.QuestionVersion, op.SnapshotHash, op.VisualId, op.VisualVersion, output.ChecksumSha256);
    }
    private Task Send<T>(string route, T evt) => service.ProcessEventAsync("ai.visual.generate." + route, JsonSerializer.SerializeToUtf8Bytes(evt, json), default);

    [Fact]
    public async Task GetReview_QuestionWithoutVisualIdentity_ReturnsDisabledReview()
    {
        var questionId = Guid.NewGuid();

        var review = await service.GetReviewAsync(job.JobId, questionId, default);

        review.QuestionId.Should().Be(questionId);
        review.Candidates.Should().BeEmpty();
        review.Visual!.GenerationStatus.Should().Be(StemVisualStatus.Disabled);
        review.Visual.CanRegenerate.Should().BeFalse();
        review.Visual.CanConfirmQuestion.Should().BeFalse();
        review.Visual.ActiveOperationId.Should().BeNull();
    }

    [Fact]
    public async Task SourceSequence_IdentityRawAndDurableSnapshotsSurviveReplay()
    {
        var parsed = await service.PrepareGenerationAsync(job, [Mcq(7), Mcq(2)], default);
        await db.SaveChangesAsync();
        var again = await service.PrepareGenerationAsync(job, [Mcq(7), Mcq(2)], default);
        again.Questions!.Select(q => q.QuestionId).Should().Equal(parsed.Questions!.Select(q => q.QuestionId));
        again.Questions!.Select(q => q.Sequence).Should().Equal(7, 2);
        again.Questions!.Select(q => q.OrderIndex).Should().Equal(1, 2);
        db.Set<VisualOperation>().Count().Should().Be(2);
        db.OutboxMessages.Count().Should().Be(2);
        var revision = await db.Set<ReviewQuestionRevision>().FirstAsync();
        JsonDocument.Parse(revision.RawQuestionJson).RootElement.GetProperty("modelAnswer").GetString().Should().Be("A");
        JsonDocument.Parse(revision.SnapshotJson).RootElement.GetProperty("correctLabels")[0].GetString().Should().Be("B");
        foreach (var message in db.OutboxMessages)
        {
            var request = JsonSerializer.Deserialize<VisualGenerateRequest>(message.Payload, json)!;
            request.VisualPolicy.Should().Be("auto");
            request.QuestionSnapshot.Should().BeNull();
            objects.Should().ContainKey(request.SnapshotArtifactRef!.ObjectKey);
            request.JobId.Should().NotBe(job.JobId);
        }
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("duplicate")]
    [InlineData("zero")]
    [InlineData("unknown")]
    public async Task InvalidSourceContractRejected(string mode)
    {
        var q = JsonNode.Parse(Mcq().GetRawText())!.AsObject();
        if (mode == "missing") q.Remove("sequence");
        if (mode == "zero") q["sequence"] = 0;
        if (mode == "unknown") q["questionType"] = "other";
        JsonElement[] raw = mode == "duplicate" ? [Mcq(), Mcq()] : [JsonSerializer.SerializeToElement(q)];
        await Assert.ThrowsAsync<ExamImportEventContractException>(() => service.PrepareGenerationAsync(job, raw, default));
        objects.Should().BeEmpty();
    }

    [Fact]
    public async Task ChangedGenerationReplayConflicts()
    {
        await Generate();
        await Assert.ThrowsAsync<ConflictException>(() => service.ValidateGenerationReplayAsync(job, [Mcq(8)], default));
    }

    [Fact]
    public async Task FeatureOffStoresIdentityButDoesNotEnqueue()
    {
        config.Enabled = false;
        await service.PrepareGenerationAsync(job, [Mcq()], default); await db.SaveChangesAsync();
        db.Set<ReviewQuestionIdentity>().Count().Should().Be(1);
        db.OutboxMessages.Should().BeEmpty();
    }

    [Fact]
    public async Task ProductionProducerRequiresAcceptedProfiles()
    {
        config.ProfilesAccepted = false;
        await Assert.ThrowsAsync<ConflictException>(() => service.PrepareGenerationAsync(job, [Mcq()], default));
        db.OutboxMessages.Should().BeEmpty();
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("duplicate")]
    [InlineData("checksum")]
    [InlineData("binding")]
    [InlineData("manifestBytes")]
    [InlineData("reportBytes")]
    [InlineData("unauthorizedPrefix")]
    [InlineData("canonicalProblem")]
    public async Task CompletedRequiresReportsIntegrityAndBinding(string failure)
    {
        var op = await Generate();
        var evt = await Completed(op, failure == "missing" ? ["G7", "G8"] : failure == "duplicate" ? ["G7", "G8", "G9", "G9"] : null);
        if (failure == "checksum")
        {
            var reference = JsonSerializer.Deserialize<VisualArtifactRef>(evt.Manifest.GetProperty("outputRef"), json)!;
            objects[reference.ObjectKey] = Encoding.UTF8.GetBytes("bad");
        }
        if (failure == "binding") evt = evt with { QuestionVersion = 2 };
        if (failure == "manifestBytes") objects[evt.ManifestRef!.ObjectKey] = Encoding.UTF8.GetBytes("{}");
        if (failure is "reportBytes" or "unauthorizedPrefix" or "canonicalProblem")
        {
            var manifest = JsonNode.Parse(evt.Manifest.GetRawText())!;
            if (failure == "unauthorizedPrefix") manifest["outputRef"]!["objectKey"] = "private/teacher-reference.svg";
            if (failure == "canonicalProblem") manifest["problemHash"] = new string('a', 64);
            if (failure == "reportBytes") manifest["reportRef"] = JsonSerializer.SerializeToNode(Artifact(op, "bad-report.json", "application/json", Encoding.UTF8.GetBytes("[]")), json);
            var changed = JsonSerializer.SerializeToElement(manifest);
            var manifestRef = Artifact(op, "changed-manifest.json", "application/json", Encoding.UTF8.GetBytes(changed.GetRawText()));
            evt = evt with { Manifest = changed, ManifestRef = manifestRef };
        }
        await Assert.ThrowsAsync<ExamImportEventContractException>(() => Send("completed", evt));
        db.Set<VisualCandidate>().Should().BeEmpty();
    }

    [Fact]
    public async Task CompletionApprovesOptionalNativeSvgOutput()
    {
        var op = await Generate();
        var output = Artifact(op, "output.svg", "image/svg+xml", Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\"/>"));
        var revision = await db.Set<ReviewQuestionRevision>().SingleAsync(x => x.QuestionId == op.QuestionId && x.QuestionVersion == op.QuestionVersion);
        var data = Artifact(op, "data.json", "application/json", Encoding.UTF8.GetBytes("{}"));
        var verificationReports = new[] { "G7", "G8", "G9" }.Select(g => new
        {
            gateId = g, passed = true, verifierVersion = "test-1", op.OperationId, op.QuestionId, op.QuestionVersion,
            questionSnapshotHash = op.SnapshotHash, op.VisualId, op.VisualVersion, ruleCodes = new[] { "verified" }
        }).ToArray();
        var reportRef = Artifact(op, "reports.json", "application/json", JsonSerializer.SerializeToUtf8Bytes(verificationReports, json));
        var auditRef = Artifact(op, "audit.json", "application/json", JsonSerializer.SerializeToUtf8Bytes(new
        { op.OperationId, questionSnapshotHash = op.SnapshotHash, rendererVersion = "1", configVersion = "1" }, json));
        var manifest = JsonSerializer.SerializeToElement(new
        {
            op.OperationId, op.AssignmentJobId, op.SourceSequence, op.QuestionId, op.QuestionVersion, op.VisualId, op.VisualVersion,
            questionSnapshotHash = op.SnapshotHash, snapshotHashProfile = op.HashProfile,
            necessity = "optional", status = "REVIEW_REQUIRED",
            templateId = "test-template", templateVersion = "1", schemaVersion = 2, rendererVersion = "1", configVersion = "1",
            problemHash = data.ChecksumSha256, requirementHash = data.ChecksumSha256, specHash = data.ChecksumSha256,
            inputHash = op.RequestHash, outputHash = output.ChecksumSha256,
            snapshotRef = JsonSerializer.Deserialize<VisualArtifactRef>(revision.SnapshotRefJson, json),
            problemRef = data, requirementRef = data, specRef = data, reportRef, auditRef, outputRef = output,
            verificationReports
        }, json);
        var manifestRef = Artifact(op, "manifest.json", "application/json", Encoding.UTF8.GetBytes(manifest.GetRawText()));
        var evt = CopyBinding<VisualCompletedEvent>(Binding(op)) with { Necessity = "optional", Manifest = manifest, ManifestRef = manifestRef };

        await Send("completed", evt);
        await db.SaveChangesAsync();

        var candidate = await db.Set<VisualCandidate>().SingleOrDefaultAsync(x => x.OperationId == op.OperationId);
        candidate.Should().NotBeNull();
        candidate!.Status.Should().Be(StemVisualStatus.Approved);
    }

    [Fact]
    public async Task CompletionAutoSavesApprovedOutputForStudent()
    {
        var op = await Generate(); var evt = await Completed(op);
        await Send("completed", evt);
        var identity = await db.Set<ReviewQuestionIdentity>().SingleAsync();
        identity.ApprovedOperationId.Should().Be(op.OperationId);
        var assignment = Publication(op);
        db.Set<VisualCandidate>().Single().ApprovedByUserId.Should().Be(userId);
        await service.ValidateAndPinPublicationAsync(job, assignment, default);
        var question = assignment.Questions.Single();
        question.PublishedVisualOperationId.Should().Be(op.OperationId);
        var safe = await service.GetPublishedAsync(question, default);
        safe!.MimeType.Should().Be("image/svg+xml");
        safe.Placement.Should().Be("afterStemBeforeChoices");
    }

    [Fact]
    public async Task SameOperationTerminalDuplicatesDedup_ProgressCannotReopen_ConflictRejected()
    {
        var op = await Generate(); var evt = await Completed(op);
        await Send("completed", evt); await Send("completed", evt);
        await Send("completed", evt with { MessageId = Guid.NewGuid() });
        await Send("progress", CopyBinding<VisualProgressEvent>(Binding(op)) with { Stage = "render", Attempt = 1 });
        db.Set<VisualCandidate>().Count().Should().Be(1); op.Status.Should().Be("REVIEW_REQUIRED");
        await Assert.ThrowsAsync<ConflictException>(() => Send("failed", CopyBinding<VisualFailedEvent>(Binding(op)) with { FailedStage = "G9", ErrorCode = "BAD", Attempt = 1 }));
    }

    // MCQ choices without any correct answer: an incomplete question that must be confirmed by the teacher.
    private static readonly object[] NoCorrectChoices =
    [
        new { label = "A", content = "Đáp án A", isCorrect = false },
        new { label = "B", content = "Đáp án B", isCorrect = false },
    ];

    [Fact]
    public async Task CompleteEdit_IsAutoAttestedAndStaysPublishable()
    {
        var op = await Generate();
        var edit = JsonSerializer.SerializeToElement(new
        {
            content = "Đề đã sửa đầy đủ", expectedQuestionVersion = 1, expectedSnapshotHash = op.SnapshotHash,
            choices = new object[]
            {
                new { label = "A", content = "Đáp án A", isCorrect = true },
                new { label = "B", content = "Đáp án B", isCorrect = false },
            }
        });
        await service.InvalidateEditAsync(job.JobId, op.QuestionId, edit, default);
        await db.SaveChangesAsync();

        var revision = db.Set<ReviewQuestionRevision>().Single(x => x.QuestionVersion == 2);
        var attestation = JsonDocument.Parse(revision.SnapshotJson).RootElement.GetProperty("teacherVerification");
        attestation.GetProperty("verifiedByUserId").GetGuid().Should().Be(userId);
        (await service.GetReviewAsync(job.JobId, op.QuestionId, default)).Visual!.CanConfirmQuestion.Should().BeFalse();
    }

    [Fact]
    public async Task EditWhileRenderingCreatesUnverifiedRevision_LateCompletionStillApplies()
    {
        var op = await Generate(); var evt = await Completed(op);
        var edit = JsonSerializer.SerializeToElement(new { content = "Đề đã sửa", expectedQuestionVersion = 1, expectedSnapshotHash = op.SnapshotHash });
        await service.InvalidateEditAsync(job.JobId, op.QuestionId, edit, default); await db.SaveChangesAsync();
        await Send("completed", evt);
        // Edits never invalidate visuals: the newest regenerate request still lands as the approved image.
        db.Set<VisualCandidate>().Single().Status.Should().Be("APPROVED");
        var revision = db.Set<ReviewQuestionRevision>().Single(x => x.QuestionVersion == 2);
        JsonDocument.Parse(revision.SnapshotJson).RootElement.GetProperty("stem").GetString().Should().Be("Đề đã sửa");
        // The edited question is complete, so it is attested to the editing teacher automatically.
        var attestation = JsonDocument.Parse(revision.SnapshotJson).RootElement.GetProperty("teacherVerification");
        attestation.GetProperty("verifiedByUserId").GetGuid().Should().Be(userId);
        await Assert.ThrowsAsync<ConflictException>(() => service.ConfirmQuestionAsync(job.JobId, op.QuestionId,
            new(2, revision.SnapshotHash), default));
        (await service.RegenerateAsync(job.JobId, op.QuestionId, new(2, revision.SnapshotHash, "retry-edit"), default))
            .Should().NotBe(Guid.Empty);
    }

    [Fact]
    public async Task IncompleteEdit_NeedsExplicitFixBeforeRegenerate()
    {
        var op = await Generate();
        var edit = JsonSerializer.SerializeToElement(new { content = "Đề thiếu đáp án", choices = NoCorrectChoices, expectedQuestionVersion = 1, expectedSnapshotHash = op.SnapshotHash });
        await service.InvalidateEditAsync(job.JobId, op.QuestionId, edit, default); await db.SaveChangesAsync();
        var revision = db.Set<ReviewQuestionRevision>().Single(x => x.QuestionVersion == 2);
        JsonDocument.Parse(revision.SnapshotJson).RootElement.TryGetProperty("teacherVerification", out _).Should().BeFalse();
        await Assert.ThrowsAsync<ConflictException>(() => service.RegenerateAsync(job.JobId, op.QuestionId, new(2, revision.SnapshotHash, "retry-incomplete"), default));
        await Assert.ThrowsAsync<ConflictException>(() => service.ConfirmQuestionAsync(job.JobId, op.QuestionId, new(2, revision.SnapshotHash), default));
    }

    [Fact]
    public async Task UnchangedAutosaveKeepsVisualAndQuestionRevision()
    {
        var op = await Generate();
        await Send("completed", await Completed(op));
        var candidate = db.Set<VisualCandidate>().Single(x => x.OperationId == op.OperationId);
        var initialStatus = candidate.Status;
        var initialSelection = db.Set<ReviewQuestionIdentity>().Single(x => x.QuestionId == op.QuestionId).ApprovedOperationId;
        var edit = JsonSerializer.SerializeToElement(new
        {
            content = Mcq().GetProperty("stem").GetString(),
            expectedQuestionVersion = op.QuestionVersion,
            expectedSnapshotHash = op.SnapshotHash
        });

        await service.InvalidateEditAsync(job.JobId, op.QuestionId, edit, default);
        await db.SaveChangesAsync();

        db.Set<ReviewQuestionIdentity>().Single(x => x.QuestionId == op.QuestionId).CurrentVersion.Should().Be(1);
        db.Set<ReviewQuestionIdentity>().Single(x => x.QuestionId == op.QuestionId).ApprovedOperationId.Should().Be(initialSelection);
        candidate.Status.Should().Be(initialStatus);
        db.Set<ReviewQuestionRevision>().Count(x => x.QuestionId == op.QuestionId).Should().Be(1);
    }

    [Fact]
    public async Task EditorRewritingWhitespaceOrMathDelimitersKeepsVisualAndQuestionRevision()
    {
        var op = await Generate();
        await Send("completed", await Completed(op));
        var initialSelection = db.Set<ReviewQuestionIdentity>().Single(x => x.QuestionId == op.QuestionId).ApprovedOperationId;
        // Same words, different representation: CRLF, doubled spaces and a trailing newline are not a teacher edit.
        var stem = Mcq().GetProperty("stem").GetString()!;
        var rewritten = stem.Replace(" ", "  ").Replace("\n", "\r\n") + "\n";
        var edit = JsonSerializer.SerializeToElement(new
        {
            content = rewritten,
            expectedQuestionVersion = op.QuestionVersion,
            expectedSnapshotHash = op.SnapshotHash
        });

        await service.InvalidateEditAsync(job.JobId, op.QuestionId, edit, default);
        await db.SaveChangesAsync();

        db.Set<ReviewQuestionIdentity>().Single(x => x.QuestionId == op.QuestionId).CurrentVersion.Should().Be(1);
        db.Set<ReviewQuestionIdentity>().Single(x => x.QuestionId == op.QuestionId).ApprovedOperationId.Should().Be(initialSelection);
        db.Set<ReviewQuestionRevision>().Count(x => x.QuestionId == op.QuestionId).Should().Be(1);
    }

    [Fact]
    public async Task PublishAcceptsQuestionTextThatOnlyDiffersInWhitespaceFromTheVerifiedSnapshot()
    {
        var op = await Generate();
        await Send("completed", await Completed(op));
        var stem = Mcq().GetProperty("stem").GetString()!;
        var rewritten = stem.Replace(" ", "  ") + "\n";
        var edit = JsonSerializer.SerializeToElement(new
        {
            content = rewritten, expectedQuestionVersion = op.QuestionVersion, expectedSnapshotHash = op.SnapshotHash
        });
        await service.InvalidateEditAsync(job.JobId, op.QuestionId, edit, default);
        await db.SaveChangesAsync();

        // The published question stores the text the teacher saw; the verified snapshot keeps the original text.
        var assignment = Publication(op);
        assignment.Questions.Single().Content = rewritten;

        await service.ValidateAndPinPublicationAsync(job, assignment, default);

        assignment.Questions.Single().PublishedVisualOperationId.Should().Be(op.OperationId);
    }

    [Fact]
    public async Task ChangedAnswerKeepsApprovedImageApprovedAndPublishable()
    {
        var op = await Generate();
        await Send("completed", await Completed(op));
        var edit = JsonSerializer.SerializeToElement(new
        {
            content = Mcq().GetProperty("stem").GetString(),
            explanation = "Lời giải đã sửa.",
            expectedQuestionVersion = op.QuestionVersion,
            expectedSnapshotHash = op.SnapshotHash
        });
        await service.InvalidateEditAsync(job.JobId, op.QuestionId, edit, default);
        await db.SaveChangesAsync();

        var review = await service.GetReviewAsync(job.JobId, op.QuestionId, default);
        review.QuestionVersion.Should().Be(2);
        review.Candidates.Single(x => x.OperationId == op.OperationId).Status.Should().Be(StemVisualStatus.Approved);
        review.Candidates.Single(x => x.OperationId == op.OperationId).OutputUrl.Should().NotBeNull();
        review.Visual!.ApprovedCandidate.Should().NotBeNull();
        review.Visual.CanRemove.Should().BeFalse("an older-version approval is removed through reject");

        var assignment = Publication(op);
        await service.ValidateAndPinPublicationAsync(job, assignment, default);
        var published = assignment.Questions.Single();
        published.PublishedVisualOperationId.Should().Be(op.OperationId);
        published.PublishedQuestionVersion.Should().Be(op.QuestionVersion);

        await service.RejectAsync(job.JobId, op.QuestionId,
            new(op.QuestionVersion, op.SnapshotHash, op.VisualId, op.VisualVersion,
                review.Candidates.Single(x => x.OperationId == op.OperationId).OutputHash), default);
        var afterDelete = await service.GetReviewAsync(job.JobId, op.QuestionId, default);
        afterDelete.Candidates.Single(x => x.OperationId == op.OperationId).Status.Should().Be(StemVisualStatus.Rejected);
        afterDelete.Visual!.ApprovedCandidate.Should().BeNull();
    }

    [Fact]
    public async Task EditThatChangesTheFigureBlocksPublishUntilTheImageIsRedrawnOrRemoved()
    {
        var op = await Generate();
        await Send("completed", await Completed(op));
        const string editedStem = "Cho tam giác ABC vuông tại A có AB = 5 cm. Tính cạnh?";
        await service.InvalidateEditAsync(job.JobId, op.QuestionId, JsonSerializer.SerializeToElement(new
        {
            content = editedStem, expectedQuestionVersion = op.QuestionVersion, expectedSnapshotHash = op.SnapshotHash
        }), default);
        await db.SaveChangesAsync();
        var review = await service.GetReviewAsync(job.JobId, op.QuestionId, default);
        review.FigureEdit!.Level.Should().Be(FigureEditImpact.LevelFigure);

        var assignment = Publication(op);
        assignment.Questions.Single().Content = editedStem;
        var blocked = await Assert.ThrowsAsync<StemVisualValidationException>(() =>
            service.ValidateAndPinPublicationAsync(job, assignment, default));
        blocked.Code.Should().Be("VISUAL_OUTDATED_BY_EDIT");

        await service.RejectAsync(job.JobId, op.QuestionId,
            new(op.QuestionVersion, op.SnapshotHash, op.VisualId, op.VisualVersion,
                review.Candidates.Single(x => x.OperationId == op.OperationId).OutputHash), default);
        await service.ValidateAndPinPublicationAsync(job, assignment, default);
        assignment.Questions.Single().PublishedVisualOperationId.Should().BeNull();
    }

    [Fact]
    public async Task UnansweredGenerationPastDeadlineReadsAsFailedAndCanBeRegenerated()
    {
        var op = await Generate();
        (await service.GetReviewAsync(job.JobId, op.QuestionId, default)).Visual!.GenerationStatus
            .Should().Be(StemVisualStatus.Pending);

        // The worker never answers (message dead-lettered): past the deadline it must not read "generating" forever.
        op.DeadlineAt = DateTime.UtcNow - StemVisualService.OverdueGrace - TimeSpan.FromMinutes(1);
        await db.SaveChangesAsync();
        var review = await service.GetReviewAsync(job.JobId, op.QuestionId, default);

        review.Visual!.GenerationStatus.Should().Be(StemVisualStatus.Failed);
        review.Visual.Issues.Should().ContainSingle(x => x.Code == "VISUAL_TIMEOUT");
        review.Visual.CanRegenerate.Should().BeTrue();
        db.Set<VisualOperation>().Single(x => x.OperationId == op.OperationId).Status
            .Should().Be(StemVisualStatus.Pending, "only the displayed status changes; a late outcome still applies");
    }

    [Fact]
    public async Task ApprovedImageSurvivesTwoEditsAndStaysReadableForStudents()
    {
        var op = await Generate();
        await Send("completed", await Completed(op));
        for (var version = 1; version <= 2; version++)
        {
            var current = db.Set<ReviewQuestionRevision>().Single(x => x.QuestionVersion == version);
            var edit = JsonSerializer.SerializeToElement(new
            {
                content = Mcq().GetProperty("stem").GetString(), explanation = $"Lời giải lần {version}",
                expectedQuestionVersion = version, expectedSnapshotHash = current.SnapshotHash
            });
            await service.InvalidateEditAsync(job.JobId, op.QuestionId, edit, default);
            await db.SaveChangesAsync();
        }
        var review = await service.GetReviewAsync(job.JobId, op.QuestionId, default);
        review.QuestionVersion.Should().Be(3);
        review.Visual!.ApprovedCandidate!.OperationId.Should().Be(op.OperationId);

        var assignment = Publication(op);
        await service.ValidateAndPinPublicationAsync(job, assignment, default);
        var published = await service.GetPublishedAsync(assignment.Questions.Single(), default);
        published.Should().NotBeNull();
    }

    [Fact]
    public async Task DeletingCarriedImageLetsTheQuestionPublishAsPlainText()
    {
        var op = await Generate();
        await Send("completed", await Completed(op));
        var edit = JsonSerializer.SerializeToElement(new
        {
            content = Mcq().GetProperty("stem").GetString(), explanation = "Lời giải mới",
            expectedQuestionVersion = op.QuestionVersion, expectedSnapshotHash = op.SnapshotHash
        });
        await service.InvalidateEditAsync(job.JobId, op.QuestionId, edit, default);
        await db.SaveChangesAsync();
        var review = await service.GetReviewAsync(job.JobId, op.QuestionId, default);
        await service.RejectAsync(job.JobId, op.QuestionId,
            new(op.QuestionVersion, op.SnapshotHash, op.VisualId, op.VisualVersion,
                review.Candidates.Single(x => x.OperationId == op.OperationId).OutputHash), default);

        var assignment = Publication(op);
        await service.ValidateAndPinPublicationAsync(job, assignment, default);
        assignment.Questions.Single().PublishedVisualOperationId.Should().BeNull();
    }

    [Fact]
    public async Task SaveThatChangesNothingNeverConflictsOnStaleVersion()
    {
        var op = await Generate();
        await Send("completed", await Completed(op));
        var edit = JsonSerializer.SerializeToElement(new
        {
            content = Mcq().GetProperty("stem").GetString(),
            expectedQuestionVersion = 999, expectedSnapshotHash = "stale"
        });
        var act = () => service.InvalidateEditAsync(job.JobId, op.QuestionId, edit, default);
        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task CannotRegenerateReason_DistinguishesDisabledFeatureFromUnconfirmedQuestion()
    {
        // AI flagged the question as needs_review from the start, so the teacher must confirm it.
        var (questionId, snapshotHash) = await GenerateNeedsReview();

        var review = await service.GetReviewAsync(job.JobId, questionId, default);
        review.Visual!.CanRegenerate.Should().BeFalse();
        review.Visual.CannotRegenerateReason.Should().Be("Xác nhận câu hỏi trước khi tạo hình");

        var disabledService = new StemVisualService(new StemVisualRepository(db), db, storage.Object,
            Options.Create(new ObjectStorageOptions { BucketName = "test" }),
            Options.Create(new StemVisualOptions { Enabled = false }),
            current.Object, users.Object, NullLogger<StemVisualService>.Instance);
        var disabledReview = await disabledService.GetReviewAsync(job.JobId, questionId, default);
        disabledReview.Visual!.CanRegenerate.Should().BeFalse();
        disabledReview.Visual.CannotRegenerateReason.Should().Be("Tạo hình chưa được bật trên hệ thống");

        await service.ConfirmQuestionAsync(job.JobId, questionId, new(1, snapshotHash), default);
        var confirmedReview = await service.GetReviewAsync(job.JobId, questionId, default);
        confirmedReview.Visual!.CanRegenerate.Should().BeTrue();
        confirmedReview.Visual.CannotRegenerateReason.Should().BeNull();
    }

    [Fact]
    public async Task ConfirmAndRegenerate_CreatesConfirmedRevisionAndVisualInOneRequest()
    {
        var (questionId, snapshotHash) = await GenerateNeedsReview();
        var original = new { QuestionId = questionId };

        var operationId = await service.ConfirmQuestionAndRegenerateAsync(job.JobId, original.QuestionId,
            new(1, snapshotHash), "confirm-and-generate", default);

        var confirmed = db.Set<ReviewQuestionRevision>().Single(x => x.QuestionVersion == 2);
        var operation = db.Set<VisualOperation>().Single(x => x.OperationId == operationId);
        operation.QuestionVersion.Should().Be(2);
        operation.SnapshotHash.Should().Be(confirmed.SnapshotHash);
        (await service.GetReviewAsync(job.JobId, original.QuestionId, default)).Visual!.ActiveOperationId
            .Should().Be(operationId);
    }

    [Fact]
    public async Task RegenerateIdempotency_AndFailedBPreservesApprovedA()
    {
        var a = await Generate(); await Send("completed", await Completed(a));
        await service.ApproveAsync(job.JobId, a.QuestionId, Selection(a), default);
        var input = new VisualRegenerateInput(1, a.SnapshotHash, "second", a.VisualId, 1);
        var bId = await service.RegenerateAsync(job.JobId, a.QuestionId, input, default);
        (await service.RegenerateAsync(job.JobId, a.QuestionId, input, default)).Should().Be(bId);
        await Assert.ThrowsAsync<ConflictException>(() => service.RegenerateAsync(job.JobId, a.QuestionId, input with { SourceVisualId = null, SourceVisualVersion = null }, default));
        var b = await db.Set<VisualOperation>().SingleAsync(x => x.OperationId == bId);
        b.Policy.Should().Be("required");
        JsonSerializer.Deserialize<VisualGenerateRequest>(db.OutboxMessages.Single(x => x.AggregateId == bId.ToString()).Payload, json)!
            .VisualPolicy.Should().Be("required");
        await Send("failed", CopyBinding<VisualFailedEvent>(Binding(b)) with { FailedStage = "render", ErrorCode = "FAILED", Attempt = 1, Necessity = "required" });
        db.Set<ReviewQuestionIdentity>().Single().ApprovedOperationId.Should().Be(a.OperationId);
        var assignment = Publication(a);
        await service.ValidateAndPinPublicationAsync(job, assignment, default);
        assignment.Questions.Single().PublishedVisualOperationId.Should().Be(a.OperationId);
    }

    [Theory]
    [InlineData("NOT_REQUIRED")]
    [InlineData("DISABLED")]
    [InlineData("BLOCKED_BY_QUESTION")]
    [InlineData("STALE")]
    public async Task DecidedNullNecessityIsPreservedAndBlocksPublish(string status)
    {
        var op = await Generate();
        await Send("decided", CopyBinding<VisualDecidedEvent>(Binding(op)) with { Status = status, DecisionReason = "decision" });
        op.Status.Should().Be(status); op.Necessity.Should().BeNull();
        await Assert.ThrowsAsync<StemVisualValidationException>(() => service.ValidateAndPinPublicationAsync(job,
            new Assignment { Questions = [new AssignmentQuestion { QuestionId = op.QuestionId }] }, default));
    }

    /// <summary>
    /// Test report AI #1: an algebra question has no visual template. The renderer answers
    /// UNSUPPORTED, and that must not leave the teacher unable to publish (422 VISUAL_NOT_PUBLISHABLE).
    /// </summary>
    [Fact]
    public async Task UnsupportedVisualDoesNotBlockPublish()
    {
        var op = await Generate();
        await Send("decided", CopyBinding<VisualDecidedEvent>(Binding(op)) with { Status = "UNSUPPORTED", DecisionReason = "no template" });
        op.Status.Should().Be("UNSUPPORTED");
        var error = await Record.ExceptionAsync(() => service.ValidateAndPinPublicationAsync(job,
            new Assignment { Questions = [new AssignmentQuestion { QuestionId = op.QuestionId }] }, default));
        error.Should().NotBeOfType<StemVisualValidationException>();
    }

    /// <summary>
    /// A teacher asks for an illustration ("Tạo hình") on a geometry question whose data is contradictory, or the
    /// render fails. The stem alone is complete, so the question is still published as text and the failure is not
    /// shown as a blocking issue.
    /// </summary>
    [Fact]
    public async Task FailedIllustrationDoesNotBlockPublish()
    {
        var op = await Generate();
        var bId = await service.RegenerateAsync(job.JobId, op.QuestionId, new VisualRegenerateInput(1, op.SnapshotHash, "draw", null, null), default);
        var b = await db.Set<VisualOperation>().SingleAsync(x => x.OperationId == bId);
        await Send("failed", CopyBinding<VisualFailedEvent>(Binding(b)) with { FailedStage = "G3", ErrorCode = "PROBLEM_INVALID", Attempt = 1, Necessity = "required" });
        b.Status.Should().Be(StemVisualStatus.Failed);
        (await service.GetReviewAsync(job.JobId, op.QuestionId, default)).Visual.Issues.Should().BeEmpty();
        var error = await Record.ExceptionAsync(() => service.ValidateAndPinPublicationAsync(job,
            new Assignment { Questions = [new AssignmentQuestion { QuestionId = op.QuestionId }] }, default));
        error.Should().NotBeOfType<StemVisualValidationException>();
    }

    /// <summary>A failed figure that carries the student's data still blocks publishing.</summary>
    [Fact]
    public async Task FailedFigureWithStudentDataStillBlocksPublish()
    {
        var raw = JsonSerializer.SerializeToElement(new
        {
            sequence = 7, questionType = "mcq", stem = "Cho tam giác vuông như hình. Tính cạnh?", score = 1,
            verificationStatus = "passed", rejectReasons = Array.Empty<string>(),
            choices = new[] { new { label = "A", content = "3" }, new { label = "B", content = "4" } },
            correctLabels = new[] { "B" }, modelAnswer = "A", solution = "Cạnh bằng 4.",
            visualRole = StemSnapshotProfile.VisualRoleData, figureSource = "Tam giác ABC vuông tại A, AB = 3, AC = 4"
        });
        await service.PrepareGenerationAsync(job, [raw], default); await db.SaveChangesAsync();
        var op = await db.Set<VisualOperation>().SingleAsync();
        await Send("failed", CopyBinding<VisualFailedEvent>(Binding(op)) with { FailedStage = "render", ErrorCode = "FAILED", Attempt = 1, Necessity = "required" });
        (await service.GetReviewAsync(job.JobId, op.QuestionId, default)).Visual.Issues.Should().NotBeEmpty();
        await Assert.ThrowsAsync<StemVisualValidationException>(() => service.ValidateAndPinPublicationAsync(job,
            new Assignment { Questions = [new AssignmentQuestion { QuestionId = op.QuestionId }] }, default));
    }

    /// <summary>The teacher can turn a figure-data question whose figure failed into a complete text item.</summary>
    [Fact]
    public async Task FailedFigureWithStudentDataPublishesAsTextAfterTeacherDropsTheFigure()
    {
        const string fallback = "Cho tam giác ABC vuông tại A, AB = 3, AC = 4. Tính cạnh AC?";
        var raw = JsonSerializer.SerializeToElement(new
        {
            sequence = 7, questionType = "mcq", stem = "Cho tam giác vuông như hình. Tính cạnh AC?", score = 1,
            verificationStatus = "passed", rejectReasons = Array.Empty<string>(),
            choices = new[] { new { label = "A", content = "3" }, new { label = "B", content = "4" } },
            correctLabels = new[] { "B" }, modelAnswer = "B", solution = "Cạnh bằng 4.",
            visualRole = StemSnapshotProfile.VisualRoleData, figureSource = "Tam giác ABC vuông tại A, AB = 3, AC = 4",
            textFallbackStem = fallback
        });
        await service.PrepareGenerationAsync(job, [raw], default); await db.SaveChangesAsync();
        var op = await db.Set<VisualOperation>().SingleAsync();
        await Send("failed", CopyBinding<VisualFailedEvent>(Binding(op)) with { FailedStage = "render", ErrorCode = "FAILED", Attempt = 1, Necessity = "required" });

        var edit = JsonSerializer.SerializeToElement(new
        {
            content = fallback, dropFigure = true,
            expectedQuestionVersion = op.QuestionVersion, expectedSnapshotHash = op.SnapshotHash
        });
        await service.InvalidateEditAsync(job.JobId, op.QuestionId, edit, default);
        await db.SaveChangesAsync();

        var review = await service.GetReviewAsync(job.JobId, op.QuestionId, default);
        review.Snapshot!.Value.TryGetProperty("figureSource", out _).Should().BeFalse();
        review.RawQuestion!.Value.GetProperty("visualRole").GetString().Should().Be(StemSnapshotProfile.VisualRoleNone);
        var assignment = new Assignment { Questions = [new AssignmentQuestion
        {
            QuestionId = op.QuestionId, Content = fallback, QuestionType = "MCQ",
            Options = [new() { Content = "3", IsCorrect = false, OrderIndex = 1 }, new() { Content = "4", IsCorrect = true, OrderIndex = 2 }]
        }] };
        await service.ValidateAndPinPublicationAsync(job, assignment, default);
        assignment.Questions.Single().PublishedVisualOperationId.Should().BeNull();
    }

    /// <summary>A composite geometry problem states its data in words: its figure is always drawn, and a
    /// figure that cannot be drawn does not stop the question from being published as text.</summary>
    [Fact]
    public async Task ScaffoldFigureIsRequestedButItsFailureDoesNotBlockPublication()
    {
        const string stem = "Cho đường tròn (O; 5 cm), điểm A ngoài (O) với OA = 13 cm. Kẻ tiếp tuyến AB. Tính AB?";
        var raw = JsonSerializer.SerializeToElement(new
        {
            sequence = 8, questionType = "mcq", stem, score = 1,
            verificationStatus = "passed", rejectReasons = Array.Empty<string>(),
            choices = new[] { new { label = "A", content = "12 cm" }, new { label = "B", content = "10 cm" } },
            correctLabels = new[] { "A" }, modelAnswer = "A", solution = "AB = 12 cm.",
            visualRole = StemSnapshotProfile.VisualRoleScaffold,
            figureSource = "Cho đường tròn (O; 5 cm). Lấy điểm A nằm ngoài (O) sao cho OA = 13 cm. Kẻ tiếp tuyến AB với (O)."
        });
        await service.PrepareGenerationAsync(job, [raw], default); await db.SaveChangesAsync();
        var op = await db.Set<VisualOperation>().SingleAsync();
        op.Policy.Should().Be("required");
        var review = await service.GetReviewAsync(job.JobId, op.QuestionId, default);
        review.Snapshot!.Value.GetProperty("visualRole").GetString().Should().Be(StemSnapshotProfile.VisualRoleScaffold);
        review.Snapshot!.Value.GetProperty("figureSource").GetString().Should().StartWith("Cho đường tròn");

        await Send("failed", CopyBinding<VisualFailedEvent>(Binding(op)) with { FailedStage = "render", ErrorCode = "FAILED", Attempt = 1, Necessity = "required" });
        var assignment = new Assignment { Questions = [new AssignmentQuestion
        {
            QuestionId = op.QuestionId, Content = stem, QuestionType = "MCQ",
            Options = [new() { Content = "12 cm", IsCorrect = true, OrderIndex = 1 }, new() { Content = "10 cm", IsCorrect = false, OrderIndex = 2 }]
        }] };
        await service.ValidateAndPinPublicationAsync(job, assignment, default);
        assignment.Questions.Single().PublishedVisualOperationId.Should().BeNull();
    }

    private async Task<VisualOperation> GenerateScaffold(string stem, string figure)
    {
        var raw = JsonSerializer.SerializeToElement(new
        {
            sequence = 9, questionType = "mcq", stem, score = 1,
            verificationStatus = "passed", rejectReasons = Array.Empty<string>(),
            choices = new[] { new { label = "A", content = "12 cm" }, new { label = "B", content = "10 cm" } },
            correctLabels = new[] { "A" }, modelAnswer = "A", solution = "AB = 12 cm.",
            visualRole = StemSnapshotProfile.VisualRoleScaffold, figureSource = figure
        });
        await service.PrepareGenerationAsync(job, [raw], default); await db.SaveChangesAsync();
        return await db.Set<VisualOperation>().SingleAsync();
    }

    private async Task<VisualReviewDto> EditAsync(VisualOperation op, object fields)
    {
        var edit = JsonSerializer.SerializeToNode(fields)!.AsObject();
        edit["expectedQuestionVersion"] = op.QuestionVersion;
        edit["expectedSnapshotHash"] = op.SnapshotHash;
        await service.InvalidateEditAsync(job.JobId, op.QuestionId, JsonSerializer.SerializeToElement(edit), default);
        await db.SaveChangesAsync();
        return await service.GetReviewAsync(job.JobId, op.QuestionId, default);
    }

    /// <summary>An applied AI edit carries the redrawn construction: the next figure is drawn from it.</summary>
    [Fact]
    public async Task AppliedAiEditStoresTheNewFigureSourceAsAnIllustration()
    {
        var op = await Generate();
        (await service.GetFigureContextAsync(job.JobId, op.QuestionId, default))!.FigureSource.Should().BeNull();

        const string figure = "Cho đường tròn (O; 6 cm). Lấy điểm A nằm ngoài (O) sao cho OA = 10 cm.";
        var review = await EditAsync(op, new { content = "Cho đường tròn (O; 6 cm), OA = 10 cm. Tính AB?", figureSource = figure });

        review.Snapshot!.Value.GetProperty("figureSource").GetString().Should().Be(figure);
        review.Snapshot!.Value.GetProperty("visualRole").GetString().Should().Be(StemSnapshotProfile.VisualRoleScaffold);
        var context = await service.GetFigureContextAsync(job.JobId, op.QuestionId, default);
        context!.FigureSource.Should().Be(figure);
        context.VisualRole.Should().Be(StemSnapshotProfile.VisualRoleScaffold);
    }

    /// <summary>A manual edit that changes the numbers of a composite problem drops the stale construction;
    /// rewording a part keeps it.</summary>
    [Fact]
    public async Task ManualEditOfACompositeProblemKeepsTheConstructionOnlyWhileTheStemStatesIt()
    {
        const string figure = "Cho đường tròn (O; 5 cm). Lấy điểm A nằm ngoài (O) sao cho OA = 13 cm.";
        var op = await GenerateScaffold("Cho đường tròn (O; 5 cm), điểm A với OA = 13 cm. a) Tính AB.", figure);

        var reworded = await EditAsync(op, new { content = "Cho đường tròn (O; 5 cm), điểm A với OA = 13 cm. a) Hãy tính độ dài AB." });
        reworded.Snapshot!.Value.GetProperty("figureSource").GetString().Should().Be(figure);

        var current = await db.Set<ReviewQuestionRevision>().OrderByDescending(x => x.QuestionVersion).FirstAsync(x => x.QuestionId == op.QuestionId);
        var renumbered = await EditAsync(new VisualOperation { QuestionId = op.QuestionId, QuestionVersion = current.QuestionVersion, SnapshotHash = current.SnapshotHash },
            new { content = "Cho đường tròn (O; 6 cm), điểm A với OA = 10 cm. a) Hãy tính độ dài AB." });
        renumbered.Snapshot!.Value.TryGetProperty("figureSource", out _).Should().BeFalse();
        renumbered.RawQuestion!.Value.GetProperty("visualRole").GetString().Should().Be(StemSnapshotProfile.VisualRoleNone);
    }

    /// <summary>A question without hidden figure data ignores the drop flag.</summary>
    [Fact]
    public async Task DropFigureOnQuestionWithoutFigureDataChangesOnlyTheText()
    {
        var op = await Generate();
        var edit = JsonSerializer.SerializeToElement(new
        {
            content = "Cho tam giác vuông có hai cạnh góc vuông 3 và 4. Tính cạnh huyền?", dropFigure = true,
            expectedQuestionVersion = op.QuestionVersion, expectedSnapshotHash = op.SnapshotHash
        });
        await service.InvalidateEditAsync(job.JobId, op.QuestionId, edit, default);
        await db.SaveChangesAsync();
        var review = await service.GetReviewAsync(job.JobId, op.QuestionId, default);
        review.RawQuestion!.Value.TryGetProperty("visualRole", out var role).Should().Be(
            Mcq().TryGetProperty("visualRole", out var original));
        if (original.ValueKind == JsonValueKind.String) role.GetString().Should().Be(original.GetString());
    }

    /// <summary>A figure that carries data the student needs is never dropped, even when it cannot be drawn.</summary>
    [Fact]
    public async Task UnsupportedFigureWithStudentDataStillBlocksPublish()
    {
        var raw = JsonSerializer.SerializeToElement(new
        {
            sequence = 7, questionType = "mcq", stem = "Cho tam giác vuông như hình. Tính cạnh?", score = 1,
            verificationStatus = "passed", rejectReasons = Array.Empty<string>(),
            choices = new[] { new { label = "A", content = "3" }, new { label = "B", content = "4" } },
            correctLabels = new[] { "B" }, modelAnswer = "A", solution = "Cạnh bằng 4.",
            visualRole = StemSnapshotProfile.VisualRoleData, figureSource = "Tam giác ABC vuông tại A, AB = 3, AC = 4"
        });
        await service.PrepareGenerationAsync(job, [raw], default); await db.SaveChangesAsync();
        var op = await db.Set<VisualOperation>().SingleAsync();
        op.Policy.Should().Be("required");
        await Send("decided", CopyBinding<VisualDecidedEvent>(Binding(op)) with { Status = "UNSUPPORTED", DecisionReason = "no template", Necessity = "required" });
        var error = await Record.ExceptionAsync(() => service.ValidateAndPinPublicationAsync(job,
            new Assignment { Questions = [new AssignmentQuestion { QuestionId = op.QuestionId }] }, default));
        error.Should().BeOfType<StemVisualValidationException>();
    }

    [Fact]
    public async Task UnauthorizedTeacherCannotReviewOrApprove()
    {
        var op = await Generate(); job.TeacherId = Guid.NewGuid(); await db.SaveChangesAsync();
        await Assert.ThrowsAsync<ForbiddenException>(() => service.GetReviewAsync(job.JobId, op.QuestionId, default));
        await Assert.ThrowsAsync<ForbiddenException>(() => service.ApproveAsync(job.JobId, op.QuestionId, new(1, op.SnapshotHash, op.VisualId, 1), default));
        storage.Verify(x => x.GetPresignedUrlAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task StrictV2RejectsV1AndExtraFieldsBeforeLookup()
    {
        await Assert.ThrowsAsync<ExamImportEventContractException>(() => Send("progress", new VisualProgressEvent { SchemaVersion = 1 }));
        await Assert.ThrowsAsync<JsonException>(() => service.ProcessEventAsync("ai.visual.generate.progress", Encoding.UTF8.GetBytes("{\"schemaVersion\":2,\"jobType\":\"ai.visual.generate\",\"unexpected\":1}"), default));
        OutboxRoutingKeyMapper.For(StemVisualContract.EventType, "default").Should().Be(StemVisualContract.RequestedRoutingKey);
    }

    [Fact]
    public async Task CancelledOperationRetainsLateCandidateAsStale()
    {
        var op = await Generate(); var evt = await Completed(op);
        await service.CancelAsync(job.JobId, op.QuestionId, new(1, op.SnapshotHash, op.VisualId, 1), default);
        await Send("completed", evt);
        db.Set<VisualCandidate>().Single().Status.Should().Be("STALE");
        await Assert.ThrowsAsync<ConflictException>(() => service.ApproveAsync(job.JobId, op.QuestionId, new(1, op.SnapshotHash, op.VisualId, 1), default));
    }

    [Fact]
    public async Task WrongExpectedRevisionCannotEditOrApprove()
    {
        var op = await Generate(); await Send("completed", await Completed(op));
        await Assert.ThrowsAsync<ConflictException>(() => service.ApproveAsync(job.JobId, op.QuestionId, new(2, op.SnapshotHash, op.VisualId, 1), default));
        await Assert.ThrowsAsync<ConflictException>(() => service.InvalidateEditAsync(job.JobId, op.QuestionId,
            JsonSerializer.SerializeToElement(new { content = "edit", expectedQuestionVersion = 2, expectedSnapshotHash = op.SnapshotHash }), default));
        db.Set<ReviewQuestionRevision>().Count().Should().Be(1);
    }

    [Fact]
    public async Task RequiredFailureMustKeepRequiredNecessity()
    {
        var initial = await Generate();
        var opId = await service.RegenerateAsync(job.JobId, initial.QuestionId,
            new(1, initial.SnapshotHash, "teacher-required"), default);
        var op = await db.Set<VisualOperation>().SingleAsync(x => x.OperationId == opId);
        await Assert.ThrowsAsync<ExamImportEventContractException>(() => Send("failed", CopyBinding<VisualFailedEvent>(Binding(op)) with
        { FailedStage = "G0", ErrorCode = "UNTRUSTED", Attempt = 1, Necessity = null }));
        await Send("failed", CopyBinding<VisualFailedEvent>(Binding(op)) with { FailedStage = "G0", ErrorCode = "UNTRUSTED", Attempt = 1, Necessity = "required" });
        op.Necessity.Should().Be("required");
        await Assert.ThrowsAsync<StemVisualValidationException>(() => service.ValidateAndPinPublicationAsync(job, Publication(op), default));
    }

    [Fact]
    public async Task UnacceptedTemplateCannotBecomeCandidate()
    {
        var op = await Generate(); var evt = await Completed(op);
        var m = JsonNode.Parse(evt.Manifest.GetRawText())!; m["templateId"] = "unsupported-geometry";
        var element = JsonSerializer.SerializeToElement(m);
        var reference = Artifact(op, "unsupported-manifest.json", "application/json", Encoding.UTF8.GetBytes(element.GetRawText()));
        await Assert.ThrowsAsync<ExamImportEventContractException>(() => Send("completed", evt with { Manifest = element, ManifestRef = reference }));
    }

    [Fact]
    public async Task NeedsReviewNullableTrueFalseVerdictsArePreserved()
    {
        var tf = JsonSerializer.SerializeToElement(new
        {
            sequence = 3, questionType = "true_false", stem = "Xét mệnh đề", score = 1, verificationStatus = "needs_review",
            rejectReasons = Array.Empty<string>(), solution = "", statements = new[] { new { id = "a", content = "Đúng hay sai?", isCorrect = (bool?)null, modelIsCorrect = true } }
        });
        await service.PrepareGenerationAsync(job, [tf], default); await db.SaveChangesAsync();
        var snapshot = JsonDocument.Parse(db.Set<ReviewQuestionRevision>().Single().SnapshotJson).RootElement;
        snapshot.GetProperty("statements")[0].GetProperty("isCorrect").ValueKind.Should().Be(JsonValueKind.Null);
        snapshot.GetProperty("statements")[0].GetProperty("modelIsCorrect").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task OptionalRemovalRequiresVerifiedReview_AndAllowsPublishWithoutFigure()
    {
        var op = await Generate(); await Send("completed", await Completed(op));
        var selection = new VisualSelectionInput(1, op.SnapshotHash, op.VisualId, op.VisualVersion);
        await Assert.ThrowsAsync<ConflictException>(() => service.RemoveOptionalAsync(job.JobId, op.QuestionId, selection, default));
        job.Status = ExamImportStatus.Verified; await db.SaveChangesAsync();
        await service.RemoveOptionalAsync(job.JobId, op.QuestionId, selection, default);
        var assignment = Publication(op);
        await service.ValidateAndPinPublicationAsync(job, assignment, default);
        assignment.Questions.Single().PublishedVisualOperationId.Should().BeNull();
        db.Set<VisualCandidate>().Single().RemovedByUserId.Should().Be(userId);
        config.Policy = "required";
        await Assert.ThrowsAsync<StemVisualValidationException>(() => service.ValidateAndPinPublicationAsync(job, Publication(op), default));
    }

    [Fact]
    public async Task EditedTextOnlyQuestionWithoutNewVisualOperationStaysPublishable()
    {
        var op = await Generate();
        await Send("decided", CopyBinding<VisualDecidedEvent>(Binding(op)) with { Status = "NOT_REQUIRED", Necessity = "optional", DecisionReason = "self-contained" });
        var edit = JsonSerializer.SerializeToElement(new
        {
            content = Mcq().GetProperty("stem").GetString(), explanation = "Lời giải đã sửa.",
            expectedQuestionVersion = 1, expectedSnapshotHash = op.SnapshotHash
        });
        await service.InvalidateEditAsync(job.JobId, op.QuestionId, edit, default); await db.SaveChangesAsync();

        var assignment = Publication(op);
        await service.ValidateAndPinPublicationAsync(job, assignment, default);
        assignment.Questions.Single().PublishedQuestionVersion.Should().Be(2);
        assignment.Questions.Single().PublishedVisualOperationId.Should().BeNull();
    }

    [Theory]
    [InlineData("NOT_REQUIRED")]
    [InlineData("DISABLED")]
    public async Task TrustedOptionalNonArtifactOutcomeAllowsPublish(string status)
    {
        var op = await Generate();
        await Send("decided", CopyBinding<VisualDecidedEvent>(Binding(op)) with { Status = status, Necessity = "optional", DecisionReason = "self-contained" });
        var assignment = Publication(op);
        await service.ValidateAndPinPublicationAsync(job, assignment, default);
        assignment.Questions.Single().PublishedQuestionVersion.Should().Be(1);
        assignment.Questions.Single().PublishedVisualOperationId.Should().BeNull();
    }

    [Fact]
    public async Task EssayReferenceUsesRawMethod_NotMapperSampleAnswer_AndEditsDoNotReuseVerifiedMethod()
    {
        var essay = JsonSerializer.SerializeToElement(new
        {
            sequence = 11, questionType = "essay", stem = "Tính BC", score = 1, verificationStatus = "passed",
            rejectReasons = Array.Empty<string>(), finalAnswer = "4", solutionMethod = new
            {
                methodId = "M01", methodName = "Pythagoras", isPrimary = true, checkpoints = new[]
                { new { stepOrder = 1, name = "Định lý", expectedOutcome = "BC = 4 cm", criteria = "", maxScore = 1.5m, isMandatory = true, relativeWeight = (decimal?)null } }
            }
        });
        var parsed = await service.PrepareGenerationAsync(job, [essay], default); await db.SaveChangesAsync();
        parsed.Questions!.Single().Answer.Should().Be("BC = 4 cm");
        var op = db.Set<VisualOperation>().Single();
        var original = db.Set<ReviewQuestionRevision>().Single();
        JsonDocument.Parse(original.SnapshotJson).RootElement.GetProperty("finalAnswer").GetString().Should().Be("4");
        await service.InvalidateEditAsync(job.JobId, op.QuestionId, JsonSerializer.SerializeToElement(new
        { content = "Đề khác", explanation = "Tham chiếu giáo viên", expectedQuestionVersion = 1, expectedSnapshotHash = op.SnapshotHash }), default);
        await db.SaveChangesAsync();
        var revision = db.Set<ReviewQuestionRevision>().Single(x => x.QuestionVersion == 2);
        JsonDocument.Parse(revision.SnapshotJson).RootElement.GetProperty("solutionMethod").ValueKind.Should().Be(JsonValueKind.Null);
        JsonDocument.Parse(original.SnapshotJson).RootElement.GetProperty("solutionMethod").ValueKind.Should().Be(JsonValueKind.Object);
    }

    [Fact]
    public async Task EssayGeneratedWithoutRubric_IsAccepted_WithItsAnswerAndNoRubric()
    {
        var essay = JsonSerializer.SerializeToElement(new
        {
            sequence = 11, questionType = "essay", stem = "Tính BC", score = 1, verificationStatus = "passed",
            rejectReasons = Array.Empty<string>(), finalAnswer = "$BC = 5$ cm", commonPitfalls = Array.Empty<string>(),
            alternativeMethods = Array.Empty<object>(), solutionMethod = new
            { methodId = "M01", methodName = "Cách giải chính", isPrimary = true, checkpoints = Array.Empty<object>() }
        });

        var parsed = await service.PrepareGenerationAsync(job, [essay], default);

        var question = parsed.Questions!.Single();
        question.Rubric.Should().BeNull();
        question.Answer.Should().Be("$BC = 5$ cm");
    }

    [Fact]
    public void TrueFalseSingleStatement_AllFalseVerdictsCanBeEditedAndPublished()
    {
        var patch = ExamImportQuestionPatchSanitizer.Sanitize("Đánh giá mệnh đề", "TRUE_FALSE", "Sai",
            [new(Guid.NewGuid(), "Mệnh đề", false, 1, "a")], "TRUE_FALSE");
        ExamImportResultLoader.ValidateQuestionsForPublication([new(Guid.NewGuid(), 1, patch.QuestionType, patch.Content,
            10, patch.Explanation, patch.Choices, [])]);
        patch.Choices.Single().IsCorrect.Should().BeFalse();
    }

    [Fact]
    public async Task CompletedReplacementAutomaticallyBecomesApproved()
    {
        var a = await Generate(); await Send("completed", await Completed(a));
        await Assert.ThrowsAsync<ConflictException>(() => service.ApproveAsync(job.JobId, a.QuestionId, Selection(a) with { ExpectedOutputHash = new string('a', 64) }, default));
        await service.ApproveAsync(job.JobId, a.QuestionId, Selection(a), default);
        var bId = await service.RegenerateAsync(job.JobId, a.QuestionId, new(1, a.SnapshotHash, "new-review"), default);
        var b = await db.Set<VisualOperation>().SingleAsync(x => x.OperationId == bId);
        await Send("completed", await Completed(b));
        var review = await service.GetReviewAsync(job.JobId, a.QuestionId, default);
        review.Visual!.ApprovedCandidate!.OperationId.Should().Be(b.OperationId);
        review.Visual.SelectedCandidate!.OperationId.Should().Be(b.OperationId);
        review.Visual.CanApprove.Should().BeFalse();
        db.Set<VisualCandidate>().Single(x => x.OperationId == bId).ApprovedByUserId.Should().Be(userId);
        db.Set<ReviewQuestionIdentity>().Single().ApprovedOperationId.Should().Be(bId);
        db.Set<VisualCandidate>().Single(x => x.OperationId == a.OperationId).Status.Should().Be(StemVisualStatus.Stale);
        await service.RejectAsync(job.JobId, a.QuestionId, Selection(b), default);
        (await service.GetReviewAsync(job.JobId, a.QuestionId, default)).Visual!.ApprovedCandidate.Should().BeNull();
    }

    [Fact]
    public async Task PublishRequiresExpectedReviewTokenAndExactApprovedBindings()
    {
        var op = await Generate(); await Send("completed", await Completed(op));
        await service.ApproveAsync(job.JobId, op.QuestionId, Selection(op), default);
        var bindings = new[] { new VisualPublishBinding(op.QuestionId, 1, op.SnapshotHash, op.VisualId, op.VisualVersion, Selection(op).ExpectedOutputHash) };
        await service.ValidatePublishExpectationAsync(job.JobId, job.ConcurrencyToken, bindings, default);
        await Assert.ThrowsAsync<ConflictException>(() => service.ValidatePublishExpectationAsync(job.JobId, Guid.NewGuid(), bindings, default));
        await Assert.ThrowsAsync<ConflictException>(() => service.ValidatePublishExpectationAsync(job.JobId, job.ConcurrencyToken,
            [bindings[0] with { OutputHash = new string('b', 64) }], default));
    }

    [Theory]
    [InlineData("image/png")]
    [InlineData("image/webp")]
    public async Task RasterOutputCannotBeAttachedInSvgRelease(string mime)
    {
        var op = await Generate(); var evt = await Completed(op);
        var node = JsonNode.Parse(evt.Manifest.GetRawText())!; node["outputRef"]!["mimeType"] = mime;
        var manifest = JsonSerializer.SerializeToElement(node);
        var reference = Artifact(op, "raster-manifest.json", "application/json", Encoding.UTF8.GetBytes(manifest.GetRawText()));
        await Assert.ThrowsAsync<ExamImportEventContractException>(() => Send("completed", evt with { Manifest = manifest, ManifestRef = reference }));
    }

    [Fact]
    public async Task RepositoryCandidatesStayScopedToTheirQuestion()
    {
        await service.PrepareGenerationAsync(job, [Mcq(7), Mcq(8)], default);
        await db.SaveChangesAsync();
        var operations = await db.Set<VisualOperation>().OrderBy(x => x.SourceSequence).ToListAsync();
        foreach (var operation in operations)
            db.Add(new VisualCandidate { OperationId = operation.OperationId });
        await db.SaveChangesAsync();

        var candidates = await new StemVisualRepository(db)
            .GetCandidatesForQuestionAsync(operations[0].QuestionId, default);

        candidates.Should().ContainSingle().Which.OperationId.Should().Be(operations[0].OperationId);
    }
}
