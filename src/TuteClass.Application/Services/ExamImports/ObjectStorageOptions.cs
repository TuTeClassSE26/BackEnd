namespace TuteClass.Application.Services.ExamImports;

public sealed class ObjectStorageOptions
{
    public const string SectionName = "ObjectStorage";

    public string BucketName { get; set; } = "tuteclass-exam-imports";

    public string Region { get; set; } = "ap-southeast-1";

    public string? ServiceUrl { get; set; }

    public string? AccessKey { get; set; }

    public string? SecretKey { get; set; }

    public bool ForcePathStyle { get; set; } = true;

    public int TimeoutSeconds { get; set; } = 30;
}
