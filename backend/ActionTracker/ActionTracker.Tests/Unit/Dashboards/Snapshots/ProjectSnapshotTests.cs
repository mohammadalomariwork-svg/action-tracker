using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Dashboards.Portfolio;
using ActionTracker.Application.Features.Dashboards.Snapshots;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Application.Features.DataSync;
using ActionTracker.Application.Features.DataSync.DTOs;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.DataSync;
using ActionTracker.Infrastructure.Services;
using ActionTracker.Tests.Unit.Dashboards.Portfolio;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace ActionTracker.Tests.Unit.Dashboards.Snapshots;

/// <summary>
/// WO-2026-12 F-7 — the weekly portfolio snapshot on the F-6 fixture (<see cref="PortfolioTestData"/>; clock Wednesday
/// 2031-02-12, so a run writes the week ending Sunday 2031-02-16). What is recorded (every live Active / On Hold project,
/// private workspaces included), that the figures are the F-6 row's, the week rule (a later run of the week replaces its
/// figures, the next week adds rows, nothing else is touched), the job's refusal outside the system context, the run
/// record without counts or raw errors, the seeding defaults (disabled, Gulf Standard Time) — and the read side, which never
/// gives anyone a week of a project they cannot see.
/// </summary>
public class ProjectSnapshotTests : PortfolioTestData
{
    private static readonly DateOnly WeekOfNow = new(2031, 2, 16);
    private static readonly DateOnly PreviousWeek = new(2031, 2, 9);
    private const string Nobody = "u-nobody";

    /// <summary>The 12 live Active / On Hold projects of the fixture (PF-08 Completed, PF-09 Draft, PF-13 deleted are not).</summary>
    private static readonly string[] Recorded =
        ["PF-01", "PF-02", "PF-03", "PF-04", "PF-05", "PF-06", "PF-07", "PF-10", "PF-11", "PF-12", "PF-14", "PF-15"];

    public ProjectSnapshotTests() => User(Nobody);

    private sealed class Background(bool isBackground) : IBackgroundContext
    {
        public bool IsBackground => isBackground;
    }

    private sealed class FailingLock : IProjectSnapshotWriteLock
    {
        public Task<IProjectSnapshotWriteClaim> AcquireAsync(CancellationToken ct = default) =>
            throw new InvalidOperationException("Secret detail of TEST — Vault project");
    }

    private PortfolioSource SourceAt(DateTime at) =>
        new(Db, Access(), Offices(), Calendars(), Options.Create(new PortfolioOptions()), new FixedClock(at));

    private PortfolioSnapshotJobHandler Handler(
        DateTime? at = null, bool background = true, IProjectSnapshotWriteLock? writeLock = null) =>
        new(Db, SourceAt(at ?? Now), writeLock ?? new ProjectSnapshotWriteLock(Db), new Background(background), Access(),
            NullLogger<PortfolioSnapshotJobHandler>.Instance, new FixedClock(at ?? Now));

    private ProjectSnapshotReader Reader(DateTime? at = null) => new(Db, Access(), new FixedClock(at ?? Now));

    /// <summary>Runs the job in the system context (no current user) on a clean tracker.</summary>
    private async Task<DataSyncResult> RunAsync(DateTime? at = null)
    {
        Db.ChangeTracker.Clear();
        var result = await Handler(at).ExecuteAsync(default);
        Db.ChangeTracker.Clear();
        return result;
    }

    /// <summary>Every snapshot row (system context: the query filter hides only rows of deleted projects).</summary>
    private List<ProjectSnapshot> Rows() => Db.ProjectSnapshots.AsNoTracking().ToList();

    private ProjectSnapshot Row(string code, DateOnly week) =>
        Rows().Single(s => s.ProjectId == P(code) && s.SnapshotDate == week);

    private string CodeOf(Guid projectId) => Projects.Single(p => p.Value == projectId).Key;

    private void Change<T>(Guid id, Action<T> change) where T : class
    {
        Db.ChangeTracker.Clear();
        var entity = Db.Set<T>().IgnoreQueryFilters().Single(e => EF.Property<Guid>(e, "Id") == id);
        change(entity);
        Db.SaveChanges();
        Db.ChangeTracker.Clear();
    }

    // ── What is recorded ─────────────────────────────────────────────────────

    [Fact]
    public async Task A_run_records_every_live_active_or_on_hold_project_private_workspaces_included()
    {
        await RunAsync();

        var rows = Rows();
        rows.Select(r => CodeOf(r.ProjectId)).Should().BeEquivalentTo(Recorded);
        rows.Should().OnlyContain(r => r.SnapshotDate == WeekOfNow && r.CreatedAt == Now && r.UpdatedAt == null);
        rows.Select(r => r.ProjectId).Should().OnlyHaveUniqueItems();
        Db.ProjectSnapshots.IgnoreQueryFilters().Should().HaveCount(12, "PF-13 (deleted) was never recorded");
    }

    [Fact]
    public async Task The_figures_are_the_F6_rows_of_the_same_day()
    {
        await RunAsync();
        var portfolio = await ComputeAsync(Exec, pinned: Office);

        var live = portfolio.Projects
            .Where(p => p.Status is (int)ProjectStatus.Active or (int)ProjectStatus.OnHold)
            .ToList();
        live.Select(p => p.Code).Should().BeEquivalentTo(["PF-01", "PF-02", "PF-03", "PF-04", "PF-05", "PF-06", "PF-07", "PF-10", "PF-14"]);

        foreach (var p in live)
        {
            var s = Row(p.Code, WeekOfNow);
            var expected = ExpectedForExec.Single(e => e.Code == p.Code);
            s.Should().BeEquivalentTo(new
            {
                p.PercentComplete, p.PlannedPercent, p.Rag, p.PlannedEndDate, p.VarianceWorkingDays,
                OpenActions = p.ActionsOpen, OverdueActions = p.ActionsOverdue,
                ActiveHighRisks = p.ActiveCritical + p.ActiveHigh, PendingDecisions = p.DecisionsPending,
                p.MilestonesTotal, p.MilestonesDone, p.MilestonesLate,
            }, p.Code);
            // …and the hand-worked figures of the fixture.
            s.Rag.Should().Be(expected.Rag, p.Code);
            s.PercentComplete.Should().Be(expected.PercentComplete, p.Code);
            s.PlannedPercent.Should().Be(expected.PlannedPercent, p.Code);
            s.VarianceWorkingDays.Should().Be(expected.Variance, p.Code);
            s.OpenActions.Should().Be(expected.ActionsOpen, p.Code);
            s.OverdueActions.Should().Be(expected.ActionsOverdue, p.Code);
            s.ActiveHighRisks.Should().Be(expected.ActiveCritical + expected.ActiveHigh, p.Code);
            s.PendingDecisions.Should().Be(expected.DecisionsPending, p.Code);
            s.MilestonesTotal.Should().Be(expected.MilestonesTotal, p.Code);
            s.MilestonesDone.Should().Be(expected.MilestonesDone, p.Code);
            s.MilestonesLate.Should().Be(expected.MilestonesLate, p.Code);
        }
    }

    [Fact]
    public async Task Projects_outside_every_office_and_in_private_workspaces_are_worked_out_by_hand()
    {
        await RunAsync();

        // PF-12 (Vault, private): planned end 01-31 passed → Delayed → Red; baseline end 01-24 → 5 WD behind; planned 100 %;
        // one In Progress milestone past its due day (late); i-12a To Do, due 02-03 (open, overdue); a Critical risk; a pending decision.
        Row("PF-12", WeekOfNow).Should().BeEquivalentTo(new
        {
            Rag = "Red", VarianceWorkingDays = (int?)5, PlannedPercent = (decimal?)100.0m, PercentComplete = 0m,
            PlannedEndDate = new DateTime(2031, 1, 31), MilestonesTotal = 1, MilestonesDone = 0, MilestonesLate = 1,
            OpenActions = 1, OverdueActions = 1, ActiveHighRisks = 1, PendingDecisions = 1,
        });

        // PF-11 (Elsewhere, outside the office): no baseline, planned end 01-30 passed → Delayed → Red by health alone;
        // i-11a To Do, due 03-31 (open, not overdue).
        Row("PF-11", WeekOfNow).Should().BeEquivalentTo(new
        {
            Rag = "Red", VarianceWorkingDays = (int?)null, PlannedPercent = (decimal?)null, PercentComplete = 0m,
            PlannedEndDate = new DateTime(2031, 1, 30), MilestonesTotal = 0, MilestonesDone = 0, MilestonesLate = 0,
            OpenActions = 1, OverdueActions = 0, ActiveHighRisks = 0, PendingDecisions = 0,
        });

        // PF-15 (no org unit): nothing under it, on track → Green.
        Row("PF-15", WeekOfNow).Should().BeEquivalentTo(new
        {
            Rag = "Green", VarianceWorkingDays = (int?)null, PlannedPercent = (decimal?)null, PercentComplete = 0m,
            PlannedEndDate = new DateTime(2031, 6, 30), MilestonesTotal = 0, MilestonesDone = 0, MilestonesLate = 0,
            OpenActions = 0, OverdueActions = 0, ActiveHighRisks = 0, PendingDecisions = 0,
        });

        // PF-06: a High risk and a Critical issue count, the Closed Medium one does not.
        Row("PF-06", WeekOfNow).ActiveHighRisks.Should().Be(2);
    }

    // ── The week rule ────────────────────────────────────────────────────────

    [Fact]
    public async Task A_later_run_in_the_same_week_replaces_its_figures_and_the_next_week_adds_rows()
    {
        await RunAsync();                                        // Wed 02-12 → week 02-16
        Change<ActionItem>(Items["i-01b"], a => a.Status = ActionStatus.Done);
        var friday = new DateTime(2031, 2, 14, 18, 0, 0, DateTimeKind.Utc);
        await RunAsync(friday);                                  // Fri 02-14 → same week

        Rows().Should().HaveCount(12);
        var pf01 = Row("PF-01", WeekOfNow);
        pf01.CreatedAt.Should().Be(Now);
        pf01.UpdatedAt.Should().Be(friday);
        pf01.OpenActions.Should().Be(0);
        pf01.OverdueActions.Should().Be(0);
        pf01.PercentComplete.Should().Be(100.0m);

        // A week later PF-05 is Completed: no longer recorded; its row of the earlier week stays as it was.
        Change<Project>(P("PF-05"), p => p.Status = ProjectStatus.Completed);
        var monday = new DateTime(2031, 2, 17, 6, 0, 0, DateTimeKind.Utc);
        await RunAsync(monday);                                  // Mon 02-17 → week 02-23

        var next = new DateOnly(2031, 2, 23);
        Rows().Where(r => r.SnapshotDate == next).Select(r => CodeOf(r.ProjectId))
            .Should().BeEquivalentTo(Recorded.Where(c => c != "PF-05"));
        Rows().Where(r => r.SnapshotDate == next).Should().OnlyContain(r => r.CreatedAt == monday && r.UpdatedAt == null);
        Rows().Where(r => r.SnapshotDate == WeekOfNow).Should().HaveCount(12)
            .And.OnlyContain(r => r.UpdatedAt == friday);
        Row("PF-05", WeekOfNow).CreatedAt.Should().Be(Now);
    }

    [Theory]
    [InlineData("2031-02-10", "2031-02-16")]   // Monday
    [InlineData("2031-02-12", "2031-02-16")]   // Wednesday
    [InlineData("2031-02-16", "2031-02-16")]   // Sunday ends its own week
    [InlineData("2031-02-17", "2031-02-23")]   // Monday starts the next
    [InlineData("2031-12-29", "2032-01-04")]   // across the year
    public void The_week_ends_on_the_Sunday_of_the_Monday_based_week(string day, string weekEnding)
    {
        SnapshotRules.WeekEnding(DateTime.Parse(day)).Should().Be(DateOnly.Parse(weekEnding));
        SnapshotRules.WeekEnding(DateTime.Parse(day).AddHours(23).AddMinutes(59)).Should().Be(DateOnly.Parse(weekEnding));
        SnapshotRules.PreviousWeekEnding(DateTime.Parse(day)).Should().Be(DateOnly.Parse(weekEnding).AddDays(-7));
    }

    [Fact]
    public void The_small_rules()
    {
        SnapshotRules.IsRecorded(ProjectStatus.Active).Should().BeTrue();
        SnapshotRules.IsRecorded(ProjectStatus.OnHold).Should().BeTrue();
        foreach (var s in new[] { ProjectStatus.Draft, ProjectStatus.PendingApproval, ProjectStatus.Completed, ProjectStatus.Cancelled })
            SnapshotRules.IsRecorded(s).Should().BeFalse(s.ToString());
        var predicate = SnapshotRules.RecordedPredicate().Compile();
        foreach (var s in Enum.GetValues<ProjectStatus>())
            predicate(new Project { Status = s }).Should().Be(SnapshotRules.IsRecorded(s), s.ToString());

        SnapshotRules.IsHighOrAbove(RiskRating.Critical).Should().BeTrue();
        SnapshotRules.IsHighOrAbove(RiskRating.High).Should().BeTrue();
        SnapshotRules.IsHighOrAbove(RiskRating.Medium).Should().BeFalse();
        SnapshotRules.IsHighOrAbove(RiskRating.Low).Should().BeFalse();

        SnapshotRules.HistoryWeeks(null).Should().Be(8);
        SnapshotRules.HistoryWeeks(0).Should().Be(1);
        SnapshotRules.HistoryWeeks(53).Should().Be(52);
        SnapshotRules.HistoryFrom(Now, 8).Should().Be(new DateOnly(2030, 12, 29));
        SnapshotRules.HistoryFrom(Now, 1).Should().Be(WeekOfNow);
    }

    // ── The job: system context only, no counts or raw errors in the run record ─────

    [Fact]
    public async Task The_job_refuses_inside_a_request_and_writes_nothing()
    {
        var act = () => Handler(background: false).ExecuteAsync(default);

        await act.Should().ThrowAsync<PortfolioSnapshotContextException>()
            .WithMessage("The portfolio snapshot runs only as a background job without a signed-in user.");
        Db.ProjectSnapshots.IgnoreQueryFilters().Should().BeEmpty();
    }

    [Fact]
    public async Task The_job_refuses_with_a_signed_in_user_even_outside_a_request()
    {
        foreach (var user in new[] { Exec, Vic, Pm })
        {
            var act = () => As(user, () => Handler().ExecuteAsync(default));
            await act.Should().ThrowAsync<PortfolioSnapshotContextException>(user);
        }
        Db.ProjectSnapshots.IgnoreQueryFilters().Should().BeEmpty();
    }

    [Fact]
    public void Background_means_no_HTTP_request()
    {
        new HttpBackgroundContext(new HttpContextAccessor()).IsBackground.Should().BeTrue();
        new HttpBackgroundContext(new HttpContextAccessor { HttpContext = new DefaultHttpContext() }).IsBackground.Should().BeFalse();
    }

    [Fact]
    public async Task The_result_names_the_week_and_carries_no_counts()
    {
        var result = await RunAsync();

        result.RowsRead.Should().BeNull();
        result.RowsWritten.Should().BeNull();
        result.Message.Should().Be("Recorded the week ending Sunday 16 February 2031.");
    }

    [Fact]
    public async Task A_failure_reaches_the_run_history_only_as_the_generic_message()
    {
        var handler = Handler(writeLock: new FailingLock());
        var job = await SeedJobAsync(handler);

        await Runner(handler).RunAsync(PortfolioSnapshotJobHandler.Key, "u-checker", default);

        var run = Db.DataSyncJobRuns.AsNoTracking().Single(r => r.JobId == job.Id);
        run.Status.Should().Be(DataSyncRunStatus.Failed);
        run.Message.Should().Be(PortfolioSnapshotJobHandler.FailedMessage);
        run.RowsRead.Should().BeNull();
        run.RowsWritten.Should().BeNull();
        Db.DataSyncJobs.AsNoTracking().Single(j => j.Id == job.Id).LastRunMessage.Should().Be(PortfolioSnapshotJobHandler.FailedMessage);
        Db.ProjectSnapshots.IgnoreQueryFilters().Should().BeEmpty();
    }

    [Fact]
    public async Task A_manual_run_through_the_runner_records_the_week_without_counts()
    {
        var handler = Handler();
        var job = await SeedJobAsync(handler);

        await Runner(handler).RunAsync(PortfolioSnapshotJobHandler.Key, "u-checker", default);

        var run = Db.DataSyncJobRuns.AsNoTracking().Single(r => r.JobId == job.Id);
        run.Status.Should().Be(DataSyncRunStatus.Succeeded);
        run.Trigger.Should().Be(DataSyncTrigger.Manual);
        run.RowsRead.Should().BeNull();
        run.RowsWritten.Should().BeNull();
        run.Message.Should().Be("Recorded the week ending Sunday 16 February 2031.");
        Db.DataSyncJobs.AsNoTracking().Single(j => j.Id == job.Id).LastRunRowCount.Should().BeNull();
        Rows().Should().HaveCount(12);
    }

    [Fact]
    public async Task While_disabled_a_scheduled_run_does_nothing()
    {
        var handler = Handler();
        var job = await SeedJobAsync(handler);
        job.IsEnabled.Should().BeFalse();

        await Runner(handler).RunAsync(PortfolioSnapshotJobHandler.Key, null, default);

        Db.DataSyncJobRuns.AsNoTracking().Where(r => r.JobId == job.Id).Should().BeEmpty();
        Db.ProjectSnapshots.IgnoreQueryFilters().Should().BeEmpty();
    }

    [Fact]
    public void The_job_metadata()
    {
        var handler = Handler();
        handler.JobKey.Should().Be("portfolio-snapshot");
        handler.DefaultName.Should().Be("Weekly portfolio snapshot");
        handler.DefaultCron.Should().Be("0 18 * * 5");
        handler.DefaultTimeZoneId.Should().Be("Arabian Standard Time", "the Data Sync page's Gulf Standard Time");
        handler.DefaultEnabled.Should().BeFalse();
        Cronos.CronExpression.Parse(handler.DefaultCron)
            .GetNextOccurrence(new DateTime(2031, 2, 12, 0, 0, 0, DateTimeKind.Utc), TimeZoneInfo.FindSystemTimeZoneById(handler.DefaultTimeZoneId!))
            .Should().Be(new DateTime(2031, 2, 14, 14, 0, 0, DateTimeKind.Utc), "Friday 18:00 in Dubai is 14:00 UTC");
    }

    // ── Seeding ──────────────────────────────────────────────────────────────

    private sealed class PlainHandler : IDataSyncJobHandler
    {
        public string JobKey => "plain-job";
        public string DefaultName => "Plain";
        public string DefaultDescription => "A handler that keeps the defaults.";
        public string DefaultCron => "0 2 * * *";
        public string SourceSummary => "s";
        public string TargetSummary => "t";
        public Task<DataSyncResult> ExecuteAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<DataSyncProbeResultDto> ProbeAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private DataSyncJobRunner Runner(IDataSyncJobHandler handler) =>
        new(Db, [handler], NullLogger<DataSyncJobRunner>.Instance);

    private async Task<DataSyncJob> SeedJobAsync(IDataSyncJobHandler handler)
    {
        await new DataSyncService(Db, Mock.Of<IDataSyncScheduler>(), [handler], NullLogger<DataSyncService>.Instance)
            .EnsureJobsRegisteredAsync();
        Db.ChangeTracker.Clear();
        return Db.DataSyncJobs.AsNoTracking().Single(j => j.JobKey == handler.JobKey);
    }

    [Fact]
    public async Task Seeding_adds_the_snapshot_job_disabled_and_keeps_existing_rows()
    {
        Db.DataSyncJobs.Add(new DataSyncJob
        {
            JobKey = "plain-job", Name = "Edited", Description = "Edited", CronExpression = "0 5 * * 1", IsEnabled = false,
            TimeZoneId = "UTC",
        });
        Db.SaveChanges();
        Db.ChangeTracker.Clear();
        var scheduler = new Mock<IDataSyncScheduler>();
        var service = new DataSyncService(Db, scheduler.Object, [Handler(), new PlainHandler()], NullLogger<DataSyncService>.Instance);

        await service.EnsureJobsRegisteredAsync();
        await service.EnsureJobsRegisteredAsync();   // insert-only: a second start changes nothing

        var jobs = Db.DataSyncJobs.AsNoTracking().ToList();
        jobs.Should().HaveCount(2);
        jobs.Single(j => j.JobKey == "portfolio-snapshot").Should().BeEquivalentTo(new
        {
            Name = "Weekly portfolio snapshot", CronExpression = "0 18 * * 5", TimeZoneId = "Arabian Standard Time", IsEnabled = false,
        });
        jobs.Single(j => j.JobKey == "plain-job").Should().BeEquivalentTo(new
        {
            Name = "Edited", CronExpression = "0 5 * * 1", TimeZoneId = "UTC", IsEnabled = false,
        });
        scheduler.Verify(s => s.AddOrUpdate(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>()), Times.Never);
        scheduler.Verify(s => s.Remove("portfolio-snapshot"), Times.Exactly(2));
    }

    [Fact]
    public async Task A_handler_without_the_new_defaults_is_seeded_enabled_in_UTC_as_before()
    {
        var scheduler = new Mock<IDataSyncScheduler>();
        await new DataSyncService(Db, scheduler.Object, [new PlainHandler()], NullLogger<DataSyncService>.Instance)
            .EnsureJobsRegisteredAsync();

        var job = Db.DataSyncJobs.AsNoTracking().Single();
        job.IsEnabled.Should().BeTrue();
        job.TimeZoneId.Should().BeNull();
        scheduler.Verify(s => s.AddOrUpdate("plain-job", "0 2 * * *", null), Times.Once);
    }

    // ── The probe: counts as the caller sees them ────────────────────────────

    [Fact]
    public async Task The_probe_counts_only_what_the_caller_sees()
    {
        await RunAsync();

        var exec = await As(Exec, () => Handler().ProbeAsync(default));
        exec.HasColumnMapping.Should().BeFalse();
        exec.SourceReachable.Should().BeTrue();
        exec.TargetReachable.Should().BeTrue();
        exec.SourceRowCount.Should().Be(11, "every recorded project but PF-12 (Vault)");
        exec.TargetRowCount.Should().Be(11);
        exec.Note.Should().Contain("Sunday 16 February 2031");

        var vic = await As(Vic, () => Handler().ProbeAsync(default));
        vic.SourceRowCount.Should().Be(1);
        vic.TargetRowCount.Should().Be(1);

        var nobody = await As(Nobody, () => Handler().ProbeAsync(default));
        nobody.SourceRowCount.Should().Be(0);
        nobody.TargetRowCount.Should().Be(0);

        var system = await Handler().ProbeAsync(default);
        system.SourceRowCount.Should().Be(0, "without a signed-in user nothing is counted");
        system.TargetRowCount.Should().Be(0);
    }

    // ── The read side: never a week of a project the caller cannot see ─────────

    /// <summary>Two recorded weeks: the previous one (Wed 02-05) and the current one (Wed 02-12).</summary>
    private async Task TwoWeeksAsync()
    {
        await RunAsync(Now.AddDays(-7));
        await RunAsync();
    }

    [Fact]
    public async Task History_of_a_visible_project()
    {
        await TwoWeeksAsync();

        var history = await As(Exec, () => Reader().GetHistoryAsync(P("PF-01")));

        history.Should().NotBeNull();
        history!.HistoryStartsOn.Should().Be(PreviousWeek);
        history.From.Should().Be(new DateOnly(2030, 12, 29));
        history.To.Should().Be(WeekOfNow);
        history.Weeks.Select(w => w.SnapshotDate).Should().Equal(PreviousWeek, WeekOfNow);
        history.Weeks[1].RecordedAt.Should().Be(Now);
        history.Weeks[1].Rag.Should().Be("Red");

        var one = await As(Exec, () => Reader().GetHistoryAsync(P("PF-01"), weeks: 1));
        one!.Weeks.Select(w => w.SnapshotDate).Should().Equal(WeekOfNow);
        one.HistoryStartsOn.Should().Be(PreviousWeek, "the first recorded week, whatever the window");
    }

    [Fact]
    public async Task History_shows_the_latest_run_of_a_week_and_ends_with_the_current_week()
    {
        await TwoWeeksAsync();
        var later = Now.AddHours(2);
        await RunAsync(later);                 // the same week again
        await RunAsync(Now.AddDays(7));        // a week after "today" (a clock that was ahead)

        var history = await As(Exec, () => Reader().GetHistoryAsync(P("PF-01")));

        history!.Weeks.Select(w => w.SnapshotDate).Should().Equal(PreviousWeek, WeekOfNow);
        history.Weeks[1].RecordedAt.Should().Be(later);
        history.Weeks[0].RecordedAt.Should().Be(Now.AddDays(-7));
    }

    /// <summary>
    /// The table's own query filter is the second wall, as on every table: rows of a private workspace's projects only
    /// for its admins, members and project people, never rows of a deleted project. (Workspace-level visibility of the
    /// other projects is the reader's, above.)
    /// </summary>
    [Fact]
    public async Task The_snapshot_table_itself_hides_rows_of_private_workspaces_from_non_members()
    {
        await RunAsync();
        Task<List<Guid>> Read(string user) => As(user, () => Db.ProjectSnapshots.AsNoTracking().Select(s => s.ProjectId).ToListAsync());

        (await Read(Exec)).Select(CodeOf).Should().BeEquivalentTo(Recorded.Where(c => c != "PF-12"));
        (await Read(Nobody)).Select(CodeOf).Should().BeEquivalentTo(Recorded.Where(c => c != "PF-12"));
        (await Read(Vic)).Select(CodeOf).Should().BeEquivalentTo(Recorded, "a member of the Vault");
        (await Read(Pm)).Select(CodeOf).Should().BeEquivalentTo(Recorded, "PF-12's project manager");
    }

    [Fact]
    public async Task A_viewer_never_receives_a_snapshot_of_a_project_they_cannot_see()
    {
        await TwoWeeksAsync();
        var all = Recorded.Select(P).ToList();

        // Exec: every recorded project but PF-12 (Vault, private — not a member).
        (await As(Exec, () => Reader().GetHistoryAsync(P("PF-12")))).Should().BeNull();
        (await As(Exec, () => Reader().GetPreviousWeekAsync(all))).Keys.Select(CodeOf)
            .Should().BeEquivalentTo(Recorded.Where(c => c != "PF-12"));

        // Vic: only PF-12.
        (await As(Vic, () => Reader().GetHistoryAsync(P("PF-12"))))!.Weeks.Should().HaveCount(2);
        (await As(Vic, () => Reader().GetHistoryAsync(P("PF-01")))).Should().BeNull();
        (await As(Vic, () => Reader().GetPreviousWeekAsync(all))).Keys.Select(CodeOf).Should().Equal("PF-12");

        // Pm leads every project: sees PF-12 through the project role, nothing of the Vault workspace beyond it.
        (await As(Pm, () => Reader().GetPreviousWeekAsync(all))).Keys.Select(CodeOf).Should().BeEquivalentTo(Recorded);

        // Someone with no workspace and no project role: nothing.
        foreach (var id in all)
            (await As(Nobody, () => Reader().GetHistoryAsync(id))).Should().BeNull();
        (await As(Nobody, () => Reader().GetPreviousWeekAsync(all))).Should().BeEmpty();

        // No signed-in user (a background caller): nothing — the reader is not the job's back door.
        Db.ChangeTracker.Clear();
        (await Reader().GetHistoryAsync(P("PF-01"))).Should().BeNull();
        (await Reader().GetPreviousWeekAsync(all)).Should().BeEmpty();
    }

    [Fact]
    public async Task A_deleted_project_has_no_history_and_an_unknown_one_neither()
    {
        await TwoWeeksAsync();
        Change<Project>(P("PF-01"), p => p.IsDeleted = true);

        (await As(Exec, () => Reader().GetHistoryAsync(P("PF-01")))).Should().BeNull();
        (await As(Exec, () => Reader().GetPreviousWeekAsync([P("PF-01"), P("PF-02")]))).Keys.Select(CodeOf).Should().Equal("PF-02");
        (await As(Exec, () => Reader().GetHistoryAsync(Guid.NewGuid()))).Should().BeNull();
        (await As(Exec, () => Reader().GetPreviousWeekAsync([Guid.NewGuid()]))).Should().BeEmpty();
        Rows().Should().NotContain(r => r.ProjectId == P("PF-01"), "the query filter hides a deleted project's rows from everyone");
        Db.ProjectSnapshots.IgnoreQueryFilters().Count(r => r.ProjectId == P("PF-01")).Should().Be(2, "kept, not deleted");
    }

    [Fact]
    public async Task The_previous_week_is_exactly_the_week_before_never_an_older_one()
    {
        await RunAsync(Now.AddDays(-14));   // week 02-02 only: the week of 02-09 was not recorded

        (await As(Exec, () => Reader().GetPreviousWeekAsync([P("PF-01")]))).Should().BeEmpty();

        await RunAsync(Now.AddDays(-7));    // now week 02-09 exists
        var previous = await As(Exec, () => Reader().GetPreviousWeekAsync([P("PF-01")]));
        previous.Should().ContainKey(P("PF-01"));
        previous[P("PF-01")].SnapshotDate.Should().Be(PreviousWeek);
    }

    [Fact]
    public async Task A_widget_link_narrows_the_read()
    {
        await TwoWeeksAsync();
        var all = Recorded.Select(P).ToList();
        var subA = new DashboardNarrowing([SubA], []);

        (await As(Exec, () => Reader().GetPreviousWeekAsync(all, subA))).Keys.Select(CodeOf)
            .Should().BeEquivalentTo(["PF-02", "PF-04", "PF-07"]);
        (await As(Exec, () => Reader().GetHistoryAsync(P("PF-01"), covered: subA))).Should().BeNull();

        // A link never widens: Exec linked to the Vault still sees nothing of it.
        var vault = new DashboardNarrowing([Vault], [P("PF-12")]);
        (await As(Exec, () => Reader().GetPreviousWeekAsync(all, vault))).Should().BeEmpty();
        (await As(Exec, () => Reader().GetHistoryAsync(P("PF-12"), covered: vault))).Should().BeNull();
    }
}
