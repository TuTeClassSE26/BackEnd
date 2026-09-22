namespace TuteClass.Infrastructure.BackgroundServices;

public sealed class ChatWorkerOptions
{
    public const string SectionName = "Chat:Worker";

    public bool Enabled { get; set; } = true;

    public int PollIntervalMilliseconds { get; set; } = 1000;

    public int BatchSize { get; set; } = 20;

    public int Concurrency { get; set; } = 2;

    public int LeaseSeconds { get; set; } = 60;

    public int MembershipReconcileIntervalMinutes { get; set; } = 15;
}
