using System.Text.Json.Nodes;
using System.Text.Json;
using System.Text.RegularExpressions;
using System.Text;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Common.Validation;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Application.Services.Assignments.Models.AiContracts;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.Services.Assignments.Validators;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Messaging;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.Services.Assignments;

public sealed class StemVisualService(IStemVisualRepository repository, IUnitOfWork unitOfWork, IObjectStorageService storage,
    IOptions<ObjectStorageOptions> storageOptions, IOptions<StemVisualOptions> options,
    ICurrentUser currentUser, IUserRepository users, ILogger<StemVisualService> logger,
    FluentValidation.IValidator<VisualRegenerateInput>? regenerateValidator = null,
    FluentValidation.IValidator<VisualSelectionInput>? selectionValidator = null,
    TuteClass.Application.Services.AiCredits.IAiCreditService? aiCredits = null) : IStemVisualService
{
    private StemVisualOptions Config => options.Value;
    private static readonly Regex Sha = new("^[0-9a-f]{64}$", RegexOptions.CultureInvariant);
    private static readonly string[] TerminalStates = [StemVisualStatus.ReviewRequired, StemVisualStatus.Failed, StemVisualStatus.NotRequired, StemVisualStatus.Disabled, StemVisualStatus.Unsupported, StemVisualStatus.BlockedByQuestion, StemVisualStatus.Stale];
    /// <summary>
    /// The figure itself could not be built (contradictory data, render or verification failure), as opposed to
    /// a G0/G1 failure where the question snapshot could not be trusted, which must keep blocking.
    /// </summary>
    /// <summary>How long past its deadline an unanswered operation still counts as running.</summary>
    internal static readonly TimeSpan OverdueGrace = TimeSpan.FromMinutes(5);

    /// <summary>
    /// The status to show for an operation. A request whose worker never answered (message dead-lettered, worker
    /// down) would otherwise read "generating" forever: once past its deadline it reads as failed, so the teacher
    /// can regenerate it. A late outcome still applies normally (it is stale by then).
    /// </summary>
    internal static string EffectiveStatus(VisualOperation op, DateTime now)
        => op.Status is StemVisualStatus.Pending or StemVisualStatus.Processing
            && op.CancelledAt is null && now > op.DeadlineAt + OverdueGrace
            ? StemVisualStatus.Failed
            : op.Status;

    private static bool IsContentFailure(VisualOperation op)
    {
        if (op.Status != StemVisualStatus.Failed || op.TerminalJson is null) return false;
        using var terminal = JsonDocument.Parse(op.TerminalJson);
        return terminal.RootElement.TryGetProperty("failedStage", out var stage)
            && stage.GetString() is { Length: > 0 } name && name is not ("G0" or "G1");
    }

    private static string Serialize<T>(T value) => JsonSerializer.Serialize(value, StemVisualContract.JsonOptions);
    private static T Parse<T>(string value) => JsonSerializer.Deserialize<T>(value, StemVisualContract.JsonOptions)
        ?? throw new ExamImportEventContractException("Invalid visual JSON.");
    private static ConflictException Conflict(string reason) => new(reason, "STEM_VISUAL_CONFLICT");
    private void ProducerReady()
    {
        if (!Config.Enabled || !Config.ProfilesAccepted || Config.HashProfile != StemSnapshotProfile.Id || Config.AcceptedTemplates.Count == 0)
            throw Conflict("Visual v2 chưa bật hoặc profiles chưa được nghiệm thu.");
    }

    public async Task<ExamImportParsedResult> PrepareGenerationAsync(ExamImportJob job,
        IReadOnlyList<JsonElement> raw, CancellationToken ct)
    {
        StemSnapshotProfile.ValidateQuestions(raw);
        await ValidateGenerationReplayAsync(job, raw, ct);
        var generationHash = StemSnapshotProfile.CanonicalHash(JsonSerializer.SerializeToElement(raw));
        // Content addressed raw data is immutable; never overwrite a committed result with new identities.
        await PutImmutableAsync($"{Config.AllowedPrefix}generation/{job.JobId}/{generationHash}/raw.json",
            StemSnapshotProfile.CanonicalBytes(JsonSerializer.SerializeToElement(raw)), "application/json", ct);
        var existing = await repository.GetIdentitiesForJobAsync(job.JobId, ct);
        var questionIdentities = new Dictionary<int, Guid>();
        for (var index = 0; index < raw.Count; index++)
        {
            var sequence = raw[index].GetProperty("sequence").GetInt32();
            var identity = existing.SingleOrDefault(x => x.SourceSequence == sequence);
            if (identity is null)
            {
                identity = new ReviewQuestionIdentity { QuestionId = Guid.NewGuid(), AssignmentJobId = job.JobId,
                    SourceSequence = sequence, GenerationHash = generationHash };
                repository.Add(identity);
                var revision = await MakeRevisionAsync(identity, 1, raw[index], null, ct);
                repository.Add(revision);
                if (Config.Enabled)
                {
                    ProducerReady();
                    await ReserveAsync(job.TeacherId, identity, revision, $"initial:{job.JobId}:{sequence}", null, ct,
                        InitialPolicy(raw[index]));
                }
            }
            questionIdentities.Add(sequence, identity.QuestionId);
        }
        return AssignmentGenerationResultMapper.ToExamImportResult(job.ExamName, raw, questionIdentities);
    }

    // The figure carries data the student needs, so its absence is a failure rather than a skip.
    // A data figure and the figure of a composite geometry problem are always drawn; only a data figure
    // blocks publication when it cannot be drawn (see ValidateAndPinPublicationAsync).
    private string InitialPolicy(JsonElement raw) =>
        Config.Policy == "off" ? "off"
            : StemSnapshotProfile.CarriesFigureData(raw) || StemSnapshotProfile.DrawsScaffold(raw) ? "required" : "auto";

    public async Task ValidateGenerationReplayAsync(ExamImportJob job, IReadOnlyList<JsonElement> raw, CancellationToken ct)
    {
        var hashes = await repository.GetGenerationHashesAsync(job.JobId, ct);
        if (hashes.Count > 0 && (hashes.Count != 1 || hashes[0] != StemSnapshotProfile.CanonicalHash(JsonSerializer.SerializeToElement(raw))))
            throw Conflict("Generation result đã chốt; event mới có nội dung khác.");
    }

    private async Task<ReviewQuestionRevision> MakeRevisionAsync(ReviewQuestionIdentity identity, int version,
        JsonElement raw, Guid? editor, CancellationToken ct, DateTime? teacherVerifiedAt = null)
    {
        var snapshot = StemSnapshotProfile.Build(identity.AssignmentJobId, identity.QuestionId, version, raw,
            teacherVerifiedAt.HasValue ? editor : null, teacherVerifiedAt);
        var hash = snapshot.GetProperty("snapshotHash").GetString()!;
        // Shared v2 profile stores the FinalQuestionSnapshot directly, as the AI executor expects.
        var bytes = StemSnapshotProfile.CanonicalBytes(snapshot);
        var artifact = await PutImmutableAsync($"{Config.AllowedPrefix}snapshots/{identity.QuestionId}/{version}/{hash}.snapshot-v2.json", bytes, "application/json", ct);
        return new ReviewQuestionRevision { QuestionId = identity.QuestionId, QuestionVersion = version,
            RawQuestionJson = raw.GetRawText(), SnapshotJson = snapshot.GetRawText(), SnapshotHash = hash,
            HashProfile = StemSnapshotProfile.Id, SnapshotRefJson = Serialize(artifact),
            VerificationStatus = raw.GetProperty("verificationStatus").GetString()!, EditedByUserId = editor };
    }

    public async Task InvalidateEditAsync(Guid jobId, Guid questionId, JsonElement edit, CancellationToken ct)
    {
        var identity = await repository.FindIdentityAsync(jobId, questionId, ct);
        if (identity is null) return; // Legacy/import jobs have no generated snapshot.
        var old = await RevisionAsync(identity, ct);
        var edited = JsonNode.Parse(old.RawQuestionJson)!.AsObject();
        // Store the exact edit as unverified provenance; do not invent an AI reference from normalized answers.
        edited["teacherEdit"] = JsonNode.Parse(edit.GetRawText());
        if (edit.TryGetProperty("content", out var content)) edited["stem"] = content.GetString();
        // The teacher turns a figure-data question into plain text (the figure could not be drawn or was
        // rejected). The edited stem states the data itself, so the hidden figure source goes away.
        // An AI edit asked to remove the figure ("bỏ hình") of any figure question: the figure is dropped too.
        var dropFigure = edit.TryGetProperty("dropFigure", out var drop) && drop.ValueKind == JsonValueKind.True
            && (CarriesFigureData(old) || identity.ApprovedOperationId is not null
                || !string.IsNullOrWhiteSpace(JsonNode.Parse(old.RawQuestionJson)!["figureSource"]?.GetValue<string>()));
        if (dropFigure)
        {
            edited.Remove("figureSource");
            edited.Remove("textFallbackStem");
            edited["visualRole"] = StemSnapshotProfile.VisualRoleNone;
        }
        // An applied AI edit carries the construction of the edited question: the next figure is drawn from it.
        // A figure-data question keeps reading its data on the figure; any other question states the data in
        // words and the figure illustrates it.
        else if (StemSnapshotProfile.String(edit, "figureSource") is { } newSource && !string.IsNullOrWhiteSpace(newSource))
        {
            edited["figureSource"] = newSource.Trim();
            edited.Remove("textFallbackStem");
            if (!CarriesFigureData(old)) edited["visualRole"] = StemSnapshotProfile.VisualRoleScaffold;
        }
        // A manual edit of a composite problem that changes its numbers or points leaves the stored construction
        // behind: the figure is then drawn from the edited text itself.
        else if (edited["visualRole"]?.GetValue<string>() == StemSnapshotProfile.VisualRoleScaffold
            && NormalizeText(edited["stem"]?.GetValue<string>()) != NormalizeText(JsonNode.Parse(old.RawQuestionJson)!["stem"]?.GetValue<string>())
            && !StatesConstruction(edited["stem"]?.GetValue<string>(), edited["figureSource"]?.GetValue<string>()))
        {
            edited.Remove("figureSource");
            edited["visualRole"] = StemSnapshotProfile.VisualRoleNone;
        }
        var type = StemSnapshotProfile.String(edit, "questionType")?.ToLowerInvariant();
        if (type is "mcq" or "true_false" or "essay") edited["questionType"] = type;
        if (edit.TryGetProperty("explanation", out var explanation))
        {
            var text = explanation.ValueKind == JsonValueKind.String ? explanation.GetString() : "";
            if (edited["questionType"]!.GetValue<string>() == "essay") edited["finalAnswer"] = text;
            else edited["solution"] = text;
        }
        // The editor rewrites math delimiters (\( \) -> $ $), newlines and spacing on load. That is a
        // representation change, not a teacher edit, so keep the verified original text in that case.
        foreach (var key in new[] { "stem", "finalAnswer", "solution" })
        {
            if (edited[key] is JsonValue editedValue && editedValue.TryGetValue<string>(out var editedText)
                && JsonNode.Parse(old.RawQuestionJson)![key] is JsonValue originalValue && originalValue.TryGetValue<string>(out var originalText)
                && NormalizeText(editedText) == NormalizeText(originalText))
                edited[key] = JsonValue.Create(originalText);
        }
        // A teacher edit does not carry a verified GeneratedEssay SolutionMethod.
        // Keep the old method in immutable history, not as the reference for edited content.
        // Only when the teacher really changed the question content: autosaving just the rubric/score
        // (grading data, kept verbatim in teacherEdit) must not invalidate the AI verification.
        var contentChanged = !JsonNode.DeepEquals(JsonNode.Parse(old.RawQuestionJson)!["stem"], edited["stem"])
            || !JsonNode.DeepEquals(JsonNode.Parse(old.RawQuestionJson)!["finalAnswer"], edited["finalAnswer"]);
        if (edited["questionType"]!.GetValue<string>() == "essay" && contentChanged) edited["solutionMethod"] = null;
        if (edit.TryGetProperty("choices", out var choices) && choices.ValueKind == JsonValueKind.Array)
        {
            var items = choices.EnumerateArray().ToArray();
            if (edited["questionType"]!.GetValue<string>() == "mcq")
            {
                edited["choices"] = JsonSerializer.SerializeToNode(items.Select((c, i) => new
                { label = StemSnapshotProfile.String(c, "label") ?? ((char)('A' + i)).ToString(), content = StemSnapshotProfile.String(c, "content") }));
                edited["correctLabels"] = JsonSerializer.SerializeToNode(items.Select((c, i) => new { c, i })
                    .Where(x => x.c.TryGetProperty("isCorrect", out var correct) && correct.ValueKind == JsonValueKind.True)
                    .Select(x => StemSnapshotProfile.String(x.c, "label") ?? ((char)('A' + x.i)).ToString()));
            }
            else if (edited["questionType"]!.GetValue<string>() == "true_false")
                edited["statements"] = JsonSerializer.SerializeToNode(items.Select((c, i) => new
                { id = StemSnapshotProfile.String(c, "label") ?? ((char)('a' + i)).ToString(), content = StemSnapshotProfile.String(c, "content"),
                    isCorrect = c.TryGetProperty("isCorrect", out var correct) && correct.ValueKind == JsonValueKind.True }));
        }
        // Repeated editor autosaves can carry a new teacherEdit envelope while
        // leaving every question field unchanged. Such saves must not stale the
        // selected image or create a new snapshot version.
        var original = JsonNode.Parse(old.RawQuestionJson)!.AsObject();
        string[] visualInputs = ["stem", "questionType", "finalAnswer", "solution", "solutionMethod",
            "teacherReference", "choices", "correctLabels", "statements", "figureSource", "visualRole"];
        if (visualInputs.All(key => JsonNode.DeepEquals(original[key], edited[key])))
        {
            // Removing the illustration of an unchanged question only drops the approved figure.
            if (dropFigure && identity.ApprovedOperationId is not null)
            {
                identity.ApprovedOperationId = null;
                Touch(identity);
            }
            return;
        }
        // Only a save that really changes the question must carry the version the editor saw. A save that
        // changes nothing (barem, score, repeated autosave) never conflicts, even with a stale local version.
        if (Config.Enabled)
        {
            if (!edit.TryGetProperty("expectedQuestionVersion", out var expectedVersion)
                || expectedVersion.ValueKind != JsonValueKind.Number || !expectedVersion.TryGetInt32(out var version)
                || StemSnapshotProfile.String(edit, "expectedSnapshotHash") is not { } expectedHash)
                throw Conflict("Sửa câu có visual cần expectedQuestionVersion và expectedSnapshotHash.");
            Expected(identity, old, version, expectedHash);
        }
        edited["verificationStatus"] = "needs_review";
        // A complete edit (stem + answer present) is accepted automatically and attested to the editing teacher.
        // Only incomplete questions (empty stem, missing/empty answer, no correct choice...) need explicit confirmation.
        var editedElement = JsonSerializer.SerializeToElement(edited);
        var complete = IsQuestionComplete(editedElement);
        edited["rejectReasons"] = complete ? new JsonArray() : new JsonArray("teacher_edit_requires_reverification");
        var next = await MakeRevisionAsync(identity, identity.CurrentVersion + 1, JsonSerializer.SerializeToElement(edited), currentUser.UserId, ct,
            complete ? DateTime.UtcNow : null);
        repository.Add(next);
        identity.CurrentVersion = next.QuestionVersion;
        // The approved visual is deliberately kept: a visual stays approved until the teacher explicitly
        // regenerates or removes it. Editing the question text never invalidates it on its own.
        // Dropping the figure is that explicit removal: the published item is text only.
        if (dropFigure) identity.ApprovedOperationId = null;
        Touch(identity);
    }

    private static string NormalizeText(string? text) => Regex.Replace(
        (text ?? string.Empty).Replace("\r\n", "\n").Replace("\\(", "$").Replace("\\)", "$").Replace("\\[", "$$").Replace("\\]", "$$"),
        @"\s+", " ", RegexOptions.CultureInvariant).Trim();

    private async Task<VisualOperation> ReserveAsync(Guid teacherId, ReviewQuestionIdentity identity, ReviewQuestionRevision revision,
        string key, SourceVisualIdentity? source, CancellationToken ct, string? policyOverride = null)
    {
        ProducerReady();
        if (string.IsNullOrWhiteSpace(key) || key.Length > 200) throw new BadRequestException("idempotencyKey không hợp lệ.");
        if (Config.Policy is not ("off" or "auto" or "required")) throw Conflict("Visual policy không hợp lệ.");
        var policy = policyOverride ?? Config.Policy;
        if (policy is not ("off" or "auto" or "required")) throw Conflict("Visual policy không hợp lệ.");
        var configuration = JsonSerializer.SerializeToElement(new { rendererVersion = Config.RendererVersion,
            configVersion = Config.ConfigVersion, acceptedTemplates = Config.AcceptedTemplates });
        var requestHash = StemSnapshotProfile.CanonicalHash(JsonSerializer.SerializeToElement(new
        { identity.QuestionId, revision.QuestionVersion, revision.SnapshotHash, revision.HashProfile, policy, source, configuration }));
        var prior = await repository.FindOperationByIdempotencyKeyAsync(key, ct);
        if (prior is not null)
        {
            if (prior.RequestHash != requestHash) throw Conflict("Same idempotencyKey has different snapshot/options.");
            return prior;
        }
        var operation = new VisualOperation { OperationId = Guid.NewGuid(), VisualJobId = Guid.NewGuid(),
            AssignmentJobId = identity.AssignmentJobId, SourceSequence = identity.SourceSequence,
            QuestionId = identity.QuestionId, QuestionVersion = revision.QuestionVersion, SnapshotHash = revision.SnapshotHash,
            HashProfile = revision.HashProfile, VisualId = identity.VisualId, VisualVersion = identity.NextVisualVersion++,
            IdempotencyKey = key, RequestHash = requestHash, Policy = policy, ConfigurationJson = configuration.GetRawText(),
            Necessity = policy == "required" ? "required" : null,
            DeadlineAt = DateTime.UtcNow.AddMinutes(Config.DeadlineMinutes) };
        Touch(identity);
        var messageId = Guid.NewGuid();
        if (aiCredits is not null)
        {
            // Runs inside the caller's transaction, so the hold commits or rolls back with the operation.
            // Initial visuals are part of a generation the teacher already started: never block them.
            await aiCredits.ReserveAsync(teacherId, TuteClass.Application.Services.AiCredits.AiFeatures.StemVisual, 0,
                messageId, allowOverdraft: key.StartsWith("initial:", StringComparison.Ordinal), ct);
        }
        var request = new VisualGenerateRequest { MessageId = messageId, JobId = operation.VisualJobId,
            RequestedAt = DateTime.UtcNow, OperationId = operation.OperationId, AssignmentJobId = operation.AssignmentJobId,
            SourceSequence = operation.SourceSequence, QuestionId = operation.QuestionId, QuestionVersion = operation.QuestionVersion,
            QuestionSnapshotHash = operation.SnapshotHash, SnapshotHashProfile = operation.HashProfile,
            VisualId = operation.VisualId, VisualVersion = operation.VisualVersion,
            IdempotencyKey = key, VisualPolicy = operation.Policy, DeadlineAt = operation.DeadlineAt,
            SnapshotArtifactRef = Parse<VisualArtifactRef>(revision.SnapshotRefJson), SourceVisual = source };
        repository.Add(operation);
        repository.Add(new OutboxMessage { Id = request.MessageId, EventType = StemVisualContract.EventType,
            AggregateId = operation.OperationId.ToString(), Payload = Serialize(request), Status = OutboxMessageStatus.Pending, CreatedAt = DateTime.UtcNow });
        return operation;
    }

    public async Task ProcessEventAsync(string routingKey, ReadOnlyMemory<byte> body, CancellationToken ct)
    {
        if (body.IsEmpty || body.Length > Config.MaxArtifactBytes) throw new ExamImportEventContractException("Invalid visual event size.");
        using var wire = JsonDocument.Parse(body);
        StemSnapshotProfile.CanonicalBytes(wire.RootElement); // Reject duplicate properties and lossy numbers before DTO decoding.
        if (wire.RootElement.ValueKind != JsonValueKind.Object || !wire.RootElement.TryGetProperty("schemaVersion", out _)
            || !wire.RootElement.TryGetProperty("jobType", out _)) throw new ExamImportEventContractException("Visual envelope fields required.");
        VisualBinding evt = routingKey switch
        {
            "ai.visual.generate.progress" => Parse<VisualProgressEvent>(Encoding.UTF8.GetString(body.Span)),
            "ai.visual.generate.completed" => Parse<VisualCompletedEvent>(Encoding.UTF8.GetString(body.Span)),
            "ai.visual.generate.decided" => Parse<VisualDecidedEvent>(Encoding.UTF8.GetString(body.Span)),
            "ai.visual.generate.failed" => Parse<VisualFailedEvent>(Encoding.UTF8.GetString(body.Span)),
            _ => throw new ExamImportEventContractException("Unknown visual routing key.")
        };
        ValidateEnvelope(evt);
        await using var tx = await unitOfWork.BeginTransactionAsync(ct);
        var operation = await repository.FindOperationAsync(evt.OperationId, ct)
            ?? throw new ExamImportEventContractException("Unknown visual reservation.");
        ValidateBinding(evt, operation);
        var eventHash = StemSnapshotProfile.CanonicalHash(JsonSerializer.SerializeToElement(evt, evt.GetType(), StemVisualContract.JsonOptions));
        // Envelope identity/time can differ on a business duplicate; outcome must remain identical.
        var outcome = JsonNode.Parse(JsonSerializer.Serialize(evt, evt.GetType(), StemVisualContract.JsonOptions))!.AsObject();
        foreach (var name in new[] { "messageId", "requestedAt", "correlationId" }) outcome.Remove(name);
        var outcomeHash = StemSnapshotProfile.CanonicalHash(JsonSerializer.SerializeToElement(outcome));
        var processed = await repository.FindProcessedEventAsync(evt.MessageId.ToString(), ct);
        if (processed is not null)
        {
            if (processed.EventType != $"STEM_VISUAL:{eventHash}" || processed.JobId != evt.JobId) throw Conflict("messageId reused with different visual payload.");
            await tx.CommitAsync(ct);
            return;
        }
        if (evt is VisualProgressEvent progress)
        {
            if (string.IsNullOrWhiteSpace(progress.Stage) || progress.Attempt <= 0) throw new ExamImportEventContractException("Invalid visual progress.");
            if (!TerminalStates.Contains(operation.Status)) { operation.Status = StemVisualStatus.Processing; Touch(operation); }
        }
        else if (operation.TerminalHash is not null)
        {
            if (operation.TerminalHash != outcomeHash) throw Conflict("Conflicting terminal visual outcomes.");
        }
        else
        {
            var identity = await repository.GetIdentityAsync(operation.QuestionId, ct);
            switch (evt)
            {
                case VisualCompletedEvent completed:
                    if (completed.Necessity is not ("optional" or "required")) throw new ExamImportEventContractException("Completed necessity unresolved.");
                    if (operation.Policy == "required" && completed.Necessity != "required") throw Conflict("REQUIRED policy cannot be downgraded.");
                    await ValidateManifestAsync(operation, completed, ct);
                    // A regenerate the teacher asked for still applies when the question text was edited meanwhile:
                    // edits never invalidate visuals, so only the newest, uncancelled, in-time request counts.
                    var current = operation.VisualVersion == identity.NextVisualVersion - 1
                        && operation.CancelledAt is null && DateTime.UtcNow <= operation.DeadlineAt;
                    var ownerUserId = current
                        ? await repository.GetTeacherUserIdAsync((await repository.GetJobAsync(operation.AssignmentJobId, ct)).TeacherId, ct)
                        : Guid.Empty;
                    if (current && identity.ApprovedOperationId is { } previousOperationId
                        && previousOperationId != operation.OperationId)
                    {
                        var previous = await repository.FindCandidateAsync(previousOperationId, ct);
                        if (previous is not null && previous.Status == StemVisualStatus.Approved)
                            previous.Status = StemVisualStatus.Stale;
                    }
                    repository.Add(new VisualCandidate { OperationId = operation.OperationId,
                        ManifestJson = completed.Manifest.GetRawText(), ManifestRefJson = Serialize(completed.ManifestRef),
                        OutputRefJson = completed.Manifest.GetProperty("outputRef").GetRawText(),
                        Status = current ? StemVisualStatus.Approved : StemVisualStatus.Stale,
                        ApprovedByUserId = current ? ownerUserId : null, ApprovedAt = current ? DateTime.UtcNow : null });
                    if (current) identity.ApprovedOperationId = operation.OperationId;
                    operation.Status = current ? StemVisualStatus.ReviewRequired : StemVisualStatus.Stale;
                    operation.Necessity = completed.Necessity;
                    break;
                case VisualDecidedEvent decided:
                    if (decided.Status is not (StemVisualStatus.NotRequired or StemVisualStatus.Disabled or StemVisualStatus.Unsupported or StemVisualStatus.BlockedByQuestion or StemVisualStatus.Stale)
                        || string.IsNullOrWhiteSpace(decided.DecisionReason)) throw new ExamImportEventContractException("Invalid visual decision.");
                    ValidateNecessity(operation, decided.Necessity);
                    operation.Status = decided.Status; operation.Necessity = decided.Necessity;
                    break;
                case VisualFailedEvent failed:
                    if (failed.Attempt <= 0 || string.IsNullOrWhiteSpace(failed.FailedStage) || string.IsNullOrWhiteSpace(failed.ErrorCode))
                        throw new ExamImportEventContractException("Invalid failed visual event.");
                    ValidateNecessity(operation, failed.Necessity);
                    operation.Status = StemVisualStatus.Failed; operation.Necessity = failed.Necessity;
                    break;
            }
            operation.TerminalHash = outcomeHash;
            operation.TerminalJson = JsonSerializer.Serialize(evt, evt.GetType(), StemVisualContract.JsonOptions);
            Touch(operation);
            // Serialize terminal selection against edit/approve/publish without replacing any approval.
            Touch(identity);
        }
        repository.Add(new ProcessedEvent { EventId = evt.MessageId.ToString(), JobId = evt.JobId,
            EventType = $"STEM_VISUAL:{eventHash}", ProcessedAt = DateTime.UtcNow });
        await unitOfWork.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    private static void ValidateEnvelope(VisualBinding e)
    {
        if (e.SchemaVersion != 2 || e.JobType != StemVisualContract.JobType || e.MessageId == Guid.Empty || e.JobId == Guid.Empty
            || e.OperationId == Guid.Empty || e.AssignmentJobId == Guid.Empty || e.QuestionId == Guid.Empty || e.VisualId == Guid.Empty
            || e.SourceSequence <= 0 || e.QuestionVersion <= 0 || e.VisualVersion <= 0 || e.RequestedAt == default
            || e.RequestedAt.Offset != TimeSpan.Zero || !Sha.IsMatch(e.QuestionSnapshotHash ?? "") || string.IsNullOrWhiteSpace(e.SnapshotHashProfile))
            throw new ExamImportEventContractException("Invalid visual v2 envelope/binding.");
    }
    private static void ValidateBinding(VisualBinding e, VisualOperation o)
    {
        if (e.JobId != o.VisualJobId || e.AssignmentJobId != o.AssignmentJobId || e.SourceSequence != o.SourceSequence
            || e.QuestionId != o.QuestionId || e.QuestionVersion != o.QuestionVersion || e.QuestionSnapshotHash != o.SnapshotHash
            || e.SnapshotHashProfile != o.HashProfile || e.VisualId != o.VisualId || e.VisualVersion != o.VisualVersion)
            throw new ExamImportEventContractException("Visual event does not match reserved operation binding.");
    }
    private static void ValidateNecessity(VisualOperation o, string? necessity)
    {
        if (necessity is not (null or "optional" or "required") || o.Policy == "required" && necessity != "required")
            throw new ExamImportEventContractException("Invalid necessity for visual policy.");
    }

    private async Task ValidateManifestAsync(VisualOperation o, VisualCompletedEvent evt, CancellationToken ct)
    {
        if (evt.ManifestRef is null || evt.Manifest.ValueKind != JsonValueKind.Object) throw new ExamImportEventContractException("Completed manifest required.");
        var m = evt.Manifest;
        using var configuration = JsonDocument.Parse(o.ConfigurationJson);
        var templateId = StemSnapshotProfile.String(m, "templateId");
        if (templateId is null || !configuration.RootElement.GetProperty("acceptedTemplates").TryGetProperty(templateId, out var templateVersion)
            || StemSnapshotProfile.String(m, "templateVersion") != templateVersion.GetString()
            || StemSnapshotProfile.String(m, "rendererVersion") != configuration.RootElement.GetProperty("rendererVersion").GetString()
            || StemSnapshotProfile.String(m, "configVersion") != configuration.RootElement.GetProperty("configVersion").GetString()
            || !m.TryGetProperty("schemaVersion", out var schema) || schema.ValueKind != JsonValueKind.Number || !schema.TryGetInt32(out var schemaVersion) || schemaVersion != 2)
            throw new ExamImportEventContractException("Manifest template/schema/renderer/config was not reserved from accepted registry.");
        if (m.TryGetProperty("manifestRef", out _) || m.TryGetProperty("manifestHash", out _))
            throw new ExamImportEventContractException("Manifest must not contain its own reference/hash.");
        var stored = await ReadCheckedAsync(evt.ManifestRef, "application/json", o, ct);
        using var doc = JsonDocument.Parse(stored);
        if (!StemSnapshotProfile.CanonicalBytes(doc.RootElement).SequenceEqual(StemSnapshotProfile.CanonicalBytes(m)))
            throw new ExamImportEventContractException("Inline/stored manifest mismatch.");
        foreach (var pair in new Dictionary<string, string> { ["operationId"] = o.OperationId.ToString(),
            ["assignmentJobId"] = o.AssignmentJobId.ToString(), ["questionId"] = o.QuestionId.ToString(),
            ["visualId"] = o.VisualId.ToString(), ["questionSnapshotHash"] = o.SnapshotHash,
            ["snapshotHashProfile"] = o.HashProfile, ["necessity"] = evt.Necessity, ["status"] = StemVisualStatus.ReviewRequired })
            if (StemSnapshotProfile.String(m, pair.Key) != pair.Value) throw new ExamImportEventContractException($"Manifest {pair.Key} mismatch.");
        foreach (var pair in new Dictionary<string, int> { ["sourceSequence"] = o.SourceSequence,
            ["questionVersion"] = o.QuestionVersion, ["visualVersion"] = o.VisualVersion })
            if (!m.TryGetProperty(pair.Key, out var value) || value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var n) || n != pair.Value)
                throw new ExamImportEventContractException($"Manifest {pair.Key} mismatch.");
        foreach (var name in new[] { "templateVersion", "schemaVersion", "rendererVersion", "configVersion" })
            if (!m.TryGetProperty(name, out var v) || v.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined
                || v.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(v.GetString()))
                throw new ExamImportEventContractException($"Manifest missing {name}.");
        foreach (var name in new[] { "problemHash", "requirementHash", "specHash", "inputHash", "outputHash" })
            if (!Sha.IsMatch(StemSnapshotProfile.String(m, name) ?? "")) throw new ExamImportEventContractException($"Manifest missing {name}.");
        if (!m.TryGetProperty("verificationReports", out var reports) || reports.ValueKind != JsonValueKind.Array)
            throw new ExamImportEventContractException("Verification reports required.");
        var gates = new HashSet<string>();
        foreach (var report in reports.EnumerateArray())
        {
            var gate = StemSnapshotProfile.String(report, "gateId");
            if (string.IsNullOrWhiteSpace(gate) || !gates.Add(gate) || !report.TryGetProperty("passed", out var passed)
                || passed.ValueKind != JsonValueKind.True || string.IsNullOrWhiteSpace(StemSnapshotProfile.String(report, "verifierVersion"))
                || StemSnapshotProfile.String(report, "questionSnapshotHash") != o.SnapshotHash
                || StemSnapshotProfile.String(report, "visualId") != o.VisualId.ToString()
                || StemSnapshotProfile.String(report, "operationId") != o.OperationId.ToString()
                || StemSnapshotProfile.String(report, "questionId") != o.QuestionId.ToString()
                || !report.TryGetProperty("questionVersion", out var qv) || qv.ValueKind != JsonValueKind.Number || !qv.TryGetInt32(out var questionVersion) || questionVersion != o.QuestionVersion
                || !report.TryGetProperty("ruleCodes", out var codes) || codes.ValueKind != JsonValueKind.Array || codes.GetArrayLength() == 0
                || codes.EnumerateArray().Any(c => c.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(c.GetString()))
                || !report.TryGetProperty("visualVersion", out var rv) || rv.ValueKind != JsonValueKind.Number || !rv.TryGetInt32(out var version) || version != o.VisualVersion)
                throw new ExamImportEventContractException("Invalid/duplicate/failed verification report or binding.");
        }
        if (!new[] { "G7", "G8", "G9" }.All(gates.Contains)) throw new ExamImportEventContractException("G7/G8/G9 reports required.");
        foreach (var name in new[] { "snapshotRef", "problemRef", "requirementRef", "specRef", "reportRef", "auditRef", "outputRef" })
        {
            if (!m.TryGetProperty(name, out var value) || value.ValueKind != JsonValueKind.Object)
                throw new ExamImportEventContractException($"Missing artifact {name}.");
            var artifact = Parse<VisualArtifactRef>(value.GetRawText());
            if (name == "snapshotRef")
            {
                var revision = await repository.GetRevisionAsync(o.QuestionVersion, o.QuestionId, ct);
                var expected = Parse<VisualArtifactRef>(revision.SnapshotRefJson);
                if (artifact.ObjectKey != expected.ObjectKey || artifact.ChecksumSha256 != expected.ChecksumSha256
                    || artifact.SizeBytes != expected.SizeBytes || artifact.StorageProfileId != expected.StorageProfileId)
                    throw new ExamImportEventContractException("Manifest snapshot ref does not match immutable request source.");
            }
            if (name == "outputRef" && artifact.MimeType != "image/svg+xml")
                throw new ExamImportEventContractException("This release requires SVG output.");
            var bytes = await ReadCheckedAsync(artifact, name == "outputRef" ? null : "application/json", o, ct);
            if (name is "problemRef" or "requirementRef" or "specRef")
            {
                using var data = JsonDocument.Parse(bytes);
                var hashName = name[..^3] + "Hash";
                if (StemSnapshotProfile.CanonicalHash(data.RootElement) != m.GetProperty(hashName).GetString())
                    throw new ExamImportEventContractException($"Canonical artifact {hashName} mismatch.");
            }
            if (name == "reportRef")
            {
                using var storedReports = JsonDocument.Parse(bytes);
                if (!StemSnapshotProfile.CanonicalBytes(storedReports.RootElement).SequenceEqual(StemSnapshotProfile.CanonicalBytes(reports)))
                    throw new ExamImportEventContractException("Inline/persisted verification reports mismatch.");
            }
            if (name == "outputRef" && artifact.ChecksumSha256 != m.GetProperty("outputHash").GetString())
                throw new ExamImportEventContractException("Output hash/ref mismatch.");
        }
        if (m.TryGetProperty("previewRef", out var preview) && preview.ValueKind != JsonValueKind.Null)
            await ReadCheckedAsync(Parse<VisualArtifactRef>(preview.GetRawText()), "image/svg+xml", o, ct);
        var auditRef = Parse<VisualArtifactRef>(m.GetProperty("auditRef").GetRawText());
        using var audit = JsonDocument.Parse(await ReadCheckedAsync(auditRef, "application/json", o, ct));
        if (StemSnapshotProfile.String(audit.RootElement, "operationId") != o.OperationId.ToString()
            || StemSnapshotProfile.String(audit.RootElement, "questionSnapshotHash") != o.SnapshotHash
            || StemSnapshotProfile.String(audit.RootElement, "rendererVersion") != configuration.RootElement.GetProperty("rendererVersion").GetString()
            || StemSnapshotProfile.String(audit.RootElement, "configVersion") != configuration.RootElement.GetProperty("configVersion").GetString())
            throw new ExamImportEventContractException("Audit/config binding mismatch.");
    }

    private void ValidateRef(VisualArtifactRef reference, string? mime, VisualOperation? operation = null)
    {
        if (reference.StorageProfileId != Config.StorageProfileId || string.IsNullOrWhiteSpace(reference.ObjectKey)
            || string.IsNullOrWhiteSpace(reference.ChecksumSha256) || string.IsNullOrWhiteSpace(reference.MimeType)
            || !reference.ObjectKey.StartsWith(Config.AllowedPrefix, StringComparison.Ordinal)
            || reference.ObjectKey.Contains("..", StringComparison.Ordinal) || reference.ObjectKey.Contains('\\')
            || reference.ObjectKey.Contains(':') || reference.ObjectKey.Contains('?') || reference.ObjectKey.Contains('#')
            || !Sha.IsMatch(reference.ChecksumSha256) || reference.SizeBytes <= 0 || reference.SizeBytes > Config.MaxArtifactBytes
            || reference.Dimensions is not null && (reference.Dimensions.Length != 2 || reference.Dimensions.Any(d => d <= 0))
            || mime is not null && reference.MimeType != mime
            || reference.MimeType is not ("application/json" or "image/svg+xml"))
            throw new ExamImportEventContractException("Unauthorized/invalid visual artifact reference.");
        if (operation is not null && !reference.ObjectKey.StartsWith($"{Config.AllowedPrefix}{operation.OperationId}/{operation.VisualId}/{operation.VisualVersion}/", StringComparison.Ordinal)
            && !reference.ObjectKey.StartsWith($"{Config.AllowedPrefix}snapshots/{operation.QuestionId}/{operation.QuestionVersion}/", StringComparison.Ordinal))
            throw new ExamImportEventContractException("Artifact outside operation/snapshot reservation.");
    }
    private async Task<byte[]> ReadCheckedAsync(VisualArtifactRef reference, string? mime, VisualOperation? operation, CancellationToken ct)
    {
        ValidateRef(reference, mime, operation);
        await using var stream = await storage.DownloadAsync(storageOptions.Value.BucketName, reference.ObjectKey, ct)
            ?? throw new ExamImportEventContractException("Visual artifact missing.");
        using var output = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(buffer, ct)) > 0)
        {
            if (output.Length + read > reference.SizeBytes) throw new ExamImportEventContractException("Artifact exceeds declared size.");
            await output.WriteAsync(buffer.AsMemory(0, read), ct);
        }
        var bytes = output.ToArray();
        if (bytes.LongLength != reference.SizeBytes || StemSnapshotProfile.Hash(bytes) != reference.ChecksumSha256)
            throw new ExamImportEventContractException("Artifact bytes checksum/size mismatch.");
        return bytes;
    }
    private async Task<VisualArtifactRef> PutImmutableAsync(string key, byte[] bytes, string mime, CancellationToken ct)
    {
        var reference = new VisualArtifactRef(Config.StorageProfileId, key, mime, StemSnapshotProfile.Hash(bytes), bytes.LongLength);
        ValidateRef(reference, mime);
        // Content-addressed keys + equality verification prevent different bytes from reusing a key.
        // S3 conditional put is provided by the storage implementation; no Exists+overwrite race.
        await using var content = new MemoryStream(bytes, writable: false);
        await storage.UploadImmutableAsync(content, storageOptions.Value.BucketName, key, mime, ct);
        await ReadCheckedAsync(reference, mime, null, ct);
        return reference;
    }

    private async Task<ReviewQuestionIdentity?> FindOwnedAsync(Guid jobId, Guid questionId, CancellationToken ct)
    {
        var teacher = await TeacherAuthorizationHelper.RequireTeacherAsync(currentUser, users, logger, ct);
        var job = await repository.FindJobAsync(jobId, ct)
            ?? throw new NotFoundException("Không tìm thấy tiến trình tạo đề.");
        if (job.TeacherId != teacher.TeacherId) throw new ForbiddenException("Bạn không có quyền xem visual này.");
        return await repository.FindIdentityAsync(jobId, questionId, ct);
    }

    private async Task<ReviewQuestionIdentity> OwnedAsync(Guid jobId, Guid questionId, CancellationToken ct)
        => await FindOwnedAsync(jobId, questionId, ct)
            ?? throw new NotFoundException("Không tìm thấy review question identity.");
    private static readonly Regex ConstructionToken = new(@"\d+(?:[.,]\d+)?|(?<![\p{L}])[A-Z](?![\p{L}])", RegexOptions.Compiled);

    /// <summary>Every number and point name of the construction still appears in the stem.</summary>
    internal static bool StatesConstruction(string? stem, string? construction)
    {
        if (string.IsNullOrWhiteSpace(stem) || string.IsNullOrWhiteSpace(construction)) return false;
        static HashSet<string> Tokens(string text) =>
            ConstructionToken.Matches(text.Replace("$", " ")).Select(m => m.Value.Replace(',', '.')).ToHashSet(StringComparer.Ordinal);
        return Tokens(construction).IsSubsetOf(Tokens(stem));
    }

    public async Task<QuestionFigureContext?> GetFigureContextAsync(Guid jobId, Guid questionId, CancellationToken ct)
    {
        var identity = await repository.FindIdentityAsync(jobId, questionId, ct);
        if (identity is null) return null;
        var revision = await RevisionAsync(identity, ct);
        using var raw = JsonDocument.Parse(revision.RawQuestionJson);
        var source = StemSnapshotProfile.String(raw.RootElement, "figureSource");
        var role = StemSnapshotProfile.String(raw.RootElement, "visualRole");
        var operations = await repository.GetOperationsForQuestionAsync(questionId, ct);
        var candidates = await repository.GetCandidatesForOperationsAsync(operations.Select(o => o.OperationId).ToArray(), ct);
        var hasFigure = identity.ApprovedOperationId is not null
            || candidates.Any(c => c.Status is StemVisualStatus.ReviewRequired or StemVisualStatus.Approved);
        return new QuestionFigureContext(string.IsNullOrWhiteSpace(source) ? null : source, role, hasFigure);
    }

    private Task<ReviewQuestionRevision> RevisionAsync(ReviewQuestionIdentity identity, CancellationToken ct) =>
        repository.GetRevisionAsync(identity.CurrentVersion, identity.QuestionId, ct);
    private static void Touch(ReviewQuestionIdentity identity) => identity.ConcurrencyToken = Guid.NewGuid();
    private static void Touch(VisualOperation operation) => operation.ConcurrencyToken = Guid.NewGuid();
    private static void Expected(ReviewQuestionIdentity identity, ReviewQuestionRevision revision, int version, string hash)
    {
        if (identity.CurrentVersion != version || revision.SnapshotHash != hash)
            throw new ConflictException("Question revision đã thay đổi.", "STEM_VISUAL_CONFLICT")
            { CurrentBindings = new { identity.QuestionId, questionVersion = identity.CurrentVersion, questionSnapshotHash = revision.SnapshotHash } };
    }

    /// <summary>Question has a non-empty stem and a complete answer (choices + correct label, verdicts, or essay answer).</summary>
    private static bool IsQuestionComplete(JsonElement question) =>
        !string.IsNullOrWhiteSpace(StemSnapshotProfile.String(question, "stem")) && IsAnswerReady(question);

    private static bool IsAnswerReady(JsonElement question)
    {
        var type = StemSnapshotProfile.String(question, "questionType");
        return type switch
        {
            "mcq" => question.TryGetProperty("choices", out var choices) && choices.ValueKind == JsonValueKind.Array
                && choices.GetArrayLength() >= 2
                && choices.EnumerateArray().All(choice => !string.IsNullOrWhiteSpace(StemSnapshotProfile.String(choice, "content")))
                && question.TryGetProperty("correctLabels", out var labels) && labels.ValueKind == JsonValueKind.Array
                && labels.GetArrayLength() > 0,
            "true_false" => question.TryGetProperty("statements", out var statements) && statements.ValueKind == JsonValueKind.Array
                && statements.GetArrayLength() > 0
                && statements.EnumerateArray().All(statement => statement.TryGetProperty("isCorrect", out var verdict)
                    && verdict.ValueKind is JsonValueKind.True or JsonValueKind.False),
            "essay" => !string.IsNullOrWhiteSpace(StemSnapshotProfile.String(question, "finalAnswer"))
                || !string.IsNullOrWhiteSpace(StemSnapshotProfile.String(question, "solution")),
            _ => false
        };
    }

    private static bool CarriesFigureData(ReviewQuestionRevision revision)
    {
        using var raw = JsonDocument.Parse(revision.RawQuestionJson);
        return StemSnapshotProfile.CarriesFigureData(raw.RootElement);
    }

    private static bool IsEligible(ReviewQuestionRevision revision)
    {
        if (revision.VerificationStatus == "passed") return true;
        if (revision.VerificationStatus != "needs_review") return false;
        using var document = JsonDocument.Parse(revision.SnapshotJson);
        return document.RootElement.TryGetProperty("teacherVerification", out var confirmation)
            && Guid.TryParse(StemSnapshotProfile.String(confirmation, "verifiedByUserId"), out var userId)
            && userId != Guid.Empty
            && DateTime.TryParse(StemSnapshotProfile.String(confirmation, "verifiedAt"), out _);
    }

    public async Task ConfirmQuestionAsync(Guid jobId, Guid questionId, VisualConfirmQuestionInput input, CancellationToken ct)
    {
        await using var tx = await unitOfWork.BeginTransactionAsync(ct);
        await ConfirmQuestionCoreAsync(jobId, questionId, input, ct);
        await unitOfWork.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    public async Task<Guid> ConfirmQuestionAndRegenerateAsync(Guid jobId, Guid questionId,
        VisualConfirmQuestionInput input, string idempotencyKey, CancellationToken ct)
    {
        ProducerReady();
        if (string.IsNullOrWhiteSpace(idempotencyKey) || idempotencyKey.Length > 200)
            throw new BadRequestException("idempotencyKey không hợp lệ.");
        await using var tx = await unitOfWork.BeginTransactionAsync(ct);
        var (identity, revision, job) = await ConfirmQuestionCoreAsync(jobId, questionId, input, ct);
        var operation = await ReserveAsync(job.TeacherId, identity, revision, idempotencyKey, null, ct, "required");
        TouchJob(job);
        await unitOfWork.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return operation.OperationId;
    }

    private async Task<(ReviewQuestionIdentity Identity, ReviewQuestionRevision Revision, ExamImportJob Job)>
        ConfirmQuestionCoreAsync(Guid jobId, Guid questionId, VisualConfirmQuestionInput input, CancellationToken ct)
    {
        var identity = await OwnedAsync(jobId, questionId, ct);
        var job = await repository.GetJobAsync(jobId, ct);
        if (job.Status is not (ExamImportStatus.ReviewRequired or ExamImportStatus.Verified))
            throw Conflict("Job không ở giai đoạn review.");
        var revision = await RevisionAsync(identity, ct);
        Expected(identity, revision, input.QuestionVersion, input.SnapshotHash);
        if (revision.VerificationStatus != "needs_review" || IsEligible(revision))
            throw Conflict("Câu hỏi không cần xác nhận lại.");
        using var raw = JsonDocument.Parse(revision.RawQuestionJson);
        if (string.IsNullOrWhiteSpace(StemSnapshotProfile.String(raw.RootElement, "stem")))
            throw Conflict("Nội dung câu hỏi còn trống.");
        if (!IsAnswerReady(raw.RootElement)) throw Conflict("Đáp án câu hỏi chưa đầy đủ để xác nhận.");
        var next = await MakeRevisionAsync(identity, identity.CurrentVersion + 1, raw.RootElement,
            currentUser.UserId, ct, DateTime.UtcNow);
        repository.Add(next);
        identity.CurrentVersion = next.QuestionVersion;
        Touch(identity);
        TouchJob(job);
        return (identity, next, job);
    }

    public async Task<VisualReviewDto> GetReviewAsync(Guid jobId, Guid questionId, CancellationToken ct)
    {
        var identity = await FindOwnedAsync(jobId, questionId, ct);
        if (identity is null)
        {
            // File imports and older jobs have no generated snapshot. Opening the exam must not fail.
            return new VisualReviewDto(
                QuestionId: questionId,
                QuestionVersion: 0,
                SnapshotHash: string.Empty,
                VerificationStatus: "not_applicable",
                Candidates: [],
                Visual: new QuestionVisualDto(
                    Necessity: null,
                    GenerationStatus: StemVisualStatus.Disabled,
                    ActiveOperationId: null,
                    SelectedCandidate: null,
                    ApprovedCandidate: null,
                    CanApprove: false,
                    CanRegenerate: false,
                    CanRemove: false,
                    Issues: [],
                    CanConfirmQuestion: false,
                    CannotRegenerateReason: null));
        }
        var revision = await RevisionAsync(identity, ct);
        var operations = await repository.GetOperationsForQuestionAsync(questionId, ct);
        var candidates = await repository.GetCandidatesForOperationsAsync(operations.Select(o => o.OperationId).ToArray(), ct);
        var latestStored = operations.OrderByDescending(o => o.VisualVersion).FirstOrDefault(o =>
            candidates.Any(c => c.OperationId == o.OperationId));
        var currentSnapshot = JsonDocument.Parse(revision.SnapshotJson).RootElement;
        var now = DateTime.UtcNow;
        var result = new List<VisualCandidateDto>();
        foreach (var op in operations)
        {
            var candidate = candidates.SingleOrDefault(c => c.OperationId == op.OperationId);
            string? url = null;
            VisualArtifactRef? output = candidate is null ? null : Parse<VisualArtifactRef>(candidate.OutputRefJson);
            DateTime? expires = null;
            var sameStemArchived = false;
            if (candidate is not null && candidate.Status == StemVisualStatus.Stale && op.OperationId == latestStored?.OperationId)
            {
                var archivedRevision = await repository.GetRevisionAsync(op.QuestionVersion, questionId, ct);
                var archivedSnapshot = JsonDocument.Parse(archivedRevision.SnapshotJson).RootElement;
                sameStemArchived = StemSnapshotProfile.String(currentSnapshot, "stem") == StemSnapshotProfile.String(archivedSnapshot, "stem")
                    && StemSnapshotProfile.String(currentSnapshot, "questionType") == StemSnapshotProfile.String(archivedSnapshot, "questionType");
            }
            if (candidate is not null && (candidate.Status != StemVisualStatus.Stale || sameStemArchived))
            {
                var reference = Parse<VisualArtifactRef>(candidate.OutputRefJson);
                await ReadCheckedAsync(reference, null, op, ct);
                url = await storage.GetPresignedUrlAsync(storageOptions.Value.BucketName, reference.ObjectKey, TimeSpan.FromMinutes(Config.UrlExpiryMinutes), ct);
                expires = DateTime.UtcNow.AddMinutes(Config.UrlExpiryMinutes);
            }
            result.Add(new(op.OperationId, op.VisualId, op.VisualVersion, op.QuestionVersion, op.SnapshotHash,
                candidate?.Status ?? EffectiveStatus(op, now), op.Necessity, url, candidate?.ApprovedByUserId, candidate?.ApprovedAt,
                candidate?.RemovedByUserId, candidate?.RemovedAt, op.TerminalJson is null ? null : JsonSerializer.Deserialize<JsonElement>(op.TerminalJson),
                questionId, output?.ChecksumSha256, output?.MimeType, expires,
                candidate?.Status switch { StemVisualStatus.Approved => "approved", StemVisualStatus.Rejected or StemVisualStatus.Removed => "rejected", StemVisualStatus.Stale => "stale", _ => "pending" },
                candidate is null ? [] : VerificationSummary(candidate)));
        }
        var current = result.Where(x => x.QuestionVersion == identity.CurrentVersion && x.SnapshotHash == revision.SnapshotHash).ToArray();
        var active = operations.Where(x => x.QuestionVersion == identity.CurrentVersion).OrderByDescending(x => x.VisualVersion).FirstOrDefault();
        var activeStatus = active is null ? null : EffectiveStatus(active, now);
        var activeTimedOut = active is not null && activeStatus != active.Status;
        var selected = current.LastOrDefault(x => x.OutputHash is not null && x.Status is StemVisualStatus.ReviewRequired or StemVisualStatus.Approved);
        // An approval survives question edits, so the approved visual may belong to an older question version.
        var approved = result.SingleOrDefault(x => x.OperationId == identity.ApprovedOperationId && x.Status == StemVisualStatus.Approved);
        var approvedIsCurrent = approved is not null && approved.QuestionVersion == identity.CurrentVersion && approved.SnapshotHash == revision.SnapshotHash;
        selected ??= approved;
        var job = await repository.GetJobAsync(jobId, ct);
        var reviewable = job.Status is ExamImportStatus.ReviewRequired or ExamImportStatus.Verified;
        var verified = IsEligible(revision);
        var unsupportedIsBlocking = Config.Policy == "required" || CarriesFigureData(revision);
        // Without hidden figure data a failed/undrawable figure only means "no illustration": not a blocking issue.
        var issues = activeTimedOut
            ? new[] { new VisualIssueDto("VISUAL_TIMEOUT", "Tạo hình quá thời gian chờ. Hãy tạo lại hình.") }
            : activeStatus is StemVisualStatus.BlockedByQuestion or StemVisualStatus.Stale
                || activeStatus == StemVisualStatus.Failed && (unsupportedIsBlocking || !IsContentFailure(active!))
                || activeStatus == StemVisualStatus.Unsupported && unsupportedIsBlocking
            ? new[] { new VisualIssueDto("VISUAL_" + activeStatus, "Visual cần được xử lý trước khi phát hành.") } : [];
        var isFeatureEnabled = Config.Enabled && Config.ProfilesAccepted && Config.AcceptedTemplates.Count > 0;
        var canRegenerate = reviewable && verified && isFeatureEnabled;
        string? cannotRegenerateReason = null;
        if (!canRegenerate)
        {
            if (!isFeatureEnabled)
                cannotRegenerateReason = "Tạo hình chưa được bật trên hệ thống";
            else if (!reviewable)
                cannotRegenerateReason = "Đề không ở trạng thái có thể tạo hình";
            else if (!verified)
                cannotRegenerateReason = "Xác nhận câu hỏi trước khi tạo hình";
        }
        var visual = new QuestionVisualDto(active?.Necessity, activeStatus == StemVisualStatus.Processing ? StemVisualStatus.Pending : activeStatus ?? StemVisualStatus.Pending,
            active?.OperationId, selected, approved, reviewable && verified && selected?.Status == StemVisualStatus.ReviewRequired,
            canRegenerate,
            job.Status == ExamImportStatus.Verified && verified && (approved ?? selected)?.Necessity == "optional"
                && (approved is null || approvedIsCurrent)
                && Config.Policy != "required" && operations.All(o => o.QuestionVersion != identity.CurrentVersion || o.Policy != "required" && o.Necessity != "required"), issues,
            reviewable && revision.VerificationStatus == "needs_review" && !verified,
            cannotRegenerateReason);
        var figureEdit = await FigureEditAsync(identity, revision, approvedIsCurrent ? null : approved, result, ct);
        return new(questionId, identity.CurrentVersion, revision.SnapshotHash, revision.VerificationStatus, result,
            JsonSerializer.Deserialize<JsonElement>(revision.SnapshotJson), JsonSerializer.Deserialize<JsonElement>(revision.RawQuestionJson), visual,
            figureEdit);
    }

    /// <summary>
    /// When the figure shown belongs to an older question version (approvals survive edits), tell whether the
    /// edits since then change what the figure must show, so the teacher is asked to redraw only when needed.
    /// </summary>
    private async Task<FigureEditDto?> FigureEditAsync(ReviewQuestionIdentity identity, ReviewQuestionRevision revision,
        VisualCandidateDto? approvedOlder, IReadOnlyList<VisualCandidateDto> candidates, CancellationToken ct)
    {
        if (candidates.Any(c => c.QuestionVersion == identity.CurrentVersion && c.SnapshotHash == revision.SnapshotHash
                && c.OutputUrl is not null && c.Status is StemVisualStatus.ReviewRequired or StemVisualStatus.Approved))
            return null; // the current version has its own figure
        var shown = approvedOlder?.OutputUrl is not null ? approvedOlder
            : candidates.LastOrDefault(c => c.Status == StemVisualStatus.Stale && c.OutputUrl is not null
                && c.QuestionVersion < identity.CurrentVersion);
        if (shown is null) return null;
        var impact = await AssessFigureImpactAsync(identity, shown.QuestionVersion, revision, ct);
        return impact.Level == FigureEditImpact.LevelNone ? null
            : new FigureEditDto(impact.Level, impact.Reasons, shown.QuestionVersion);
    }

    /// <summary>What the edits between the version a figure was drawn for and the current revision do to that figure.</summary>
    private async Task<FigureEditImpact.Result> AssessFigureImpactAsync(ReviewQuestionIdentity identity, int drawnVersion,
        ReviewQuestionRevision revision, CancellationToken ct)
    {
        if (drawnVersion == revision.QuestionVersion) return new(FigureEditImpact.LevelNone, []);
        var drawn = await repository.GetRevisionAsync(drawnVersion, identity.QuestionId, ct);
        using var drawnRaw = JsonDocument.Parse(drawn.RawQuestionJson);
        using var currentRaw = JsonDocument.Parse(revision.RawQuestionJson);
        return FigureEditImpact.Assess(
            StemSnapshotProfile.String(drawnRaw.RootElement, "stem"),
            StemSnapshotProfile.String(currentRaw.RootElement, "stem"),
            StemSnapshotProfile.String(drawnRaw.RootElement, "figureSource"),
            StemSnapshotProfile.String(currentRaw.RootElement, "figureSource"),
            StemSnapshotProfile.String(drawnRaw.RootElement, "visualRole"));
    }

    public async Task<Guid> RegenerateAsync(Guid jobId, Guid questionId, VisualRegenerateInput input, CancellationToken ct)
    {
        await (regenerateValidator ?? new VisualRegenerateValidator()).ValidateAndThrowAppAsync(input, ct);
        ProducerReady();
        await using var tx = await unitOfWork.BeginTransactionAsync(ct);
        var identity = await OwnedAsync(jobId, questionId, ct);
        var job = await repository.GetJobAsync(jobId, ct);
        if (job.Status is not (ExamImportStatus.ReviewRequired or ExamImportStatus.Verified)) throw Conflict("Job không ở giai đoạn review.");
        var revision = await RevisionAsync(identity, ct);
        Expected(identity, revision, input.QuestionVersion, input.SnapshotHash);
        if (!IsEligible(revision)) throw Conflict("Câu hỏi chưa được xác nhận, chưa đủ điều kiện tạo visual.");
        SourceVisualIdentity? source = null;
        if (input.SourceVisualId.HasValue != input.SourceVisualVersion.HasValue) throw new BadRequestException("Source visual cần cả ID và version.");
        if (input.SourceVisualId is { } sourceId && input.SourceVisualVersion is { } sourceVersion)
        {
            if (!await repository.HasSourceOperationAsync(identity.CurrentVersion, questionId, sourceId, sourceVersion, ct)) throw Conflict("Source visual precondition không khớp.");
            source = new(sourceId, sourceVersion);
        }
        var op = await ReserveAsync(job.TeacherId, identity, revision, input.IdempotencyKey, source, ct, "required");
        TouchJob(job);
        await unitOfWork.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
        return op.OperationId;
    }

    public async Task ApproveAsync(Guid jobId, Guid questionId, VisualSelectionInput input, CancellationToken ct)
    {
        await (selectionValidator ?? new VisualSelectionValidator()).ValidateAndThrowAppAsync(input, ct);
        await using var tx = await unitOfWork.BeginTransactionAsync(ct);
        var identity = await OwnedAsync(jobId, questionId, ct);
        var job = await repository.GetJobAsync(jobId, ct);
        if (job.Status is not (ExamImportStatus.ReviewRequired or ExamImportStatus.Verified)) throw Conflict("Job không ở giai đoạn review.");
        var revision = await RevisionAsync(identity, ct);
        Expected(identity, revision, input.QuestionVersion, input.SnapshotHash);
        if (!IsEligible(revision)) throw Conflict("Câu hỏi chưa được kiểm chứng.");
        var op = await repository.FindSelectedOperationAsync(input.QuestionVersion, input.VisualVersion, input.VisualId, questionId, ct)
            ?? throw Conflict("Không có exact visual reservation.");
        if (op.SnapshotHash != input.SnapshotHash || op.Status != StemVisualStatus.ReviewRequired) throw Conflict("Visual không đủ điều kiện duyệt.");
        var candidate = await repository.GetCandidateAsync(op.OperationId, ct);
        if (candidate.Status is not (StemVisualStatus.ReviewRequired or StemVisualStatus.Approved)) throw Conflict("Visual candidate stale.");
        ExpectedOutput(candidate, input);
        await CheckCandidateAsync(op, candidate, ct);
        candidate.Status = StemVisualStatus.Approved; candidate.ApprovedByUserId = currentUser.UserId; candidate.ApprovedAt = DateTime.UtcNow;
        identity.ApprovedOperationId = op.OperationId;
        Touch(identity); TouchJob(job);
        await unitOfWork.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    public async Task CancelAsync(Guid jobId, Guid questionId, VisualSelectionInput input, CancellationToken ct)
    {
        await (selectionValidator ?? new VisualSelectionValidator()).ValidateAndThrowAppAsync(input, ct);
        await using var tx = await unitOfWork.BeginTransactionAsync(ct);
        var identity = await OwnedAsync(jobId, questionId, ct);
        var job = await repository.GetJobAsync(jobId, ct);
        if (job.Status is not (ExamImportStatus.ReviewRequired or ExamImportStatus.Verified)) throw Conflict("Job không ở giai đoạn review.");
        Expected(identity, await RevisionAsync(identity, ct), input.QuestionVersion, input.SnapshotHash);
        var op = await repository.FindSelectedOperationAsync(input.QuestionVersion, input.VisualVersion, input.VisualId, questionId, ct) ?? throw Conflict("Visual reservation không tồn tại.");
        if (op.SnapshotHash != input.SnapshotHash || identity.ApprovedOperationId == op.OperationId)
            throw Conflict("Không thể cancel approved visual hoặc binding sai.");
        op.CancelledAt ??= DateTime.UtcNow;
        op.Status = StemVisualStatus.Stale;
        var candidate = await repository.FindCandidateAsync(op.OperationId, ct);
        if (candidate is not null) candidate.Status = StemVisualStatus.Stale;
        Touch(op); Touch(identity); TouchJob(job);
        await unitOfWork.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    public async Task RemoveOptionalAsync(Guid jobId, Guid questionId, VisualSelectionInput input, CancellationToken ct)
    {
        await (selectionValidator ?? new VisualSelectionValidator()).ValidateAndThrowAppAsync(input, ct);
        await using var tx = await unitOfWork.BeginTransactionAsync(ct);
        var identity = await OwnedAsync(jobId, questionId, ct);
        var job = await repository.GetJobAsync(jobId, ct);
        var revision = await RevisionAsync(identity, ct);
        Expected(identity, revision, input.QuestionVersion, input.SnapshotHash);
        if (job.Status != ExamImportStatus.Verified || !IsEligible(revision) || Config.Policy == "required")
            throw Conflict("Chỉ bỏ optional visual khi question review đã hợp lệ và không yêu cầu hình.");
        var op = await repository.FindSelectedOperationAsync(input.QuestionVersion, input.VisualVersion, input.VisualId, questionId, ct) ?? throw Conflict("Visual reservation không tồn tại.");
        if (op.SnapshotHash != input.SnapshotHash || op.Necessity != "optional" || op.Policy == "required" || op.Status != StemVisualStatus.ReviewRequired
            || await repository.HasRequiredOperationAsync(input.QuestionVersion, questionId, ct)) throw Conflict("Required/unresolved visual không được remove.");
        var candidate = await repository.GetCandidateAsync(op.OperationId, ct);
        if (candidate.Status is not (StemVisualStatus.ReviewRequired or StemVisualStatus.Approved or StemVisualStatus.Removed)) throw Conflict("Candidate stale.");
        if (identity.ApprovedOperationId is { } selected && selected != op.OperationId)
            throw Conflict("Remove phải chọn đúng active approved visual.");
        await CheckCandidateAsync(op, candidate, ct);
        candidate.Status = StemVisualStatus.Removed; candidate.RemovedByUserId = currentUser.UserId; candidate.RemovedAt = DateTime.UtcNow;
        identity.ApprovedOperationId = null;
        Touch(identity); TouchJob(job);
        await unitOfWork.SaveChangesAsync(ct);
        await tx.CommitAsync(ct);
    }

    public async Task ValidateAndPinPublicationAsync(ExamImportJob job, Assignment assignment, CancellationToken ct)
    {
        var identities = await repository.GetIdentitiesForJobAsync(job.JobId, ct);
        foreach (var identity in identities)
        {
            var revision = await RevisionAsync(identity, ct);
            var operations = await repository.GetOperationsForRevisionAsync(identity.CurrentVersion, identity.QuestionId, ct);
            // The approval survives question edits, so the approved operation may belong to an older question version.
            var selected = identity.ApprovedOperationId.HasValue
                ? operations.SingleOrDefault(x => x.OperationId == identity.ApprovedOperationId)
                    ?? await repository.GetOperationAsync(identity.ApprovedOperationId.Value, ct)
                : null;
            if (!Config.Enabled && operations.Count == 0 && selected is null && Config.Policy != "required") continue; // v1 OFF regression.
            if (!IsEligible(revision)) throw new StemVisualValidationException("QUESTION_REVERIFICATION_REQUIRED", "Câu hỏi sửa chưa được giáo viên xác nhận.");
            // Approvals survive edits, which is fine for wording fixes. An edit that changes what the figure must show
            // (a point, a measurement, a construction step) would publish a figure contradicting the text: block it until
            // the teacher redraws or removes the figure. This covers a regenerate that landed after such an edit too.
            if (selected is not null && selected.QuestionVersion < identity.CurrentVersion)
            {
                var impact = await AssessFigureImpactAsync(identity, selected.QuestionVersion, revision, ct);
                if (impact.Level == FigureEditImpact.LevelFigure)
                    throw new StemVisualValidationException("VISUAL_OUTDATED_BY_EDIT",
                        $"Hình của câu {identity.SourceSequence} được vẽ cho đề trước khi sửa ({string.Join(" ", impact.Reasons)}). "
                        + "Hãy tạo lại hoặc xóa hình trước khi xuất bản.");
            }
            if (Config.Policy == "required" && operations.Count == 0 && selected is null) throw new StemVisualValidationException("VISUAL_REQUIRED", "Required visual chưa được tạo.");
            if (selected is null)
            {
                if (Config.Policy == "required") throw new StemVisualValidationException("VISUAL_REQUIRED", "Required policy cần exact approved visual.");
                var latest = operations.OrderByDescending(x => x.VisualVersion).FirstOrDefault();
                var removed = await repository.FindRemovedCandidateAsync(operations.Select(o => o.OperationId).ToArray(), ct);
                var removalValid = removed is not null && Config.Policy != "required"
                    && operations.All(x => x.Policy != "required" && x.Necessity != "required")
                    && operations.Single(x => x.OperationId == removed.OperationId).Necessity == "optional";
                // An edited question (new version) has no visual operation of its own. It stays publishable as plain text
                // as long as no earlier version of it required a visual.
                var allOperations = await repository.GetOperationsForQuestionAsync(identity.QuestionId, ct);
                // A figure that carries data the student needs is never optional. Any other question (plain
                // algebra) stays publishable as text even if an earlier version asked for an image.
                var carriesFigureData = CarriesFigureData(revision);
                var noVisualNeeded = operations.Count == 0
                    && (!carriesFigureData || allOperations.All(x => x.Policy != "required" && x.Necessity != "required"));
                // The teacher deleted the image on purpose (the newest visual was rejected/removed by them): the question
                // is published as plain text, even though that visual was generated with a "required" request.
                var storedCandidates = await repository.GetCandidatesForOperationsAsync(allOperations.Select(o => o.OperationId).ToArray(), ct);
                var newestOperation = allOperations.OrderByDescending(x => x.VisualVersion).FirstOrDefault();
                var teacherRemoved = Config.Policy != "required" && newestOperation is not null
                    && storedCandidates.Any(c => c.OperationId == newestOperation.OperationId
                        && (c.Status == StemVisualStatus.Rejected && c.RejectedByUserId != null
                            || c.Status == StemVisualStatus.Removed && c.RemovedByUserId != null));
                // The figure could not be drawn (no template, contradictory data, render/verify failure). The question
                // text alone is complete unless the figure carries hidden data, so it is published as text instead of
                // leaving the teacher stuck with an image that will never exist.
                var rendererUnsupported = Config.Policy != "required" && !carriesFigureData && latest is not null
                    && (latest.Status == StemVisualStatus.Unsupported || IsContentFailure(latest));
                if (!removalValid && !noVisualNeeded && !teacherRemoved && !rendererUnsupported && (latest is null || latest.Necessity != "optional" || latest.Policy == "required"
                    || latest.Status is not (StemVisualStatus.NotRequired or StemVisualStatus.Disabled)))
                    throw new StemVisualValidationException("VISUAL_NOT_PUBLISHABLE", "Visual required/unresolved/stale/unapproved chặn publish.");
            }
            var question = assignment.Questions.SingleOrDefault(x => !x.IsDeleted && x.QuestionId == identity.QuestionId)
                ?? throw Conflict("Published question không khớp review identity.");
            using var snapshot = JsonDocument.Parse(revision.SnapshotJson);
            // Whitespace/math-delimiter rewrites by the editor are not edits (see InvalidateEditAsync), so the
            // published text is compared in the same normalized form as the verified snapshot.
            if (NormalizeText(question.Content) != NormalizeText(snapshot.RootElement.GetProperty("stem").GetString())
                || question.QuestionType.ToLowerInvariant() != snapshot.RootElement.GetProperty("questionType").GetString())
                throw Conflict("Published content không khớp exact snapshot revision.");
            var options = question.Options.Where(x => !x.IsDeleted).OrderBy(x => x.OrderIndex).ToArray();
            var kind = snapshot.RootElement.GetProperty("questionType").GetString();
            if (kind is "mcq" or "true_false")
            {
                var items = snapshot.RootElement.GetProperty(kind == "mcq" ? "choices" : "statements").EnumerateArray().ToArray();
                var correctLabels = snapshot.RootElement.GetProperty("correctLabels").EnumerateArray().Select(x => x.GetString()).ToHashSet();
                if (items.Length != options.Length || items.Where((item, i) => NormalizeText(options[i].Content) != NormalizeText(item.GetProperty("content").GetString())
                    || options[i].IsCorrect != (kind == "mcq" ? correctLabels.Contains(item.GetProperty("label").GetString()) : item.GetProperty("isCorrect").GetBoolean())).Any())
                    throw Conflict("Published choices/statements không khớp exact snapshot revision.");
            }
            // The published binding follows the approved visual's own question version/hash, which may be older
            // than the current text because approvals are never dropped by edits.
            question.PublishedQuestionVersion = selected?.QuestionVersion ?? identity.CurrentVersion;
            question.PublishedSnapshotHash = selected?.SnapshotHash ?? revision.SnapshotHash;
            question.PublishedVisualOperationId = selected?.OperationId;
            if (selected is not null)
            {
                var candidate = await repository.GetCandidateAsync(selected.OperationId, ct);
                if (candidate.Status != StemVisualStatus.Approved || candidate.ApprovedByUserId is null)
                    throw Conflict("Approved visual không khớp snapshot.");
                await CheckCandidateAsync(selected, candidate, ct);
            }
            Touch(identity); // CAS conflicts with concurrent edits, reservations, approvals and completions.
        }
    }

    public async Task<PublishedVisualDto?> GetPublishedAsync(AssignmentQuestion question, CancellationToken ct)
    {
        if (question.PublishedVisualOperationId is not { } id) return null;
        var op = await repository.GetPublishedOperationAsync(id, ct);
        var candidate = await repository.GetPublishedCandidateAsync(id, ct);
        // A bank copy shows the visual published for the question it was copied from.
        if (candidate.ApprovedByUserId is null || op.QuestionId != (question.SourceQuestionId ?? question.QuestionId)
            || op.QuestionVersion != question.PublishedQuestionVersion
            || op.SnapshotHash != question.PublishedSnapshotHash) throw Conflict("Published visual binding không hợp lệ.");
        var reference = Parse<VisualArtifactRef>(candidate.OutputRefJson);
        await ReadCheckedAsync(reference, null, op, ct);
        return new(op.VisualId, op.VisualVersion, await storage.GetPresignedUrlAsync(storageOptions.Value.BucketName,
            reference.ObjectKey, TimeSpan.FromMinutes(Config.UrlExpiryMinutes), ct), reference.MimeType,
            QuestionId: question.QuestionId, QuestionVersion: question.PublishedQuestionVersion,
            QuestionSnapshotHash: question.PublishedSnapshotHash, OutputHash: reference.ChecksumSha256,
            UrlExpiresAt: DateTime.UtcNow.AddMinutes(Config.UrlExpiryMinutes));
    }
    private void TouchJob(ExamImportJob job) => repository.MarkJobModified(job);

    private async Task CheckCandidateAsync(VisualOperation operation, VisualCandidate candidate, CancellationToken ct)
    {
        try
        {
            await ValidateManifestAsync(operation, new VisualCompletedEvent { Necessity = operation.Necessity!,
                Manifest = JsonSerializer.Deserialize<JsonElement>(candidate.ManifestJson), ManifestRef = Parse<VisualArtifactRef>(candidate.ManifestRefJson) }, ct);
        }
        catch (Exception ex) when (ex is ExamImportEventContractException or JsonException)
        {
            throw new StemVisualValidationException("VISUAL_ARTIFACT_INVALID", "Hình không đủ điều kiện duyệt hoặc phát hành. Vui lòng tạo lại.");
        }
    }
    private static IReadOnlyList<VisualIssueDto> VerificationSummary(VisualCandidate candidate)
    {
        using var manifest = JsonDocument.Parse(candidate.ManifestJson);
        return manifest.RootElement.GetProperty("verificationReports").EnumerateArray()
            .Select(r => new VisualIssueDto(r.GetProperty("gateId").GetString()!, "passed")).ToArray();
    }
    private static void ExpectedOutput(VisualCandidate candidate, VisualSelectionInput input)
    {
        var output = Parse<VisualArtifactRef>(candidate.OutputRefJson);
        if (input.ExpectedOutputHash != output.ChecksumSha256)
            throw new ConflictException("expectedOutputHash không khớp exact candidate.", "STEM_VISUAL_OUTPUT_CONFLICT")
            { CurrentBindings = new { input.VisualId, input.VisualVersion, outputHash = output.ChecksumSha256 } };
    }
    public async Task<IReadOnlyList<ExamImportReviewQuestionDto>> EnrichReviewAsync(Guid jobId,
        IReadOnlyList<ExamImportReviewQuestionDto> questions, CancellationToken ct)
    {
        var ids = await repository.GetQuestionIdsForJobAsync(jobId, ct);
        var result = new List<ExamImportReviewQuestionDto>();
        foreach (var question in questions)
        {
            if (!ids.Contains(question.QuestionId)) { result.Add(question); continue; }
            var visual = await GetReviewAsync(jobId, question.QuestionId, ct);
            result.Add(question with { QuestionVersion = visual.QuestionVersion, QuestionSnapshotHash = visual.SnapshotHash, Visual = visual.Visual });
        }
        return result;
    }
    public async Task<VisualReservationDto> GetReservationAsync(Guid jobId, Guid questionId, Guid operationId, CancellationToken ct)
    {
        await OwnedAsync(jobId, questionId, ct);
        var op = await repository.FindReservationAsync(questionId, operationId, ct)
            ?? throw new NotFoundException("Không tìm thấy visual reservation.");
        return new(op.OperationId, op.VisualId, op.VisualVersion);
    }
    public async Task RejectAsync(Guid jobId, Guid questionId, VisualSelectionInput input, CancellationToken ct)
    {
        await (selectionValidator ?? new VisualSelectionValidator()).ValidateAndThrowAppAsync(input, ct);
        await using var tx = await unitOfWork.BeginTransactionAsync(ct);
        var identity = await OwnedAsync(jobId, questionId, ct);
        var job = await repository.GetJobAsync(jobId, ct);
        if (job.Status is not (ExamImportStatus.ReviewRequired or ExamImportStatus.Verified)) throw Conflict("Job không ở giai đoạn review.");
        var op = await repository.FindSelectedSnapshotOperationAsync(input.QuestionVersion, input.VisualVersion, input.SnapshotHash, input.VisualId, questionId, ct)
            ?? throw Conflict("Không có exact visual reservation.");
        var candidate = await repository.GetCandidateAsync(op.OperationId, ct);
        var currentRevision = await RevisionAsync(identity, ct);
        if (candidate.Status == StemVisualStatus.Approved && op.QuestionVersion < identity.CurrentVersion
            && identity.ApprovedOperationId == op.OperationId)
        {
            // The approved visual carried over from an older question version: the teacher may always remove it.
        }
        else if (candidate.Status == StemVisualStatus.Stale && op.QuestionVersion < identity.CurrentVersion)
        {
            var archivedRevision = await repository.GetRevisionAsync(op.QuestionVersion, questionId, ct);
            var currentSnapshot = JsonDocument.Parse(currentRevision.SnapshotJson).RootElement;
            var archivedSnapshot = JsonDocument.Parse(archivedRevision.SnapshotJson).RootElement;
            if (StemSnapshotProfile.String(currentSnapshot, "stem") != StemSnapshotProfile.String(archivedSnapshot, "stem")
                || StemSnapshotProfile.String(currentSnapshot, "questionType") != StemSnapshotProfile.String(archivedSnapshot, "questionType"))
                throw Conflict("Hình cũ không thuộc cùng nội dung câu hỏi hiện tại.");
        }
        else Expected(identity, currentRevision, input.QuestionVersion, input.SnapshotHash);
        if (candidate.Status is not (StemVisualStatus.ReviewRequired or StemVisualStatus.Approved or StemVisualStatus.Rejected or StemVisualStatus.Stale)) throw Conflict("Candidate không đủ điều kiện reject.");
        ExpectedOutput(candidate, input);
        candidate.Status = StemVisualStatus.Rejected; candidate.RejectedByUserId = currentUser.UserId; candidate.RejectedAt = DateTime.UtcNow;
        if (identity.ApprovedOperationId == op.OperationId) identity.ApprovedOperationId = null;
        Touch(identity); TouchJob(job);
        await unitOfWork.SaveChangesAsync(ct); await tx.CommitAsync(ct);
    }
    public async Task ValidatePublishExpectationAsync(Guid jobId, Guid? expectedReviewVersion,
        IReadOnlyList<VisualPublishBinding>? bindings, CancellationToken ct)
    {
        var teacher = await TeacherAuthorizationHelper.RequireTeacherAsync(currentUser, users, logger, ct);
        var job = await repository.GetJobAsync(jobId, ct);
        if (job.TeacherId != teacher.TeacherId) throw new ForbiddenException("Bạn không có quyền phát hành đề này.");
        var identities = await repository.GetIdentitiesForJobAsync(jobId, ct);
        if (identities.Count == 0) return;
        var operationsExist = await repository.HasOperationsForJobAsync(jobId, ct);
        if (!Config.Enabled && !operationsExist && expectedReviewVersion is null && bindings is null) return;
        if (expectedReviewVersion is null)
            throw new StemVisualValidationException("VISUAL_REVIEW_VERSION_REQUIRED", "Publish cần expectedReviewVersion từ dữ liệu đã review.");
        if (expectedReviewVersion != job.ConcurrencyToken)
            throw new ConflictException("Review revision đã thay đổi.", "STEM_VISUAL_REVIEW_CONFLICT")
            { CurrentBindings = new { jobId, reviewVersion = job.ConcurrencyToken } };
        if (bindings is null || bindings.Count != identities.Count || bindings.Select(x => x.QuestionId).Distinct().Count() != bindings.Count)
            throw new StemVisualValidationException("VISUAL_PUBLISH_BINDINGS_REQUIRED", "Publish cần exact binding của từng câu hỏi.");
        foreach (var identity in identities)
        {
            var input = bindings.SingleOrDefault(x => x.QuestionId == identity.QuestionId)
                ?? throw new StemVisualValidationException("VISUAL_PUBLISH_BINDINGS_REQUIRED", "Thiếu question binding.");
            Expected(identity, await RevisionAsync(identity, ct), input.QuestionVersion, input.QuestionSnapshotHash);
            var approved = identity.ApprovedOperationId is { } selected
                ? await repository.GetOperationAsync(selected, ct) : null;
            if (approved is null)
            {
                if (input.VisualId is not null || input.VisualVersion is not null || input.OutputHash is not null)
                    throw Conflict("Expected approved visual đã thay đổi.");
            }
            else
            {
                var candidate = await repository.GetCandidateAsync(approved.OperationId, ct);
                var output = Parse<VisualArtifactRef>(candidate.OutputRefJson);
                if (input.VisualId != approved.VisualId || input.VisualVersion != approved.VisualVersion || input.OutputHash != output.ChecksumSha256)
                    throw new ConflictException("Expected approved visual đã thay đổi.", "STEM_VISUAL_OUTPUT_CONFLICT")
                    { CurrentBindings = new { identity.QuestionId, approved.VisualId, approved.VisualVersion, outputHash = output.ChecksumSha256 } };
            }
        }
    }
}
