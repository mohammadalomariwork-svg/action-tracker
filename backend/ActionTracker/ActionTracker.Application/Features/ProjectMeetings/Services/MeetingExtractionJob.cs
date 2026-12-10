using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.DocumentAi;
using ActionTracker.Application.Features.DocumentAi.Interfaces;
using ActionTracker.Application.Features.Documents;
using ActionTracker.Application.Features.Notifications;
using ActionTracker.Application.Features.Notifications.DTOs;
using ActionTracker.Application.Features.ProjectMeetings.Interfaces;
using ActionTracker.Application.Features.ProjectStatusUpdates;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using static ActionTracker.Application.Features.ProjectMeetings.ProjectMeetingRules;

namespace ActionTracker.Application.Features.ProjectMeetings.Services;

/// <summary>
/// One step of reading a meeting's minutes (WO-2026-14 MM-2). Runs in the background without a
/// signed-in user and is refused inside an HTTP request.
/// <list type="number">
/// <item>No job yet: the time the file is sent is saved first, then <c>StartExtractData</c>; its job
/// id is saved and the next step scheduled. A re-run that finds the file sent but no job id never
/// sends it again — the attempt fails ("interrupted"), Retry is offered. When Start answers 503
/// (jobs not set up on the server), the direct <c>ExtractData</c> call is made in the same step.</item>
/// <item>A job: <c>GetJob</c> every <see cref="ProjectMeetingRules.PollInterval"/>; its pages are
/// stored; done → <c>GetJobResult</c> → the answer checked (<see cref="MinutesReader"/>) → Ready for
/// review; failed, a failure kind or the longest wait passed → Failed with the application's sentence.</item>
/// </list>
/// It only reads the document service and writes the meeting and its proposed actions: it creates no
/// action item, assigns nobody and notifies only the uploader (in-app). Logs carry ids, kinds, counts
/// and durations — never anything of the document or the answer.
/// </summary>
public sealed class MeetingExtractionJob : IMeetingExtractionJob
{
    private readonly IAppDbContext _db;
    private readonly IDocumentAiConfigService _documentAi;
    private readonly IDocumentExtractionClient _client;
    private readonly IMeetingExtractionQueue _queue;
    private readonly INotificationService _notifications;
    private readonly IBackgroundContext _background;
    private readonly ILogger<MeetingExtractionJob> _logger;
    private readonly TimeProvider _clock;

    public MeetingExtractionJob(
        IAppDbContext db,
        IDocumentAiConfigService documentAi,
        IDocumentExtractionClient client,
        IMeetingExtractionQueue queue,
        INotificationService notifications,
        IBackgroundContext background,
        ILogger<MeetingExtractionJob> logger,
        TimeProvider? clock = null)
    {
        _db            = db;
        _documentAi    = documentAi;
        _client        = client;
        _queue         = queue;
        _notifications = notifications;
        _background    = background;
        _logger        = logger;
        _clock         = clock ?? TimeProvider.System;
    }

    private DateTime UtcNow => _clock.GetUtcNow().UtcDateTime;

    public async Task RunAsync(Guid meetingId, int attempt, CancellationToken ct = default)
    {
        if (!_background.IsBackground)
            throw new InvalidOperationException("The meeting extraction runs only in the background.");

        // Through the query filter: a meeting removed, or of a deleted project, is not read further.
        var meeting = await _db.ProjectMeetings.FirstOrDefaultAsync(m => m.Id == meetingId, ct);
        if (meeting is null || meeting.Status != ProjectMeetingStatus.Processing || meeting.AttemptCount != attempt)
        {
            _logger.LogInformation("Meeting {MeetingId}: extraction step of attempt {Attempt} has nothing to do", meetingId, attempt);
            return;
        }

        DocumentAiSettings settings;
        try
        {
            settings = await _documentAi.EnsureAvailableAsync(ct);
        }
        catch (DocumentAiUnavailableException)
        {
            await FailAsync(meeting, Kinds.FeatureOff, ct);
            return;
        }

        if (UtcNow - meeting.AttemptStartedAt > TimeSpan.FromMinutes(settings.MaxWaitMinutes))
        {
            await FailAsync(meeting, Kinds.WaitExceeded, ct);
            return;
        }

        if (meeting.ConverterJobId is null) await StartAsync(meeting, settings, ct);
        else await PollAsync(meeting, settings, ct);
    }

    // ── Start ────────────────────────────────────────────────────────────────

    private async Task StartAsync(ProjectMeeting meeting, DocumentAiSettings settings, CancellationToken ct)
    {
        if (meeting.FileSentAt is not null)
        {
            // An earlier run sent the file and stopped before it saved the job id: never send it twice.
            await FailAsync(meeting, Kinds.Interrupted, ct);
            return;
        }

        var file = await _db.Documents.AsNoTracking()
            .Where(d => d.RelatedEntityType == DocumentEntityTypes.ProjectMeeting && d.RelatedEntityId == meeting.Id)
            .OrderBy(d => d.CreatedAt)
            .Select(d => new { d.FileName, d.Content })
            .FirstOrDefaultAsync(ct);
        if (file is null)
        {
            await FailAsync(meeting, Kinds.NoFile, ct);
            return;
        }

        meeting.FileSentAt = UtcNow;
        if (!await SaveAsync(meeting, ct)) return;

        var started = await _client.StartExtractAsync(settings.Connection, Request(meeting, file.FileName, file.Content), ct);
        if (started.Succeeded)
        {
            var jobId = started.Value!;
            if (jobId.Length > JobIdMax)
            {
                await FailAsync(meeting, nameof(ConverterFailureKind.Invalid), ct);
                return;
            }
            meeting.ConverterJobId = jobId;
            if (!await SaveAsync(meeting, ct)) return;
            _logger.LogInformation("Meeting {MeetingId}: extraction job started (attempt {Attempt})", meeting.Id, meeting.AttemptCount);
            _queue.Schedule(meeting.Id, meeting.AttemptCount, PollInterval);
            return;
        }

        if (started.Failure!.Kind == ConverterFailureKind.Unavailable)
        {
            // Appendix A: jobs not set up on the server → the direct call, once, in this step.
            _logger.LogInformation("Meeting {MeetingId}: jobs are not available on the document service, reading directly", meeting.Id);
            var direct = await _client.ExtractAsync(settings.Connection, Request(meeting, file.FileName, file.Content), ct);
            if (direct.Succeeded) await CompleteAsync(meeting, direct.Value!, ct);
            else await FailAsync(meeting, direct.Failure!.Kind.ToString(), ct);
            return;
        }

        await FailAsync(meeting, started.Failure.Kind.ToString(), ct);
    }

    private static ExtractionRequest Request(ProjectMeeting meeting, string storedFileName, byte[] content) => new()
    {
        FileName  = ServiceFileName(storedFileName),
        Content   = new MemoryStream(content, writable: false),
        Prompts   = MeetingExtractionPrompts.Current,
        Reference = meeting.Id.ToString(),
    };

    // ── Poll ─────────────────────────────────────────────────────────────────

    /// <summary>No answer, or the service busy: ask again at the next step (the longest wait still applies).</summary>
    private static bool IsTransient(ConverterFailureKind kind) =>
        kind is ConverterFailureKind.Unreachable or ConverterFailureKind.TimedOut
            or ConverterFailureKind.Unavailable or ConverterFailureKind.ModelFailed;

    private async Task PollAsync(ProjectMeeting meeting, DocumentAiSettings settings, CancellationToken ct)
    {
        var reference = meeting.Id.ToString();
        var asked = await _client.GetJobAsync(settings.Connection, meeting.ConverterJobId!, reference, ct);
        if (!asked.Succeeded)
        {
            var kind = asked.Failure!.Kind;
            if (IsTransient(kind)) _queue.Schedule(meeting.Id, meeting.AttemptCount, PollInterval);
            else await FailAsync(meeting, kind.ToString(), ct);
            return;
        }

        var job = asked.Value!;
        if (job.IsFailed)
        {
            if (IsServiceRestart(job.Error))
            {
                await FailAsync(meeting, Kinds.ServiceRestarted, ct);
                return;
            }
            // A failed job's result answers the direct call's error with the same status (Appendix A).
            var failed = await _client.GetJobResultAsync(settings.Connection, meeting.ConverterJobId!, reference, ct);
            var kind = failed.Succeeded || failed.Failure!.Kind == ConverterFailureKind.JobNotFinished
                ? ConverterFailureKind.ModelFailed
                : failed.Failure.Kind;
            await FailAsync(meeting, kind.ToString(), ct);
            return;
        }

        if (job.IsDone)
        {
            var result = await _client.GetJobResultAsync(settings.Connection, meeting.ConverterJobId!, reference, ct);
            if (result.Succeeded)
            {
                await CompleteAsync(meeting, result.Value!, ct);
                return;
            }
            var kind = result.Failure!.Kind;
            if (kind == ConverterFailureKind.JobNotFinished || IsTransient(kind))
                _queue.Schedule(meeting.Id, meeting.AttemptCount, PollInterval);
            else
                await FailAsync(meeting, kind.ToString(), ct);
            return;
        }

        // Queued or running.
        if (meeting.PagesDone != job.PagesDone || meeting.PagesTotal != job.PagesTotal)
        {
            meeting.PagesDone = job.PagesDone;
            meeting.PagesTotal = job.PagesTotal;
            if (!await SaveAsync(meeting, ct)) return;
        }
        _queue.Schedule(meeting.Id, meeting.AttemptCount, PollInterval);
    }

    // ── Outcomes ─────────────────────────────────────────────────────────────

    private async Task CompleteAsync(ProjectMeeting meeting, ExtractionResult result, CancellationToken ct)
    {
        meeting.Model        = Line(result.Model, ModelMax);
        meeting.InputTokens  = result.InputTokens;
        meeting.OutputTokens = result.OutputTokens;
        meeting.Cost         = result.Cost;
        meeting.DurationMs   = result.DurationMs;
        meeting.PagesTotal   = result.PageCount > 0 ? result.PageCount : meeting.PagesTotal;
        meeting.PagesDone    = meeting.PagesTotal;
        meeting.Warning      = Text(result.Warning, WarningMax);

        var read = MinutesReader.Read(result.DataJson);
        if (read.Minutes is not { } minutes)
        {
            await FailAsync(meeting, read.FailureKind!, ct);
            return;
        }

        meeting.Title                    = meeting.UploadTitle ?? minutes.DocumentTitle ?? meeting.Title;
        meeting.MeetingNumber            = minutes.MeetingNumber;
        meeting.MeetingDate              = minutes.MeetingDate ?? minutes.DocumentDate;
        meeting.MeetingTime              = minutes.MeetingTime;
        meeting.Location                 = minutes.Location;
        meeting.Duration                 = minutes.Duration;
        meeting.NextMeetingDate          = minutes.NextMeetingDate;
        meeting.Summary                  = minutes.DocumentSummary;
        meeting.IsConfidentialInDocument = minutes.IsConfidential;
        meeting.ExtractionJson           = minutes.ToJson();
        if (minutes.Notes.Count > 0)
            meeting.Warning = Cut(string.Join("\n", new[] { meeting.Warning }.Concat(minutes.Notes).Where(s => !string.IsNullOrEmpty(s))), WarningMax);

        var position = 0;
        foreach (var item in minutes.ActionItems)
        {
            position++;
            var related = item.RelatedDiscussionItem is null
                ? null
                : minutes.DiscussionItems.FirstOrDefault(d => d.ItemNumber == item.RelatedDiscussionItem);
            _db.ProjectMeetingActions.Add(new ProjectMeetingAction
            {
                Id                    = Guid.NewGuid(),
                MeetingId             = meeting.Id,
                SortOrder             = position,
                ExtractedNumber       = item.Number,
                ExtractedDescription  = item.Description,
                ExtractedOwner        = item.Owner,
                ExtractedDueDate      = item.DueDate,
                ExtractedStatus       = item.Status,
                ExtractedPriority     = item.Priority,
                ExtractedNotes        = item.Notes,
                RelatedDiscussionItem = item.RelatedDiscussionItem,
                Title                 = ActionTitle(item.Description, position),
                Description           = ActionDescription(item.Description, item.Notes, meeting.Title, meeting.MeetingDate,
                                            item.RelatedDiscussionItem, related?.Title),
                AssigneeIdsJson       = "[]",
                PlannedEnd            = item.DueDate,
                Priority              = ReviewerPriority(item.Priority),
                State                 = ProjectMeetingActionState.Proposed,
            });
        }

        meeting.Status  = ProjectMeetingStatus.ReadyForReview;
        meeting.ReadyAt = UtcNow;
        if (!await SaveAsync(meeting, ct)) return;

        _logger.LogInformation(
            "Meeting {MeetingId}: ready for review ({Actions} proposed actions, {Pages} pages, {DurationMs} ms, {Notes} list(s) cut)",
            meeting.Id, position, meeting.PagesTotal, result.DurationMs, minutes.Notes.Count);
        await NotifyUploaderAsync(meeting, ready: true, ct);
    }

    private async Task FailAsync(ProjectMeeting meeting, string kind, CancellationToken ct)
    {
        MarkFailed(meeting, kind);
        if (!await SaveAsync(meeting, ct)) return;
        _logger.LogWarning("Meeting {MeetingId}: import failed ({Kind}, attempt {Attempt})", meeting.Id, kind, meeting.AttemptCount);
        await NotifyUploaderAsync(meeting, ready: false, ct);
    }

    /// <summary>
    /// Saves the meeting (and any proposed actions added). False when it was changed or removed at the
    /// same moment (its status or deletion — the concurrency tokens): that change stands, this step stops.
    /// </summary>
    private async Task<bool> SaveAsync(ProjectMeeting meeting, CancellationToken ct)
    {
        try
        {
            await _db.SaveChangesAsync(ct);
            return true;
        }
        catch (DbUpdateConcurrencyException ex)
        {
            foreach (var entry in ex.Entries) entry.State = EntityState.Detached;
            foreach (var action in _db.ProjectMeetingActions.Local.Where(a => a.MeetingId == meeting.Id).ToList())
                _db.ProjectMeetingActions.Local.Remove(action);
            _logger.LogInformation("Meeting {MeetingId}: changed at the same moment, this extraction step stops", meeting.Id);
            return false;
        }
    }

    /// <summary>The uploader only, in-app, while their account is active and they still see the project.</summary>
    private async Task NotifyUploaderAsync(ProjectMeeting meeting, bool ready, CancellationToken ct)
    {
        try
        {
            var uploader = await _db.Users.AsNoTracking()
                .Where(u => u.Id == meeting.UploadedByUserId && u.IsActive)
                .Select(u => u.Id)
                .FirstOrDefaultAsync(ct);
            if (uploader is null) return;

            var workspaceId = await _db.Projects.AsNoTracking()
                .Where(p => p.Id == meeting.ProjectId)
                .Select(p => (Guid?)p.WorkspaceId)
                .FirstOrDefaultAsync(ct);
            if (workspaceId is null) return;
            var stillSees = await StatusUpdateRecipients.StillSeeProjectAsync(
                _db, meeting.ProjectId, workspaceId.Value, new List<string> { uploader }, ct);
            if (stillSees.Count == 0) return;

            var title = NotificationTitle(meeting.Title);
            await _notifications.CreateAsync(new CreateNotificationDto
            {
                UserId            = uploader,
                Title             = ready ? "Minutes ready for review" : "Minutes could not be read",
                Message           = ready
                    ? $"Minutes of {title} are ready for review."
                    : $"Minutes of {title} could not be read: {meeting.FailureMessage}",
                Type              = "Project",
                ActionType        = ready ? "MeetingMinutesReady" : "MeetingMinutesFailed",
                RelatedEntityType = "Project",
                RelatedEntityId   = meeting.ProjectId,
                Url               = MeetingUrl(meeting.ProjectId, meeting.Id),
            });
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning("Meeting {MeetingId}: the uploader could not be notified ({Error})", meeting.Id, ex.GetType().Name);
        }
    }
}
