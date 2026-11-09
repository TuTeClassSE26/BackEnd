namespace TuteClass.Application.Services.Analytics;

public sealed class AssessmentPipelineOptions
{
    public const string SectionName = "Assessment";

    /// <summary>When true, overview/list/analysis/comment project from V2 pipeline.</summary>
    public bool UsePipelineV2 { get; set; }

    /// <summary>When true with V1 still serving UI, compute V2 and log metric diffs.</summary>
    public bool ShadowCompareV2 { get; set; }

    /// <summary>
    /// Chat model id used by AI Services for student insights (cache key suffix).
    /// Keep in sync with AI_Services OPENAI_CHAT_MODEL so model swaps miss old cache.
    /// </summary>
    public string? InsightModelId { get; set; }
}
