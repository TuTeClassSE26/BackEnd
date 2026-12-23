namespace TuteClass.Infrastructure.FileStorage;

public sealed class LocalFileStorageOptions
{
    public const string SectionName = "LocalFileStorage";

    /// <summary>
    /// Folder under content root (API project). Default: wwwroot/uploads
    /// </summary>
    public string RootFolder { get; set; } = Path.Combine("wwwroot", "uploads");

    /// <summary>
    /// Public URL path mapped to RootFolder. Default: /uploads
    /// </summary>
    public string RequestPath { get; set; } = "/uploads";

    /// <summary>
    /// Optional absolute API origin (e.g. http://localhost:5261).
    /// When empty, URL is built from the current HTTP request.
    /// </summary>
    public string? PublicBaseUrl { get; set; }
}
