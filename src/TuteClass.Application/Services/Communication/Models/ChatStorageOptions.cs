namespace TuteClass.Application.Services.Communication.Models;

public sealed class ChatStorageOptions
{
    public const string SectionName = "ChatStorage";

    public string BucketName { get; set; } = string.Empty;

    public string Region { get; set; } = "ap-southeast-1";

    public string KeyPrefix { get; set; } = "chat/";

    public int TemporaryUploadTtlHours { get; set; } = 24;

    public int ReadTimeoutSeconds { get; set; } = 30;

    public int MaxRetryCount { get; set; } = 3;
}
