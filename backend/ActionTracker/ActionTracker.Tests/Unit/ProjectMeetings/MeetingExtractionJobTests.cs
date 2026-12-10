using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.DocumentAi;
using ActionTracker.Application.Features.Documents;
using ActionTracker.Application.Features.ProjectMeetings;
using ActionTracker.Application.Features.ProjectMeetings.Services;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using ActionTracker.Infrastructure.ProjectMeetings;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;
using static ActionTracker.Tests.Unit.ProjectMeetings.MeetingTestKit;

namespace ActionTracker.Tests.Unit.ProjectMeetings;

/// <summary>
/// WO-2026-14 MM-2, the extraction job on the EF model (InMemory) with a scripted document service:
/// the file reaches the service once per attempt, also across a re-run of a step; each failure kind
/// ends in Failed with the application's sentence and no proposed action; the 503 fallback; the
/// longest wait; a stale step; the job creates no action item and notifies only the uploader.
/// </summary>
public class MeetingExtractionJobTests : IDisposable
{
    private const string Uploader = "mj-uploader", Other = "mj-other", Gone = "mj-gone", PrivLead = "mj-privlead";
    private static readonly Guid Pub = Guid.NewGuid(), Priv = Guid.NewGuid(), Project = Guid.NewGuid(), PrivProject = Guid.NewGuid();

    private sealed class ManualClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 10, 8, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly string _dbName = Guid.NewGuid().ToString();
    private readonly AppDbContext _db;
    private readonly ManualClock _clock = new();
    private readonly FakeExtractionClient _client = new();
    private readonly FakeDocumentAi _ai = new();
    private readonly RecordingMeetingExtractionQueue _queue = new();
    private readonly RecordingNotifications _notifications = new();

    public MeetingExtractionJobTests()
    {
        _db = NewContext();
        Seed();
    }

    public void Dispose() => _db.Dispose();

    /// <summary>The job's context: no signed-in user (system context).</summary>
    private AppDbContext NewContext()
    {
        var currentUser = new Mock<ICurrentUserService>();
        currentUser.SetupGet(c => c.UserId).Returns((string?)null);
        return new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(_dbName).Options, currentUser.Object);
    }

    private void Seed()
    {
        foreach (var (id, active) in new[] { (Uploader, true), (Other, true), (Gone, false), (PrivLead, true) })
            _db.Users.Add(new ApplicationUser
            {
                Id = id, UserName = id, Email = id + "@test.invalid", FirstName = "F", LastName = id, IsActive = active, CreatedAt = DateTime.UtcNow,
            });
        _db.Workspaces.Add(new Workspace { Id = Pub, Title = "Public", OrganizationUnit = "x", CreatedAt = DateTime.UtcNow });
        _db.Workspaces.Add(new Workspace { Id = Priv, Title = "Private", OrganizationUnit = "x", IsPrivate = true, CreatedAt = DateTime.UtcNow });
        _db.Projects.Add(NewProject(Project, Pub, Uploader));
        _db.Projects.Add(NewProject(PrivProject, Priv, PrivLead));
        _db.SaveChanges();
        _db.ChangeTracker.Clear();
    }

    private static Project NewProject(Guid id, Guid ws, string lead) => new()
    {
        Id = id, ProjectCode = "PRJ-" + id.ToString("N")[..6], Name = "Project", WorkspaceId = ws, ProjectType = ProjectType.Operational,
        Status = ProjectStatus.Active, Priority = ActionPriority.Medium, ProjectManagerUserId = lead,
        PlannedStartDate = new DateTime(2026, 6, 1), PlannedEndDate = new DateTime(2027, 6, 30), CreatedAt = DateTime.UtcNow,
    };

    private Guid SeedMeeting(Guid? project = null, string uploader = Uploader, string? uploadTitle = null, int attempt = 1,
        DateTime? started = null, string fileName = "Board minutes.pdf", bool withFile = true)
    {
        var meeting = new ProjectMeeting
        {
            Id = Guid.NewGuid(), ProjectId = project ?? Project, UploadTitle = uploadTitle, Title = uploadTitle ?? "Board minutes",
            FileSha256 = new string('a', 64), UploadedByUserId = uploader, CreatedAt = _clock.Now.UtcDateTime,
        };
        ProjectMeetingRules.ResetForAttempt(meeting, started ?? _clock.Now.UtcDateTime);
        meeting.AttemptCount = attempt;
        _db.ProjectMeetings.Add(meeting);
        if (withFile)
            _db.Documents.Add(new Document
            {
                Id = Guid.NewGuid(), Name = meeting.Title, FileName = fileName, ContentType = "application/pdf",
                Content = "%PDF-1.7 synthetic"u8.ToArray(), FileSize = 18, RelatedEntityType = DocumentEntityTypes.ProjectMeeting,
                RelatedEntityId = meeting.Id, UploadedByUserId = uploader, CreatedAt = DateTime.UtcNow,
            });
        _db.SaveChanges();
        _db.ChangeTracker.Clear();
        return meeting.Id;
    }

    private MeetingExtractionJob Job(AppDbContext? db = null, bool background = true) => new(
        db ?? _db, _ai, _client, _queue, _notifications, new FixedBackground(background),
        NullLogger<MeetingExtractionJob>.Instance, _clock);

    /// <summary>Runs the first step, then every step it scheduled, as Hangfire would (each in its own context).</summary>
    private async Task RunAllAsync(Guid meetingId, int attempt = 1)
    {
        var steps = new Queue<(Guid, int)>();
        steps.Enqueue((meetingId, attempt));
        for (var i = 0; steps.Count > 0; i++)
        {
            i.Should().BeLessThan(50, "the job ends");
            var (id, a) = steps.Dequeue();
            using (var db = NewContext()) await Job(db).RunAsync(id, a);
            foreach (var s in _queue.Drain())
            {
                s.Delay.Should().BeGreaterThanOrEqualTo(TimeSpan.FromSeconds(5), "GetJob is asked no more often than every 5 seconds");
                steps.Enqueue((s.MeetingId, s.Attempt));
            }
        }
    }

    private ProjectMeeting Load(Guid id)
    {
        using var db = NewContext();
        return db.ProjectMeetings.IgnoreQueryFilters().Include(m => m.Actions).AsNoTracking().Single(m => m.Id == id);
    }

    private void ScriptHappyPath(string data)
    {
        _client.StartAnswers.Enqueue(() => ConverterResult<string>.Ok("job-1"));
        _client.JobAnswers.Enqueue(() => ConverterResult<ConverterJob>.Ok(JobState("queued")));
        _client.JobAnswers.Enqueue(() => ConverterResult<ConverterJob>.Ok(JobState("running", 1, 3)));
        _client.JobAnswers.Enqueue(() => ConverterResult<ConverterJob>.Ok(JobState("done", 3, 3)));
        _client.ResultAnswers.Enqueue(() => ConverterResult<ExtractionResult>.Ok(Result(data)));
    }

    // ── The whole way ────────────────────────────────────────────────────────

    [Fact]
    public async Task An_import_sends_the_file_once_and_proposes_the_actions_for_review()
    {
        var id = SeedMeeting();
        ScriptHappyPath(MinutesJson(actions: 3));

        await RunAllAsync(id);

        var m = Load(id);
        m.Status.Should().Be(ProjectMeetingStatus.ReadyForReview);
        m.ReadyAt.Should().NotBeNull();
        m.Title.Should().Be("Board meeting 3", "no upload title: the document's title");
        m.MeetingDate.Should().Be(new DateOnly(2026, 11, 20));
        m.PagesDone.Should().Be(3);
        m.PagesTotal.Should().Be(3);
        m.Model.Should().Be("test-model");
        m.InputTokens.Should().Be(1000);
        m.PromptVersion.Should().Be(MeetingExtractionPrompts.Version);
        m.FailureKind.Should().BeNull();
        CheckedMinutes.FromJson(m.ExtractionJson)!.ActionItems.Should().HaveCount(3);

        var actions = m.Actions.OrderBy(a => a.SortOrder).ToList();
        actions.Should().HaveCount(3);
        actions.Should().OnlyContain(a => a.State == ProjectMeetingActionState.Proposed && a.AssigneeIdsJson == "[]" && a.MilestoneId == null
                                          && a.CreatedActionItemId == null && a.PlannedEnd == new DateOnly(2026, 12, 15));
        actions[0].Title.Should().Be("Action number 1 <b>from</b> the minutes");
        actions[0].Priority.Should().Be(ActionPriority.High);
        actions[1].Priority.Should().Be(ActionPriority.Medium);
        actions[0].Description.Should().EndWith("From the minutes of Board meeting 3 (2026-11-20), discussion item 1: Budget.");

        _client.StartCalls.Should().Be(1);
        _client.ExtractCalls.Should().Be(0);
        _client.FilesSent.Should().ContainSingle().Which.Should().Match<(string FileName, int Bytes, string Reference, ExtractionPrompts Prompts)>(
            f => f.FileName == "minutes.pdf" && f.Bytes == 18 && f.Reference == id.ToString()
                 && ReferenceEquals(f.Prompts, MeetingExtractionPrompts.Current));

        using (var db = NewContext())
            db.ActionItems.IgnoreQueryFilters().Count().Should().Be(0, "the job creates no action item");
        _notifications.Sent.Should().ContainSingle().Which.Should().Match<Application.Features.Notifications.DTOs.CreateNotificationDto>(n =>
            n.UserId == Uploader && n.Message == "Minutes of Board meeting 3 are ready for review."
            && n.Url == $"/projects/{Project}?view=meetings&meeting={id}");
    }

    [Fact]
    public async Task The_uploaders_own_title_wins_over_the_documents()
    {
        var id = SeedMeeting(uploadTitle: "Steering 3");
        ScriptHappyPath(MinutesJson());
        await RunAllAsync(id);
        Load(id).Title.Should().Be("Steering 3");
    }

    [Fact]
    public async Task While_the_job_runs_its_pages_are_stored()
    {
        var id = SeedMeeting();
        _client.StartAnswers.Enqueue(() => ConverterResult<string>.Ok("job-1"));
        _client.JobAnswers.Enqueue(() => ConverterResult<ConverterJob>.Ok(JobState("running", 2, 7)));

        await Job().RunAsync(id, 1);                        // start
        _queue.Drain().Should().ContainSingle().Which.Delay.Should().Be(ProjectMeetingRules.PollInterval);
        _db.ChangeTracker.Clear();
        await Job().RunAsync(id, 1);                        // first poll

        var m = Load(id);
        (m.Status, m.ConverterJobId, m.PagesDone, m.PagesTotal).Should().Be((ProjectMeetingStatus.Processing, "job-1", 2, 7));
        _queue.Drain().Should().ContainSingle();
    }

    // ── Never twice ──────────────────────────────────────────────────────────

    [Fact]
    public async Task A_rerun_after_the_file_was_sent_never_sends_it_again()
    {
        var id = SeedMeeting();
        // The process stops while the file is being sent: the answer never arrives, the job id is never saved.
        _client.StartAnswers.Enqueue(() => throw new OperationCanceledException("server stopping"));

        var first = async () => await Job().RunAsync(id, 1);
        await first.Should().ThrowAsync<OperationCanceledException>();
        _db.ChangeTracker.Clear();

        await Job().RunAsync(id, 1);                        // Hangfire runs the step again

        _client.StartCalls.Should().Be(1);
        _client.FilesSent.Should().HaveCount(1);
        var m = Load(id);
        m.Status.Should().Be(ProjectMeetingStatus.Failed);
        m.FailureKind.Should().Be(ProjectMeetingRules.Kinds.Interrupted);
        m.FailureMessage.Should().Be(ProjectMeetingRules.InterruptedMessage);
        m.Actions.Should().BeEmpty();
    }

    [Fact]
    public async Task A_rerun_after_the_job_id_was_saved_asks_about_the_job_instead_of_sending()
    {
        var id = SeedMeeting();
        _client.StartAnswers.Enqueue(() => ConverterResult<string>.Ok("job-1"));
        await Job().RunAsync(id, 1);
        _db.ChangeTracker.Clear();
        _queue.Drain();

        // The same first step runs again (a Hangfire retry), then the rest.
        _client.JobAnswers.Enqueue(() => ConverterResult<ConverterJob>.Ok(JobState("done", 1, 1)));
        _client.ResultAnswers.Enqueue(() => ConverterResult<ExtractionResult>.Ok(Result(MinutesJson())));
        await RunAllAsync(id);

        _client.StartCalls.Should().Be(1);
        _client.FilesSent.Should().HaveCount(1);
        Load(id).Status.Should().Be(ProjectMeetingStatus.ReadyForReview);
    }

    [Fact]
    public async Task A_retry_is_a_new_attempt_and_sends_the_stored_file_once_more()
    {
        var id = SeedMeeting();
        _client.StartAnswers.Enqueue(() => Fail<string>(ConverterFailureKind.ModelFailed, ConverterOperation.StartExtract, 500));
        await RunAllAsync(id);
        Load(id).Status.Should().Be(ProjectMeetingStatus.Failed);

        // What the retry route does (ProjectMeetingService.RetryAsync).
        var tracked = _db.ProjectMeetings.Single(m => m.Id == id);
        ProjectMeetingRules.ResetForAttempt(tracked, _clock.Now.UtcDateTime);
        tracked.AttemptCount++;
        _db.SaveChanges();
        _db.ChangeTracker.Clear();

        ScriptHappyPath(MinutesJson());
        await RunAllAsync(id, attempt: 2);

        _client.StartCalls.Should().Be(2, "once for the upload and once for the retry");
        Load(id).Status.Should().Be(ProjectMeetingStatus.ReadyForReview);
    }

    [Fact]
    public async Task A_step_of_an_earlier_attempt_does_nothing()
    {
        var id = SeedMeeting(attempt: 2);
        await Job().RunAsync(id, 1);
        _client.StartCalls.Should().Be(0);
        Load(id).Status.Should().Be(ProjectMeetingStatus.Processing);
        _notifications.Sent.Should().BeEmpty();
    }

    // ── Failures ─────────────────────────────────────────────────────────────

    public static TheoryData<ConverterFailureKind> StartFailures()
    {
        var data = new TheoryData<ConverterFailureKind>();
        foreach (var kind in Enum.GetValues<ConverterFailureKind>())
            if (kind is not ConverterFailureKind.Unavailable) data.Add(kind);   // 503 → the direct call
        return data;
    }

    [Theory]
    [MemberData(nameof(StartFailures))]
    public async Task Each_failure_kind_ends_in_Failed_with_its_sentence_and_no_proposed_action(ConverterFailureKind kind)
    {
        var id = SeedMeeting();
        _client.StartAnswers.Enqueue(() => Fail<string>(kind, ConverterOperation.StartExtract));

        await RunAllAsync(id);

        var m = Load(id);
        m.Status.Should().Be(ProjectMeetingStatus.Failed);
        m.FailureKind.Should().Be(kind.ToString());
        m.FailureMessage.Should().Be(ConverterMessages.For(kind));
        m.Actions.Should().BeEmpty();
        m.ExtractionJson.Should().BeNull();
        _notifications.Sent.Should().ContainSingle().Which.Message.Should().Be($"Minutes of Board minutes could not be read: {ConverterMessages.For(kind)}");
    }

    [Theory]
    [InlineData(ConverterFailureKind.JobNotFound)]
    [InlineData(ConverterFailureKind.JobExpired)]
    [InlineData(ConverterFailureKind.Unauthorized)]
    public async Task A_job_that_is_gone_or_refused_while_polling_ends_in_Failed(ConverterFailureKind kind)
    {
        var id = SeedMeeting();
        _client.StartAnswers.Enqueue(() => ConverterResult<string>.Ok("job-1"));
        _client.JobAnswers.Enqueue(() => Fail<ConverterJob>(kind, ConverterOperation.GetJob));

        await RunAllAsync(id);

        var m = Load(id);
        (m.Status, m.FailureKind, m.FailureMessage).Should().Be((ProjectMeetingStatus.Failed, kind.ToString(), ConverterMessages.For(kind)));
        m.Actions.Should().BeEmpty();
    }

    [Fact]
    public async Task A_job_that_failed_takes_the_kind_of_its_results_error()
    {
        var id = SeedMeeting();
        _client.StartAnswers.Enqueue(() => ConverterResult<string>.Ok("job-1"));
        _client.JobAnswers.Enqueue(() => ConverterResult<ConverterJob>.Ok(JobState("failed", error: "No text")));
        _client.ResultAnswers.Enqueue(() => Fail<ExtractionResult>(ConverterFailureKind.NoText, ConverterOperation.GetJobResult, 422));

        await RunAllAsync(id);

        Load(id).FailureKind.Should().Be(nameof(ConverterFailureKind.NoText));
    }

    [Fact]
    public async Task A_restart_of_the_service_fails_the_import_and_offers_retry()
    {
        var id = SeedMeeting();
        _client.StartAnswers.Enqueue(() => ConverterResult<string>.Ok("job-1"));
        _client.JobAnswers.Enqueue(() => ConverterResult<ConverterJob>.Ok(JobState("failed", error: "The server restarted. Send the file again.")));

        await RunAllAsync(id);

        var m = Load(id);
        (m.FailureKind, m.FailureMessage).Should().Be((ProjectMeetingRules.Kinds.ServiceRestarted, ProjectMeetingRules.ServiceRestartedMessage));
        _client.ResultAnswers.Should().BeEmpty();
    }

    [Fact]
    public async Task No_answer_while_polling_asks_again_until_the_longest_wait()
    {
        var id = SeedMeeting();
        _client.StartAnswers.Enqueue(() => ConverterResult<string>.Ok("job-1"));
        _client.JobAnswers.Enqueue(() => Fail<ConverterJob>(ConverterFailureKind.Unreachable, ConverterOperation.GetJob));
        _client.JobAnswers.Enqueue(() => Fail<ConverterJob>(ConverterFailureKind.TimedOut, ConverterOperation.GetJob));
        _client.JobAnswers.Enqueue(() => ConverterResult<ConverterJob>.Ok(JobState("done", 1, 1)));
        _client.ResultAnswers.Enqueue(() => Fail<ExtractionResult>(ConverterFailureKind.JobNotFinished, ConverterOperation.GetJobResult, 409));
        _client.JobAnswers.Enqueue(() => ConverterResult<ConverterJob>.Ok(JobState("done", 1, 1)));
        _client.ResultAnswers.Enqueue(() => ConverterResult<ExtractionResult>.Ok(Result(MinutesJson())));

        await RunAllAsync(id);

        Load(id).Status.Should().Be(ProjectMeetingStatus.ReadyForReview);
        _client.JobCalls.Should().Be(4);
    }

    [Fact]
    public async Task The_longest_wait_ends_the_import_without_asking_the_service()
    {
        var id = SeedMeeting(started: _clock.Now.UtcDateTime.AddMinutes(-31));
        await RunAllAsync(id);

        var m = Load(id);
        (m.FailureKind, m.FailureMessage).Should().Be((ProjectMeetingRules.Kinds.WaitExceeded, ConverterMessages.TimedOutDuringImport));
        _client.StartCalls.Should().Be(0);
    }

    [Fact]
    public async Task The_feature_switched_off_meanwhile_ends_the_import()
    {
        var id = SeedMeeting();
        _ai.Enabled = false;
        await RunAllAsync(id);
        Load(id).FailureKind.Should().Be(ProjectMeetingRules.Kinds.FeatureOff);
        _client.StartCalls.Should().Be(0);
    }

    [Fact]
    public async Task A_missing_file_ends_the_import_without_a_call()
    {
        var id = SeedMeeting(withFile: false);
        await RunAllAsync(id);
        Load(id).FailureKind.Should().Be(ProjectMeetingRules.Kinds.NoFile);
        _client.StartCalls.Should().Be(0);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(0)]
    public async Task A_document_that_is_not_minutes_ends_in_Failed_with_the_Q7_sentence(int typeId)
    {
        var id = SeedMeeting();
        ScriptHappyPath(MinutesJson(typeId: typeId));
        await RunAllAsync(id);

        var m = Load(id);
        (m.Status, m.FailureMessage).Should().Be((ProjectMeetingStatus.Failed, "This document was not recognised as meeting minutes."));
        m.Actions.Should().BeEmpty();
        m.ExtractionJson.Should().BeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not json")]
    public async Task An_answer_without_usable_json_ends_in_Failed(string? data)
    {
        var id = SeedMeeting();
        ScriptHappyPath(data!);
        await RunAllAsync(id);
        Load(id).FailureKind.Should().Be(ProjectMeetingRules.Kinds.EmptyAnswer);
    }

    // ── The 503 fallback ─────────────────────────────────────────────────────

    [Fact]
    public async Task Jobs_not_set_up_on_the_server_read_the_file_with_the_direct_call()
    {
        var id = SeedMeeting(fileName: "minutes.docx");
        _client.StartAnswers.Enqueue(() => Fail<string>(ConverterFailureKind.Unavailable, ConverterOperation.StartExtract, 503));
        _client.ExtractAnswers.Enqueue(() => ConverterResult<ExtractionResult>.Ok(Result(MinutesJson(actions: 1))));

        await RunAllAsync(id);

        var m = Load(id);
        m.Status.Should().Be(ProjectMeetingStatus.ReadyForReview);
        m.Actions.Should().HaveCount(1);
        (_client.StartCalls, _client.ExtractCalls, _client.JobCalls).Should().Be((1, 1, 0));
        _client.FilesSent.Select(f => f.FileName).Should().Equal("minutes.docx", "minutes.docx");
    }

    [Fact]
    public async Task A_direct_call_that_fails_ends_in_Failed_and_is_not_repeated_by_a_rerun()
    {
        var id = SeedMeeting();
        _client.StartAnswers.Enqueue(() => Fail<string>(ConverterFailureKind.Unavailable, ConverterOperation.StartExtract, 503));
        _client.ExtractAnswers.Enqueue(() => Fail<ExtractionResult>(ConverterFailureKind.Unavailable, ConverterOperation.Extract, 503));

        await RunAllAsync(id);
        _db.ChangeTracker.Clear();
        await Job().RunAsync(id, 1);                        // a stray re-run

        var m = Load(id);
        (m.Status, m.FailureKind).Should().Be((ProjectMeetingStatus.Failed, nameof(ConverterFailureKind.Unavailable)));
        (_client.StartCalls, _client.ExtractCalls).Should().Be((1, 1));
    }

    // ── Who is told ──────────────────────────────────────────────────────────

    [Fact]
    public async Task An_inactive_uploader_is_not_notified()
    {
        var id = SeedMeeting(uploader: Gone);
        ScriptHappyPath(MinutesJson());
        await RunAllAsync(id);
        Load(id).Status.Should().Be(ProjectMeetingStatus.ReadyForReview);
        _notifications.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task An_uploader_who_no_longer_sees_a_private_project_is_not_notified()
    {
        var id = SeedMeeting(project: PrivProject, uploader: Other);   // Other has no part in the private workspace
        ScriptHappyPath(MinutesJson());
        await RunAllAsync(id);
        Load(id).Status.Should().Be(ProjectMeetingStatus.ReadyForReview);
        _notifications.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task Owners_written_in_the_minutes_are_never_assigned_or_notified()
    {
        var id = SeedMeeting();
        ScriptHappyPath(MinutesJson(actions: 2).Replace("\"Finance\"", "\"" + Other + "\""));
        await RunAllAsync(id);

        Load(id).Actions.Should().OnlyContain(a => a.AssigneeIdsJson == "[]" && a.ExtractedOwner == Other);
        _notifications.Sent.Select(n => n.UserId).Should().Equal(Uploader);
    }

    // ── Where it runs ────────────────────────────────────────────────────────

    [Fact]
    public async Task The_job_is_refused_inside_a_request()
    {
        var id = SeedMeeting();
        var act = async () => await Job(background: false).RunAsync(id, 1);
        await act.Should().ThrowAsync<InvalidOperationException>();
        _client.StartCalls.Should().Be(0);
    }

    [Fact]
    public async Task A_removed_meeting_is_not_read_further()
    {
        var id = SeedMeeting();
        var tracked = _db.ProjectMeetings.Single(m => m.Id == id);
        tracked.IsDeleted = true;
        _db.SaveChanges();
        _db.ChangeTracker.Clear();

        await RunAllAsync(id);

        _client.StartCalls.Should().Be(0);
        _notifications.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task A_meeting_removed_while_the_answer_arrives_is_not_written_or_announced()
    {
        var id = SeedMeeting();
        _client.StartAnswers.Enqueue(() => ConverterResult<string>.Ok("job-1"));
        _client.JobAnswers.Enqueue(() =>
        {
            using (var other = NewContext())   // someone removes the meeting while the job asks about it
            {
                other.ProjectMeetings.Single(m => m.Id == id).IsDeleted = true;
                other.SaveChanges();
            }
            return ConverterResult<ConverterJob>.Ok(JobState("done", 1, 1));
        });
        _client.ResultAnswers.Enqueue(() => ConverterResult<ExtractionResult>.Ok(Result(MinutesJson())));

        await RunAllAsync(id);

        var m = Load(id);
        m.Status.Should().Be(ProjectMeetingStatus.Processing, "the removal's change stands (concurrency token)");
        m.ReadyAt.Should().BeNull();
        m.ExtractionJson.Should().BeNull();
        _notifications.Sent.Should().BeEmpty();
        // On SQL Server the proposed actions are rolled back with the refused save (one SaveChanges, one
        // transaction); InMemory has no transactions, so here they can only be checked as unseen.
        using var db = NewContext();
        db.ProjectMeetingActions.Count(a => a.MeetingId == id).Should().Be(0);
    }
}
