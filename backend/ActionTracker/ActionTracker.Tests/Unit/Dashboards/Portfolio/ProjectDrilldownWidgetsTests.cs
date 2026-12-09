using System.Text.Json;
using System.Text.Json.Serialization;
using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.ActionItems.Interfaces;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Dashboard.Interfaces;
using ActionTracker.Application.Features.Dashboards.Portfolio;
using ActionTracker.Application.Features.Dashboards.Snapshots;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Application.Features.Workspaces.Interfaces;
using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace ActionTracker.Tests.Unit.Dashboards.Portfolio;

/// <summary>
/// WO-2026-12 W-3 — the seven project drill-down widgets on the F-6 fixture (viewer Exec, office = Office, 12 Feb 2031):
/// which project, its figures as the row set has them, the lists behind them, the settings, the history with and without
/// snapshots, the flags, and a project the viewer cannot see (PF-12 in the private Vault) answered exactly like a made-up id.
/// </summary>
public class ProjectDrilldownWidgetsTests : PortfolioTestData
{
    private const string AdminUser = "u-w3-admin";

    private static readonly string[] Keys =
    [
        "project.header", "project.stats", "project.milestones", "project.progress-history", "project.decisions",
        "project.risks-issues", "project.latest-status",
    ];

    private static readonly JsonSerializerOptions ApiJson = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private static readonly IReadOnlyDictionary<string, IWidgetDataProvider> Providers =
        typeof(IWidgetDataProvider).Assembly.GetTypes()
            .Where(t => t is { IsClass: true, IsAbstract: false } && typeof(IWidgetDataProvider).IsAssignableFrom(t))
            .Select(t => (IWidgetDataProvider)Activator.CreateInstance(t)!)
            .ToDictionary(p => p.Key);

    public ProjectDrilldownWidgetsTests()
    {
        User(AdminUser, AppRoles.Admin);   // sees every workspace but the private Vault; manages every project it sees
        Db.SaveChanges();
        Db.ChangeTracker.Clear();
    }

    private IWidgetSourceFactory Factory() =>
        new WidgetSourceFactory(Db, Mock.Of<IDashboardAnalyticsService>(), Access(), Mock.Of<IWorkspaceService>(),
            Mock.Of<IActionItemService>(), Mock.Of<ITagSchemaState>(), Options.Create(new StaffPerformanceOptions()),
            Source(), new ProjectSnapshotReader(Db, Access(), new FixedClock(Now)));

    private IWidgetSources Sources(Guid? project, PortfolioFilter? filter = null) =>
        Factory().Create(null, null, new PortfolioInput(null, PortfolioOfficeChoice.Fixed(null, Office, [Office]),
            new PortfolioRequest(filter ?? new PortfolioFilter(null, project, null, null), null)));

    private Task<T> Run<T>(string user, string key, Guid? project, string config = "{}", PortfolioFilter? filter = null)
        where T : class =>
        As(user, async () => (T)await Providers[key].GetDataAsync(new WidgetDataContext
        {
            Sources = Sources(project, filter), Settings = new WidgetSettingValues(WidgetCatalog.Find(key)!, config),
        }, default));

    private Task<object> Run(string user, string key, Guid? project, string config = "{}") => Run<object>(user, key, project, config);

    private static string Json(object data) => JsonSerializer.Serialize(data, data.GetType(), ApiJson);

    private void Change(Action change)
    {
        change();
        Db.SaveChanges();
        Db.ChangeTracker.Clear();
    }

    // ── Which project ────────────────────────────────────────────────────────

    [Fact]
    public void Every_key_is_a_portfolio_widget_with_a_provider()
    {
        foreach (var key in Keys)
        {
            Providers.Should().ContainKey(key);
            Providers[key].Should().BeAssignableTo<IPortfolioWidgetProvider>(key);
        }
    }

    [Fact]
    public async Task Without_a_project_each_widget_asks_for_one_and_shows_nothing_of_any()
    {
        foreach (var key in Keys.Where(k => k != "project.decisions"))
        {
            var data = (ProjectWidgetData)await Run(Exec, key, null);
            data.State.Should().Be(PortfolioStates.Ready, key);
            data.ProjectState.Should().Be(ProjectWidgetRules.ChooseProject, key);
            data.ProjectMessage.Should().Be("Choose a project.", key);
            data.Project.Should().BeNull(key);
            Json(data).Should().NotContain("PF-", key);
        }
    }

    [Fact]
    public async Task A_project_the_viewer_cannot_see_or_outside_the_office_is_answered_exactly_like_a_made_up_one()
    {
        var madeUp = Guid.NewGuid();
        foreach (var key in Keys)
        {
            var asMadeUp = Json(await Run(Exec, key, madeUp)).Replace(madeUp.ToString(), "ID");
            foreach (var code in new[] { "PF-12", "PF-11" })   // PF-12: private Vault, Exec not in it; PF-11: Exec sees it, outside the office
            {
                var asked = P(code);
                var json = Json(await Run(Exec, key, asked));
                json.Replace(asked.ToString(), "ID").Should().Be(asMadeUp, $"{key}: {code} is answered like a made-up id");
                json.Should().NotContain(asked.ToString()).And.NotContain(code).And.NotContain("Vault project").And.NotContain("Outside scope");
            }
            var data = (ProjectWidgetData)await Run(Exec, key, madeUp);
            data.ProjectState.Should().Be(ProjectWidgetRules.ProjectUnavailable, key);
            data.ProjectMessage.Should().Be("This project is not available to you.", key);
        }

        // An unavailable project is never a reason to list the office's decisions instead.
        var unavailable = await Run<ProjectDecisionsData>(Exec, "project.decisions", P("PF-12"));
        (unavailable.AcrossPortfolio, unavailable.Total, unavailable.Old, unavailable.Overdue).Should().Be((false, 0, 0, 0));
        unavailable.Decisions.Should().BeEmpty();
    }

    [Fact]
    public async Task A_hidden_projects_decisions_risks_and_history_count_nowhere()
    {
        // The Vault's PF-12 has a pending decision, a critical risk and a snapshot; across the office the decisions list
        // never holds it, and its own answers are the made-up id's (above).
        Change(() => Db.ProjectSnapshots.Add(Snapshot("PF-12", new DateOnly(2031, 2, 9), 10m, 20m, "Red")));
        var across = await Run<ProjectDecisionsData>(Exec, "project.decisions", null);
        across.Decisions.Select(d => d.ProjectCode).Should().OnlyContain(c => c == "PF-14");
        Json(across).Should().NotContain(P("PF-12").ToString()).And.NotContain("PF-12");

        var vic = await Run<ProjectDecisionsData>(Vic, "project.decisions", null);
        vic.State.Should().NotBe(PortfolioStates.Ready, "Vic is in the Vault only, not in the office");
        vic.Decisions.Should().BeEmpty();
    }

    // ── project.header ───────────────────────────────────────────────────────

    [Fact]
    public async Task The_header_shows_what_the_page_card_does_not_and_its_buttons_follow_the_server_flags()
    {
        var objective = Guid.NewGuid();
        Change(() =>
        {
            Db.StrategicObjectives.Add(new StrategicObjective
            {
                Id = objective, ObjectiveCode = "SO-901", Statement = "TEST — Grow research", OrgUnitId = RootUnit, CreatedAt = Now,
            });
            Db.Projects.Single(p => p.Id == P("PF-01")).StrategicObjectiveId = objective;
        });

        var exec = await Run<ProjectHeaderData>(Exec, "project.header", P("PF-01"));
        exec.ProjectState.Should().Be(ProjectWidgetRules.ProjectShown);
        exec.Project!.Code.Should().Be("PF-01");
        exec.Project.Rag.Should().Be("Red");
        exec.Project.DepartmentName.Should().Be("Academic Affairs");
        exec.ObjectiveCode.Should().Be("SO-901");
        exec.ObjectiveName.Should().Be("TEST — Grow research");
        exec.BaselineEndDate.Should().Be(new DateTime(2031, 1, 31));
        exec.VarianceWorkingDays.Should().Be(5);
        exec.LastStatusUpdateAt.Should().Be(new DateTime(2031, 2, 5, 10, 0, 0));
        exec.DaysSinceStatusUpdate.Should().Be(7);
        exec.IsStale.Should().BeFalse();
        exec.StaleDays.Should().BeNull();
        exec.Buttons.Should().Equal("open", "request", "assign");
        exec.CanRequestStatusUpdate.Should().BeFalse("a member who is not a sponsor, viewer or manager of the project");
        exec.CanManageItems.Should().BeFalse("seeing a project gives read access only");

        var admin = await Run<ProjectHeaderData>(AdminUser, "project.header", P("PF-01"));
        admin.CanManageItems.Should().BeTrue("the Admin role manages a project it sees at workspace level, open");
        admin.CanRequestStatusUpdate.Should().BeTrue("a manager of a watched project");

        Change(() => Db.ProjectSponsors.Add(new ProjectSponsor { ProjectId = P("PF-01"), UserId = Exec }));
        Db.ResetProjectRoles();
        (await Run<ProjectHeaderData>(Exec, "project.header", P("PF-01"))).CanRequestStatusUpdate.Should().BeTrue("a sponsor");

        var completed = await Run<ProjectHeaderData>(AdminUser, "project.header", P("PF-08"));
        completed.CanManageItems.Should().BeFalse("a Completed project takes no new items");
        completed.CanRequestStatusUpdate.Should().BeFalse("a Completed project is not watched");
        completed.Project!.Rag.Should().BeNull();

        var stale = await Run<ProjectHeaderData>(Exec, "project.header", P("PF-05"), """{"buttons":["request"]}""");
        stale.IsStale.Should().BeTrue();
        stale.StaleDays.Should().Be(41, "no update yet: from its actual start, 2 January");
        stale.Buttons.Should().Equal("request");
    }

    // ── project.stats ────────────────────────────────────────────────────────

    [Fact]
    public async Task The_figures_are_the_rows_and_actions_done_is_what_is_compared_with_plan()
    {
        var row = (await ComputeAsync(Exec, chosen: Office)).Projects.Single(p => p.Code == "PF-01");
        var d = await Run<ProjectStatsData>(Exec, "project.stats", P("PF-01"));
        d.Tiles.Should().Equal("doneVsPlan", "completion", "lastUpdate", "forecast", "milestones", "actions", "risks");
        d.ActionsDone.Should().Be(50.0m);
        d.PlannedPercent.Should().Be(100.0m);
        d.GapPoints.Should().Be(-50.0m, "AM-11: Actions done − planned %");
        d.Completion.Should().Be(row.TimeCompletion, "Completion is the row's TimeCompletion, a separate figure");
        d.ForecastDate.Should().Be(new DateTime(2031, 2, 7));
        d.ForecastVarianceWorkingDays.Should().Be(5);
        d.ForecastIsActual.Should().BeFalse();
        (d.MilestonesTotal, d.MilestonesDone, d.MilestonesLate, d.MilestonesAtRisk).Should().Be((2, 1, 1, 0));
        (d.ActionsOpen, d.ActionsOverdue).Should().Be((1, 1));
        (d.ActiveRisks, d.ActiveIssues, d.HighRisks).Should().Be((1, 0, 0));
        d.Milestones.Should().HaveCount(d.MilestonesTotal, "the milestone tile lists the milestones it counts");
        d.Milestones.Count(m => m.Forecast is "Overdue" or "Late").Should().Be(d.MilestonesLate);

        var risks = await Run<ProjectStatsData>(Exec, "project.stats", P("PF-06"));
        (risks.ActiveRisks, risks.ActiveIssues, risks.HighRisks).Should().Be((1, 1, 2));
        risks.StaleDays.Should().Be(23);
    }

    [Fact]
    public async Task A_completed_projects_forecast_finish_is_its_actual_end_against_the_baseline()
    {
        var d = await Run<ProjectStatsData>(Exec, "project.stats", P("PF-08"));
        d.ForecastIsActual.Should().BeTrue();
        d.ForecastDate.Should().Be(new DateTime(2031, 1, 22));
        d.ForecastVarianceWorkingDays.Should().Be(3, "AM-8: 3 working days after the baseline end");
        d.ActionsDone.Should().Be(100m);
    }

    // ── project.milestones ───────────────────────────────────────────────────

    [Fact]
    public async Task The_milestones_are_the_ones_counted_with_gates_and_key_only_and_the_phase_as_set()
    {
        Change(() => Db.Milestones.Single(m => m.Id == Milestones["PF04-M1"]).Phase = ProjectPhase.Execution);

        var all = await Run<ProjectMilestoneTableData>(Exec, "project.milestones", P("PF-04"));
        all.Milestones.Select(m => m.Code).Should().Equal("PF04-M1", "PF04-M2", "PF04-M3");   // by planned due; Cancelled M4 out
        all.Milestones.Should().HaveCount(3, "= the row's MilestonesTotal (the General milestone counted, a Cancelled one not)");
        all.Milestones.Select(m => m.ForecastLabel).Should().Equal(
            ExpectedForecasts["PF04-M1"], ExpectedForecasts["PF04-M2"], ExpectedForecasts["PF04-M3"]);
        all.Milestones.Single(m => m.Code == "PF04-M3").IsGeneral.Should().BeTrue();
        all.Milestones.Should().OnlyContain(m => m.PhaseLabel == null, "the phase column is off by default");
        all.ShowPhase.Should().BeFalse();
        all.HasBaseline.Should().BeTrue();

        var keyOnly = await Run<ProjectMilestoneTableData>(Exec, "project.milestones", P("PF-04"), """{"keyOnly":true,"showPhase":true}""");
        keyOnly.Milestones.Select(m => m.Code).Should().Equal("PF04-M1", "PF04-M2");
        keyOnly.Milestones[0].PhaseLabel.Should().Be("Execution");
        keyOnly.Milestones[1].PhaseLabel.Should().BeNull("no phase");
    }

    [Fact]
    public async Task A_milestone_added_after_approval_has_no_variance()
    {
        Change(() => Db.Milestones.Add(new Milestone
        {
            Id = Guid.NewGuid(), MilestoneCode = "PF04-M5", Name = "TEST — added", ProjectId = P("PF-04"),
            Status = MilestoneStatus.NotStarted, PlannedStartDate = new DateTime(2031, 3, 10), PlannedDueDate = new DateTime(2031, 3, 20),
        }));
        var d = await Run<ProjectMilestoneTableData>(Exec, "project.milestones", P("PF-04"));
        var added = d.Milestones.Single(m => m.Code == "PF04-M5");
        added.AddedAfterApproval.Should().BeTrue();
        added.VarianceWorkingDays.Should().BeNull();
        d.Milestones.Where(m => m.Code != "PF04-M5").Should().OnlyContain(m => !m.AddedAfterApproval);
    }

    [Fact]
    public async Task A_project_without_a_baseline_has_no_milestone_added_after_approval()
    {
        Change(() => Db.Milestones.Add(new Milestone
        {
            Id = Guid.NewGuid(), MilestoneCode = "PF05-M1", Name = "TEST — pilot", ProjectId = P("PF-05"),
            Status = MilestoneStatus.NotStarted, PlannedStartDate = new DateTime(2031, 3, 10), PlannedDueDate = new DateTime(2031, 3, 20),
        }));
        var d = await Run<ProjectMilestoneTableData>(Exec, "project.milestones", P("PF-05"));
        d.HasBaseline.Should().BeFalse();
        d.Milestones.Should().ContainSingle().Which.Should().Match<ProjectMilestoneRow>(
            m => m.Code == "PF05-M1" && !m.AddedAfterApproval && m.VarianceWorkingDays == null);
    }

    // ── project.progress-history ─────────────────────────────────────────────

    private ProjectSnapshot Snapshot(string project, DateOnly week, decimal done, decimal? planned, string? rag) => new()
    {
        Id = Guid.NewGuid(), ProjectId = P(project), SnapshotDate = week, PercentComplete = done, PlannedPercent = planned, Rag = rag,
        PlannedEndDate = new DateTime(2031, 2, 7), CreatedAt = Now,
    };

    [Fact]
    public async Task With_an_empty_snapshot_table_the_history_is_the_live_week_and_says_when_it_starts()
    {
        var d = await Run<ProjectProgressHistoryData>(Exec, "project.progress-history", P("PF-04"));
        d.Weeks.Should().Be(8);
        d.To.Should().Be(new DateOnly(2031, 2, 16), "the Sunday ending this week");
        d.From.Should().Be(new DateOnly(2030, 12, 29));
        d.HistoryStartsOn.Should().Be(new DateOnly(2031, 2, 16), "nothing recorded yet: the history starts this week");
        d.Points.Should().HaveCount(8);
        d.Points.Take(7).Should().OnlyContain(p => !p.Recorded && !p.Live && p.ActionsDone == null && p.Rag == null);
        var live = d.Points[^1];
        (live.Live, live.ActionsDone, live.PlannedPercent, live.Rag).Should().Be((true, 66.7m, 36.7m, "Green"));
    }

    [Fact]
    public async Task Recorded_weeks_are_drawn_the_current_week_is_live_and_a_gap_stays_a_gap()
    {
        Change(() => Db.ProjectSnapshots.AddRange(
            Snapshot("PF-01", new DateOnly(2031, 1, 26), 20m, 60m, "Amber"),
            Snapshot("PF-01", new DateOnly(2031, 2, 9), 40m, 90m, "Red"),
            Snapshot("PF-01", new DateOnly(2031, 2, 16), 10m, 10m, "Green")));   // an earlier run this week: replaced by the live figures

        var d = await Run<ProjectProgressHistoryData>(Exec, "project.progress-history", P("PF-01"), """{"weeks":4}""");
        d.Points.Select(p => p.WeekEnding).Should().Equal(
            new DateOnly(2031, 1, 26), new DateOnly(2031, 2, 2), new DateOnly(2031, 2, 9), new DateOnly(2031, 2, 16));
        d.HistoryStartsOn.Should().BeNull("the first recorded week is the window's first");
        (d.Points[0].Recorded, d.Points[0].ActionsDone, d.Points[0].Rag).Should().Be((true, 20m, "Amber"));
        (d.Points[1].Recorded, d.Points[1].ActionsDone).Should().Be((false, null), "a week the job did not record stays missing");
        (d.Points[2].Recorded, d.Points[2].ActionsDone, d.Points[2].PlannedPercent, d.Points[2].Rag).Should().Be((true, 40m, 90m, "Red"));
        (d.Points[3].Live, d.Points[3].Recorded, d.Points[3].ActionsDone, d.Points[3].PlannedPercent, d.Points[3].Rag)
            .Should().Be((true, false, 50.0m, 100.0m, "Red"));

        var eight = await Run<ProjectProgressHistoryData>(Exec, "project.progress-history", P("PF-01"));
        eight.HistoryStartsOn.Should().Be(new DateOnly(2031, 1, 26), "the history reaches back to 26 January only");
    }

    // ── project.decisions ────────────────────────────────────────────────────

    [Fact]
    public async Task Pending_decisions_of_the_project_with_old_and_overdue_marked_and_decide_only_where_allowed()
    {
        var d = await Run<ProjectDecisionsData>(Exec, "project.decisions", P("PF-14"));
        d.AcrossPortfolio.Should().BeFalse();
        d.Decisions.Select(x => x.Code).Should().Equal("DEC-001", "DEC-002");   // oldest first; the decided DEC-003 not listed
        (d.Total, d.Old, d.Overdue).Should().Be((2, 1, 1));
        var first = d.Decisions[0];
        (first.IsOld, first.IsOverdue, first.DaysPending).Should().Be((true, true, 23));
        first.NeededByDate.Should().Be(new DateTime(2031, 2, 5));
        first.OwnerName.Should().Be(Pm + " Test");
        d.Decisions.Should().OnlyContain(x => !x.CanDecide && !x.IsMine, "Exec is neither the owner nor a sponsor");

        Change(() => Db.ProjectSponsors.Add(new ProjectSponsor { ProjectId = P("PF-14"), UserId = Exec }));
        Db.ResetProjectRoles();
        (await Run<ProjectDecisionsData>(Exec, "project.decisions", P("PF-14"))).Decisions.Should().OnlyContain(x => x.CanDecide, "a sponsor decides");
    }

    [Fact]
    public async Task Only_mine_keeps_the_callers_own_and_without_a_project_the_office_is_listed_with_its_projects()
    {
        Change(() => Db.ProjectDecisions.Single(x => x.ProjectId == P("PF-14") && x.DecisionCode == "DEC-002").DecisionOwnerUserId = Exec);

        var mine = await Run<ProjectDecisionsData>(Exec, "project.decisions", P("PF-14"), """{"onlyMine":true}""");
        mine.Decisions.Select(x => x.Code).Should().Equal("DEC-002");
        mine.Decisions.Single().Should().Match<ProjectDecisionRow>(x => x.IsMine && x.CanDecide);
        (mine.Total, mine.OnlyMine).Should().Be((1, true));

        var across = await Run<ProjectDecisionsData>(Exec, "project.decisions", null);
        across.AcrossPortfolio.Should().BeTrue();
        across.ProjectState.Should().Be(ProjectWidgetRules.ChooseProject);
        var rows = (await ComputeAsync(Exec, chosen: Office)).Projects.Where(p => p.Rag is not null).ToList();
        across.Total.Should().Be(rows.Sum(p => p.DecisionsPending), "= portfolio.stats' Decisions pending");
        across.Old.Should().Be(rows.Sum(p => p.DecisionsOld));
        across.Decisions.Should().OnlyContain(x => x.ProjectCode == "PF-14" && x.ProjectName == "TEST — Integration hub");

        // A pending decision of an office project without a RAG (the Draft PF-09) is outside the office list, as it is
        // outside portfolio.stats' Decisions pending.
        Change(() => Db.ProjectDecisions.Add(new ProjectDecision
        {
            Id = Guid.NewGuid(), ProjectId = P("PF-09"), DecisionCode = "DEC-001", Title = "TEST — DEC-001", Status = ProjectDecisionStatus.Pending,
            DecisionOwnerUserId = Pm, RaisedByUserId = Pm, RaisedAt = Now.AddDays(-3),
        }));
        var withDraft = await Run<ProjectDecisionsData>(Exec, "project.decisions", null);
        withDraft.Total.Should().Be(across.Total);
        withDraft.Decisions.Should().NotContain(x => x.ProjectCode == "PF-09");
    }

    // ── project.risks-issues ─────────────────────────────────────────────────

    [Fact]
    public async Task Risks_and_issues_come_from_the_top_risks_source_in_its_order_with_kind_and_mitigation()
    {
        Change(() =>
        {
            foreach (var r in Db.ProjectRisks.Where(r => r.ProjectId == P("PF-06")).ToList())
            {
                r.RiskScore = r.Kind == RiskKind.Issue ? 20 : 12;
                r.MitigationPlan = r.Kind == RiskKind.Issue ? "TEST — escalate" : null;
            }
        });

        var d = await Run<ProjectRisksIssuesData>(Exec, "project.risks-issues", P("PF-06"));
        d.Kinds.Should().Equal("Risk", "Issue");
        (d.Total, d.Risks, d.Issues).Should().Be((2, 1, 1));
        d.Rows.Select(r => r.Kind).Should().Equal("Issue", "Risk");   // score 20, then 12; the closed risk not listed
        d.Rows[0].Mitigation.Should().Be("TEST — escalate");
        d.Rows[1].Mitigation.Should().BeNull();
        d.Rows.Should().OnlyContain(r => r.ProjectCode == "PF-06");

        // The same rows, in the same order, as risks.top-open lists for this project.
        var top = await As(Exec, () => Factory().Create(null, null).ActiveRisksAsync(default));
        d.Rows.Select(r => r.Id).Should().Equal(top.Where(r => r.ProjectId == P("PF-06")).Select(r => r.Id));

        var issues = await Run<ProjectRisksIssuesData>(Exec, "project.risks-issues", P("PF-06"), """{"kinds":["Issue"]}""");
        (issues.Total, issues.Risks, issues.Issues).Should().Be((1, 0, 1));
        issues.Rows.Single().Kind.Should().Be("Issue");
    }

    // ── project.latest-status ────────────────────────────────────────────────

    [Fact]
    public async Task The_latest_status_is_the_last_submitted_update_never_a_draft_with_the_stale_notice_and_the_last_request()
    {
        Change(() => Db.ProjectStatusUpdateRequests.Add(new ProjectStatusUpdateRequest
        {
            Id = Guid.NewGuid(), ProjectId = P("PF-06"), RequestedByUserId = Exec, RequestedAt = Now.AddHours(-2),
        }));

        var d = await Run<ProjectLatestStatusData>(Exec, "project.latest-status", P("PF-06"), """{"lines":2}""");
        d.Lines.Should().Be(2);
        d.HeadlineIssue.Should().Be("Old headline", "the newer draft never shows");
        d.ReportDate.Should().Be(new DateTime(2031, 1, 19));
        d.Done.Should().Be("TEST");
        d.AuthorName.Should().Be(Pm + " Test");
        (d.IsWatched, d.IsStale, d.StaleDays, d.DaysSinceStatusUpdate).Should().Be((true, true, 23, 23));
        d.LastRequestAt.Should().Be(Now.AddHours(-2));
        d.LastRequestedByName.Should().Be(Exec + " Test");

        var none = await Run<ProjectLatestStatusData>(Exec, "project.latest-status", P("PF-14"));
        none.UpdateId.Should().BeNull();
        none.Done.Should().BeNull();
        (none.IsStale, none.StaleDays).Should().Be((false, null), "9 days since its actual start");
        none.Lines.Should().Be(ProjectWidgetRules.LinesDefault);
        none.LastRequestAt.Should().BeNull();

        // The caller's own draft — the only update of PF-14, and one the caller can read — is never the latest.
        Change(() => Db.ProjectStatusUpdates.Add(new ProjectStatusUpdate
        {
            Id = Guid.NewGuid(), ProjectId = P("PF-14"), ReportDate = new DateTime(2031, 2, 11), Done = "TEST — my draft",
            Status = ProjectStatusUpdateStatus.Draft, AuthorUserId = Exec,
        }));
        var withDraft = await Run<ProjectLatestStatusData>(Exec, "project.latest-status", P("PF-14"));
        withDraft.UpdateId.Should().BeNull();
        withDraft.Done.Should().BeNull();

        // A Completed project is not watched: no stale notice.
        var completed = await Run<ProjectLatestStatusData>(Exec, "project.latest-status", P("PF-08"));
        (completed.IsWatched, completed.IsStale, completed.StaleDays).Should().Be((false, false, null));
    }

    // ── The dashboard context ────────────────────────────────────────────────

    [Fact]
    public async Task A_project_outside_the_other_context_values_is_not_shown()
    {
        // PF-01 is in department A: with department B chosen it is not among the rows, so it is unavailable.
        var filter = new PortfolioFilter(new DepartmentChoice(UnitB), P("PF-01"), null, null);
        var d = await Run<ProjectStatsData>(Exec, "project.stats", P("PF-01"), filter: filter);
        d.ProjectState.Should().Be(ProjectWidgetRules.ProjectUnavailable);
        d.Project.Should().BeNull();
        d.MilestonesTotal.Should().Be(0);
    }
}
