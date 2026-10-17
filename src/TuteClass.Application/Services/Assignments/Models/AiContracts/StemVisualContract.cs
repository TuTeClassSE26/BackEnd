using System.Text.Json;
using System.Text.Json.Serialization;

namespace TuteClass.Application.Services.Assignments.Models.AiContracts;

public static class StemVisualContract
{
    public const int SchemaVersion = 2;
    public const string JobType = "ai.visual.generate";
    public const string EventType = "StemVisualGenerateRequested";
    public const string RequestedRoutingKey = "ai.visual.generate.requested";
    public const string EventBindingPattern = "ai.visual.generate.*";
    public static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };
}

public sealed record VisualArtifactRef(string StorageProfileId, string ObjectKey, string MimeType,
    string ChecksumSha256, long SizeBytes, int[]? Dimensions = null);
public sealed record SourceVisualIdentity(Guid SourceVisualId, int SourceVisualVersion);

public record VisualBinding
{
    public int SchemaVersion { get; init; } = 2;
    public Guid MessageId { get; init; }
    public Guid JobId { get; init; }
    public string JobType { get; init; } = StemVisualContract.JobType;
    public string? CorrelationId { get; init; }
    public DateTimeOffset RequestedAt { get; init; }
    public Guid OperationId { get; init; }
    public Guid AssignmentJobId { get; init; }
    public int SourceSequence { get; init; }
    public Guid QuestionId { get; init; }
    public int QuestionVersion { get; init; }
    public string QuestionSnapshotHash { get; init; } = "";
    public string SnapshotHashProfile { get; init; } = "";
    public Guid VisualId { get; init; }
    public int VisualVersion { get; init; }
}

public sealed record VisualGenerateRequest : VisualBinding
{
    public string IdempotencyKey { get; init; } = "";
    public string VisualPolicy { get; init; } = "auto";
    public JsonElement? QuestionSnapshot { get; init; }
    public VisualArtifactRef? SnapshotArtifactRef { get; init; }
    public DateTime DeadlineAt { get; init; }
    public SourceVisualIdentity? SourceVisual { get; init; }
}

public sealed record VisualProgressEvent : VisualBinding
{
    public string Stage { get; init; } = "";
    public int Attempt { get; init; }
}
public sealed record VisualCompletedEvent : VisualBinding
{
    public string Necessity { get; init; } = "";
    public JsonElement Manifest { get; init; }
    public VisualArtifactRef? ManifestRef { get; init; }
}
public sealed record VisualDecidedEvent : VisualBinding
{
    public string Status { get; init; } = "";
    public string? Necessity { get; init; }
    public string DecisionReason { get; init; } = "";
    public string? DetailCode { get; init; }
}
public sealed record VisualFailedEvent : VisualBinding
{
    public string? Necessity { get; init; }
    public string FailedStage { get; init; } = "";
    public string? GateId { get; init; }
    public string ErrorCode { get; init; } = "";
    public string? DetailCode { get; init; }
    public int Attempt { get; init; }
    public bool Retryable { get; init; }
}

public sealed class StemVisualOptions
{
    public bool Enabled { get; set; } // Consumer first, producer OFF until both services accept the profiles.
    public bool ProfilesAccepted { get; set; }
    public string Policy { get; set; } = "auto";
    public string HashProfile { get; set; } = "stem-snapshot-draft-1";
    public string StorageProfileId { get; set; } = "stem-private-v1";
    public string AllowedPrefix { get; set; } = "stem-visual/";
    public int DeadlineMinutes { get; set; } = 10;
    public long MaxArtifactBytes { get; set; } = 10 * 1024 * 1024;
    public int UrlExpiryMinutes { get; set; } = 10;
    public string RendererVersion { get; set; } = "1";
    public string ConfigVersion { get; set; } = "1";
    public Dictionary<string, string> AcceptedTemplates { get; set; } = [];
}
