using System.Collections.Concurrent;
using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.Services.Analytics;

namespace TuteClass.Infrastructure.BackgroundJobs;

public sealed record ClassInsightReviewJob(Guid ClassId, IReadOnlyCollection<Guid> StudentIds);

/// <summary>In-process queue; one job per class at a time.</summary>
public sealed class ClassInsightReviewQueue : IClassInsightReviewQueue
{
    private readonly Channel<ClassInsightReviewJob> _channel = Channel.CreateUnbounded<ClassInsightReviewJob>();
    private readonly ConcurrentDictionary<Guid, byte> _pending = new();

    public ChannelReader<ClassInsightReviewJob> Reader => _channel.Reader;

    public bool TryEnqueue(Guid classId, IReadOnlyCollection<Guid> studentIds)
    {
        if (!_pending.TryAdd(classId, 0))
        {
            return false;
        }

        if (_channel.Writer.TryWrite(new ClassInsightReviewJob(classId, studentIds)))
        {
            return true;
        }

        _pending.TryRemove(classId, out _);
        return false;
    }

    public bool IsRunning(Guid classId) => _pending.ContainsKey(classId);

    public void Complete(Guid classId) => _pending.TryRemove(classId, out _);
}

/// <summary>Runs queued class-wide AI reviews one class at a time.</summary>
public sealed class ClassInsightReviewWorker(
    ClassInsightReviewQueue queue,
    IServiceScopeFactory scopes,
    ILogger<ClassInsightReviewWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var job in queue.Reader.ReadAllAsync(stoppingToken))
            {
                try
                {
                    using var scope = scopes.CreateScope();
                    var refreshed = await scope.ServiceProvider
                        .GetRequiredService<StudentInsightMonthlyRefreshService>()
                        .ReviewClassAsync(job.ClassId, job.StudentIds, DateTime.UtcNow, stoppingToken);
                    logger.LogInformation(
                        "Class AI review finished class={ClassId} refreshed={Count}/{Total}",
                        job.ClassId, refreshed, job.StudentIds.Count);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    logger.LogWarning(ex, "Class AI review failed class={ClassId}", job.ClassId);
                }
                finally
                {
                    queue.Complete(job.ClassId);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }
}
