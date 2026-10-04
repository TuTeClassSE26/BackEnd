namespace TuteClass.Infrastructure.ExternalServices.Ai;

public sealed class AiServiceOptions
{
    public const string SectionName = "AiService";

    /// <summary>
    /// Base URL of the external AI service (separate Git repository).
    /// Example: http://localhost:5100
    /// </summary>
    public string BaseUrl { get; set; } = string.Empty;

    public int TimeoutSeconds { get; set; } = 300;
}
