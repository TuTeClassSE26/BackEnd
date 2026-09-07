namespace TuteClass.Application.Services.Assignments.Models;

public sealed class ObjectStorageOptions
{
    public const string SectionName = "ObjectStorage";

    public string BucketName { get; set; } = string.Empty;

    public string Region { get; set; } = "ap-southeast-1";

    public string? ServiceUrl { get; set; }

    public string? AccessKey { get; set; }

    public string? SecretKey { get; set; }

    public string? SessionToken { get; set; }

    public bool ForcePathStyle { get; set; }

    public int ReadTimeoutSeconds { get; set; } = 30;

    public int MaxRetryCount { get; set; } = 3;
}
