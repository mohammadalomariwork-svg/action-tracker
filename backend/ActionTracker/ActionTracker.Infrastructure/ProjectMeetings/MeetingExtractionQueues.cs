using System.Collections.Concurrent;
using ActionTracker.Application.Features.ProjectMeetings.Interfaces;
using Hangfire;

namespace ActionTracker.Infrastructure.ProjectMeetings;

/// <summary>
/// The concrete type Hangfire stores for a meeting's extraction step (WO-2026-14 MM-2). Its
/// arguments are the meeting id and the attempt number — nothing of a document. A step that throws
/// (the database unreachable, the server stopping) is retried a few times; the job never sends the
/// file twice (see <c>MeetingExtractionJob</c>), and a meeting whose steps all failed is marked
/// failed when its project's meetings are next read.
/// </summary>
public sealed class MeetingExtractionHangfireJob
{
    private readonly IMeetingExtractionJob _job;

    public MeetingExtractionHangfireJob(IMeetingExtractionJob job) => _job = job;

    [AutomaticRetry(Attempts = 3, OnAttemptsExceeded = AttemptsExceededAction.Delete)]
    [JobDisplayName("Meeting minutes: {0} (attempt {1})")]
    public Task Run(Guid meetingId, int attempt, CancellationToken cancellationToken)
        => _job.RunAsync(meetingId, attempt, cancellationToken);
}

/// <summary>Hangfire's queue "default" (the Data Sync server's) for the extraction steps.</summary>
public sealed class HangfireMeetingExtractionQueue : IMeetingExtractionQueue
{
    private readonly IBackgroundJobClient _client;

    public HangfireMeetingExtractionQueue(IBackgroundJobClient client) => _client = client;

    public void Enqueue(Guid meetingId, int attempt) =>
        _client.Enqueue<MeetingExtractionHangfireJob>(j => j.Run(meetingId, attempt, CancellationToken.None));

    public void Schedule(Guid meetingId, int attempt, TimeSpan delay) =>
        _client.Schedule<MeetingExtractionHangfireJob>(j => j.Run(meetingId, attempt, CancellationToken.None), delay);
}

/// <summary>
/// The <c>Testing</c> environment's queue: records the steps and runs nothing, so the integration
/// host never opens Hangfire. Tests run the steps themselves (<see cref="Drain"/>).
/// </summary>
public sealed class RecordingMeetingExtractionQueue : IMeetingExtractionQueue
{
    private readonly ConcurrentQueue<(Guid MeetingId, int Attempt, TimeSpan Delay)> _steps = new();

    public void Enqueue(Guid meetingId, int attempt) => _steps.Enqueue((meetingId, attempt, TimeSpan.Zero));

    public void Schedule(Guid meetingId, int attempt, TimeSpan delay) => _steps.Enqueue((meetingId, attempt, delay));

    public int Count => _steps.Count;

    /// <summary>The recorded steps, oldest first, removed from the queue.</summary>
    public IReadOnlyList<(Guid MeetingId, int Attempt, TimeSpan Delay)> Drain()
    {
        var list = new List<(Guid, int, TimeSpan)>();
        while (_steps.TryDequeue(out var step)) list.Add(step);
        return list;
    }
}
