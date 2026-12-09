using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Dashboard.Services;
using ActionTracker.Application.Features.Dashboards.Portfolio;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Application.Helpers;
using ActionTracker.Domain.Entities;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace ActionTracker.Tests.Unit.Dashboards.Portfolio;

/// <summary>
/// WO-2026-12 F-6 — the portfolio source against <see cref="PortfolioTestData"/>: the row set, the department roll-up, the
/// milestones and the office actions equal the hand-worked figures; a project the viewer cannot see (private, deleted)
/// contributes to no number; the office choice (R1) and its states; workspace thresholds and calendars decide.
/// </summary>
public class PortfolioSourceTests : PortfolioTestData
{
    private PortfolioTestData.ExpectedProject Actual(PortfolioProjectRow r) => new()
    {
        Code = r.Code, Department = DepartmentKey(r.DepartmentId), Rag = r.Rag, Health = r.Health, RagHealth = r.RagHealth,
        Amber = r.AmberFromWorkingDays, Red = r.RedAboveWorkingDays, WorkspaceThresholds = r.UsesWorkspaceThresholds,
        Variance = r.VarianceWorkingDays, FinishVariance = r.FinishVarianceWorkingDays,
        PercentComplete = r.PercentComplete, PlannedPercent = r.PlannedPercent,
        NextMilestone = r.NextMilestone?.Code, NextForecast = r.NextMilestone?.ForecastLabel,
        MilestonesTotal = r.MilestonesTotal, MilestonesDone = r.MilestonesDone, MilestonesLate = r.MilestonesLate,
        MilestonesAtRisk = r.MilestonesAtRisk, MilestonesDueSoon = r.MilestonesDueSoon, MilestonesDueInPeriod = r.MilestonesDueInPeriod,
        MilestonesOnTimeInPeriod = r.MilestonesOnTimeInPeriod, Gates = r.Gates, KeyMilestones = r.KeyMilestones,
        ActionsOpen = r.ActionsOpen, ActionsOverdue = r.ActionsOverdue,
        OfficeActionsOpen = r.OfficeActionsOpen, OfficeActionsOverdue = r.OfficeActionsOverdue,
        ActiveRisks = r.ActiveRisks, ActiveIssues = r.ActiveIssues, ActiveCritical = r.ActiveCritical, ActiveHigh = r.ActiveHigh,
        ActiveMedium = r.ActiveMedium, ActiveLow = r.ActiveLow,
        DecisionsPending = r.DecisionsPending, DecisionsOld = r.DecisionsOld, DecisionsOverdue = r.DecisionsOverdue,
        OldestPendingDecisionDays = r.OldestPendingDecisionDays,
        DaysSinceStatusUpdate = r.DaysSinceStatusUpdate, IsStale = r.IsStale,
        HeadlineIssue = r.HeadlineIssue, AskOfSponsor = r.AskOfSponsor,
    };

    private Task<PortfolioData> ExecOnOffice(DashboardNarrowing? covered = null, PortfolioOptions? options = null) =>
        ComputeAsync(Exec, pinned: Office, covered: covered, options: options);

    // ── The row set ──────────────────────────────────────────────────────────

    [Fact]
    public async Task The_row_set_equals_the_hand_worked_figures_in_the_sources_order()
    {
        var data = await ExecOnOffice();

        data.State.Should().Be(PortfolioStates.Ready);
        data.Message.Should().BeNull();
        data.Projects.Select(Actual).Should().BeEquivalentTo(ExpectedForExec,
            o => o.WithStrictOrdering().ComparingByMembers<ExpectedProject>());
    }

    [Fact]
    public async Task The_frame_says_the_office_the_day_the_period_and_the_system_thresholds()
    {
        var data = await ExecOnOffice();

        data.Office.Should().BeEquivalentTo(new PortfolioOfficeDto
        {
            WorkspaceId = Office, Title = OfficeTitle, IsPinned = true, OrgUnitId = RootUnit, OrgUnitName = "TEST — Office of the VP (unit)",
        });
        data.AsOf.Should().Be(Today);
        data.ComputedAt.Should().Be(Now);
        (data.PeriodFrom, data.PeriodTo).Should().Be((Quarter.From, Quarter.To));
        (data.SystemAmberFromWorkingDays, data.SystemRedAboveWorkingDays).Should().Be((1, 10));
    }

    [Fact]
    public async Task Each_row_carries_its_identity_type_classification_pm_and_dates()
    {
        var row = (await ExecOnOffice()).Projects.Single(p => p.Code == "PF-08");

        row.Id.Should().Be(P("PF-08"));
        row.Name.Should().Be("TEST — Closed system");
        row.WorkspaceId.Should().Be(Office);
        row.WorkspaceTitle.Should().Be(OfficeTitle);
        (row.ProjectType, row.TypeLabel).Should().Be((2, "Strategic"));
        (row.Status, row.StatusLabel).Should().Be((4, "Completed"));
        row.DepartmentName.Should().Be("Business Services");
        row.OwnerOrgUnitId.Should().Be(UnitB);
        (row.ProjectManagerUserId, row.ProjectManagerName).Should().Be((Pm, Pm + " Test"));
        row.HasBaseline.Should().BeTrue();
        row.BaselineEndDate.Should().Be(new DateTime(2031, 1, 17));
        row.ActualEndDate.Should().Be(new DateTime(2031, 1, 22));
        row.Trend.Should().Be(PortfolioRules.TrendNone);
        row.InternalClassificationId.Should().BeNull();
    }

    [Fact]
    public async Task Only_a_live_classification_of_the_projects_own_workspace_is_shown()
    {
        var data = await ExecOnOffice();

        var gate = data.Projects.Single(p => p.Code == "PF-04");
        (gate.InternalClassificationId, gate.InternalClassificationName).Should().Be((TeachingClassification, "TEST — Teaching"));
        var other = data.Projects.Single(p => p.Code == "PF-06");
        (other.InternalClassificationId, other.InternalClassificationName).Should().Be(((Guid?)null, (string?)null));
    }

    [Fact]
    public async Task The_department_roll_up_equals_the_hand_worked_figures()
    {
        var data = await ExecOnOffice();

        data.Departments.Select(d => new ExpectedDepartment(
                DepartmentKey(d.Id), d.Name, d.HeadName, d.ProjectCount, d.UnderWayCount, d.StrategicCount, d.OperationalCount,
                d.RagRed, d.RagAmber, d.RagGreen, d.MeanPercentComplete, d.MeanPlannedPercent, d.MilestonesDueSoon,
                d.MilestonesOverdue, d.OfficeActionsOpen, d.OfficeActionsOverdue))
            .Should().Equal(ExpectedDepartmentsForExec);
        data.Departments.Should().OnlyContain(d => d.Trend == PortfolioRules.TrendNone);
        data.Departments.Last().HeadUserId.Should().Be(HeadRoot);
    }

    [Fact]
    public async Task The_milestones_carry_their_forecast_and_follow_the_row_order()
    {
        var data = await ExecOnOffice();

        var codes = Milestones.ToDictionary(m => m.Value, m => m.Key);
        data.Milestones.ToDictionary(m => codes[m.Id], m => m.ForecastLabel).Should().Equal(ExpectedForecasts);
        data.Milestones.Select(m => codes[m.Id]).Should().Equal(
            "PF01-M1", "PF01-M2", "PF02-M1", "PF02-M2", "PF14-M1", "PF04-M1", "PF04-M4", "PF04-M2", "PF04-M3");
        data.Milestones.Single(m => codes[m.Id] == "PF04-M3").IsGeneral.Should().BeTrue();
        data.Milestones.Single(m => codes[m.Id] == "PF02-M1").VarianceWorkingDays.Should().Be(10);
    }

    [Fact]
    public async Task The_office_actions_are_those_of_VP_holders_and_listed_office_staff_who_are_office_members()
    {
        var data = await ExecOnOffice();

        var names = Items.ToDictionary(i => i.Value, i => i.Key);
        data.OfficeActions.Select(a => (names[a.Id], DepartmentKey(a.DepartmentId), a.IsOpen, a.IsOverdue))
            .Should().BeEquivalentTo(ExpectedOfficeActionsForExec);
        data.OfficeActions.Single(a => a.Id == Items["i-s1"]).CreatedByUserId.Should().Be(Staff);
    }

    [Fact]
    public async Task The_office_staff_list_is_what_makes_a_non_VP_member_an_office_creator()
    {
        Db.WorkspaceOfficeStaff.RemoveRange(Db.WorkspaceOfficeStaff.Where(s => s.UserId == Staff));
        Db.SaveChanges();

        var data = await ExecOnOffice();

        data.OfficeActions.Select(a => a.Id).Should().NotContain([Items["i-04c"], Items["i-s1"]]);
        data.Projects.Single(p => p.Code == "PF-04").OfficeActionsOpen.Should().Be(0);
        data.Departments.Single(d => d.Id is null).OfficeActionsOverdue.Should().Be(0);
    }

    [Fact]
    public async Task A_place_on_another_workspace_s_office_staff_list_does_not_make_an_office_member_a_creator()
    {
        // Staff stays a member of Office but is listed for SubA only: each workspace's list counts for that office alone.
        var row = Db.WorkspaceOfficeStaff.Single(s => s.UserId == Staff);
        Db.WorkspaceOfficeStaff.Remove(row);
        Db.WorkspaceOfficeStaff.Add(new WorkspaceOfficeStaff { WorkspaceId = SubA, UserId = Staff, AddedAt = Now.AddDays(-1) });
        Db.SaveChanges();

        var data = await ExecOnOffice();

        data.OfficeActions.Select(a => a.Id).Should().NotContain([Items["i-04c"], Items["i-s1"]]);
        data.Projects.Single(p => p.Code == "PF-04").OfficeActionsOpen.Should().Be(0);
    }

    // ── What the viewer cannot see counts nowhere ────────────────────────────

    [Fact]
    public async Task A_private_project_the_viewer_cannot_see_and_a_deleted_project_contribute_to_no_number()
    {
        var data = await ExecOnOffice();

        var hidden = new[] { P("PF-12"), P("PF-13") };
        data.Projects.Select(p => p.Id).Should().NotContain(hidden);
        data.Milestones.Select(m => m.ProjectId).Should().NotContain(hidden);
        data.OfficeActions.Select(a => a.Id).Should().NotContain([Items["i-12a"], Items["i-13a"]]);
        // Their risks (the deleted project's is itself live) and decisions are nowhere in the totals.
        data.Projects.Sum(p => p.ActiveRisks + p.ActiveIssues).Should().Be(3);
        data.Projects.Sum(p => p.ActiveCritical).Should().Be(1);
        data.Projects.Sum(p => p.DecisionsPending).Should().Be(2);
        data.Departments.Single(d => d.Id == UnitB).ProjectCount.Should().Be(5);
    }

    [Fact]
    public async Task The_private_project_counts_for_a_member_of_its_workspace_who_sees_the_office()
    {
        Db.Workspaces.Single(w => w.Id == Office).Members.Add(new WorkspaceMember { WorkspaceId = Office, UserId = Vic, UserName = Vic });
        Db.SaveChanges();
        Db.ChangeTracker.Clear();

        var data = await ComputeAsync(Vic, pinned: Office);

        data.Projects.Select(p => p.Code).Should().Contain("PF-12").And.NotContain("PF-13");
        var vault = data.Projects.Single(p => p.Code == "PF-12");
        (vault.Rag, vault.DepartmentId, vault.ActiveCritical, vault.DecisionsPending).Should().Be(("Red", UnitB, 1, 1));
    }

    [Fact]
    public async Task A_VP_who_is_a_member_of_one_sub_workspace_sees_only_its_projects_and_the_offices()
    {
        var data = await ComputeAsync(Vp, pinned: Office);

        data.Projects.Select(p => p.Code).Should().Equal(ExpectedCodesForVp);
        data.Departments.Single(d => d.Id == UnitB).ProjectCount.Should().Be(1);   // PF-08 (owner B, in the office workspace)
        var names = Items.ToDictionary(i => i.Value, i => i.Key);
        data.OfficeActions.Select(a => names[a.Id]).Should().BeEquivalentTo("i-01b", "i-04b", "i-04c", "i-s1", "i-s6");
    }

    [Fact]
    public async Task A_dashboard_link_only_narrows_the_row_set()
    {
        var data = await ExecOnOffice(covered: new DashboardNarrowing([SubA], []));

        data.Projects.Select(p => p.Code).Should().Equal("PF-07", "PF-02", "PF-04");
        data.OfficeActions.Select(a => a.WorkspaceId).Should().OnlyContain(w => w == SubA);
    }

    // ── Thresholds and calendars are the project's own workspace's ───────────

    [Fact]
    public async Task Without_workspace_thresholds_the_system_thresholds_colour_the_project()
    {
        var subA = Db.Workspaces.Single(w => w.Id == SubA);
        subA.HealthAmberFromWorkingDays = null;
        subA.HealthRedAboveWorkingDays = null;
        Db.SaveChanges();
        Db.ChangeTracker.Clear();

        var row = (await ExecOnOffice()).Projects.Single(p => p.Code == "PF-02");

        (row.Rag, row.AmberFromWorkingDays, row.RedAboveWorkingDays, row.UsesWorkspaceThresholds).Should().Be(("Red", 1, 10, false));
        row.NextMilestone!.ForecastLabel.Should().Be("At risk +10");   // 10 is not above the system red threshold
    }

    [Fact]
    public async Task The_system_thresholds_come_from_the_options()
    {
        var data = await ExecOnOffice(options: new PortfolioOptions { AmberFromWorkingDays = 6, RedAboveWorkingDays = 8 });

        (data.SystemAmberFromWorkingDays, data.SystemRedAboveWorkingDays).Should().Be((6, 8));
        data.Projects.Single(p => p.Code == "PF-01").Rag.Should().Be("Red");          // Delayed decides
        data.Projects.Single(p => p.Code == "PF-08").AmberFromWorkingDays.Should().Be(6);
    }

    [Fact]
    public async Task The_variance_is_counted_on_the_workspace_calendar()
    {
        Db.Workspaces.Single(w => w.Id == SubB).WorkCalendarId = null;   // the standard calendar: no holiday on 03-19
        Db.SaveChanges();
        Db.ChangeTracker.Clear();

        var row = (await ExecOnOffice()).Projects.Single(p => p.Code == "PF-03");

        (row.VarianceWorkingDays, row.Rag).Should().Be((6, "Red"));
    }

    [Fact]
    public async Task The_period_can_be_given()
    {
        var data = await ComputeAsync(Exec, pinned: Office,
            period: new PortfolioPeriod(new DateOnly(2031, 3, 1), new DateOnly(2031, 3, 31)));

        (data.PeriodFrom, data.PeriodTo).Should().Be((new DateOnly(2031, 3, 1), new DateOnly(2031, 3, 31)));
        data.Projects.Single(p => p.Code == "PF-04").MilestonesDueInPeriod.Should().Be(1);   // Gate 2 (03-07) only
        data.Projects.Single(p => p.Code == "PF-04").MilestonesOnTimeInPeriod.Should().Be(0);
    }

    // ── Parity with the Projects dashboard ──────────────────────────────────

    private sealed class PinnedAnalytics(
        ActionTracker.Infrastructure.Data.AppDbContext db, ActionTracker.Application.Common.Interfaces.ICurrentUserService user,
        IWorkspaceAccessResolver access, ActionTracker.Application.Features.Calendars.Interfaces.IWorkCalendarService calendars)
        : DashboardAnalyticsService(db, user, access, Mock.Of<IStrategicScopeService>(), calendars, NullLogger<DashboardAnalyticsService>.Instance)
    {
        protected override DateTime UtcNow => Now;
    }

    [Fact]
    public async Task Health_and_percent_complete_equal_the_Projects_dashboards_rows()
    {
        var data = await ExecOnOffice();
        var dashboard = await As(Exec, () => new PinnedAnalytics(Db, CurrentUser, Access(), Calendars()).GetProjectsAsync(null, default));

        var rows = dashboard.Projects.ToDictionary(p => p.Id);
        data.Projects.Should().OnlyContain(p => rows.ContainsKey(p.Id));
        // WO-2026-15 PC-1: Completion too — the same rule and the same workspace calendar on both sides.
        data.Projects.Select(p => (p.Code, p.Health, p.PercentComplete, p.TimeCompletion, p.ActionsOverdue, p.ProjectManagerName))
            .Should().Equal(data.Projects.Select(p =>
                (p.Code, rows[p.Id].Health, rows[p.Id].Progress, rows[p.Id].TimeCompletion, rows[p.Id].ActionsOverdue,
                 rows[p.Id].ProjectManagerName)));
    }

    // ── The office (R1) and the states ───────────────────────────────────────

    [Fact]
    public async Task Several_workspaces_offered_and_none_chosen_asks_for_a_choice()
    {
        var data = await ComputeAsync(Exec, offered: [Office, SubA]);

        (data.State, data.Message).Should().Be((PortfolioStates.ChooseWorkspace, PortfolioStates.ChooseWorkspaceMessage));
        data.Projects.Should().BeEmpty();
        data.Departments.Should().BeEmpty();
        data.Office.Should().BeNull();
    }

    [Fact]
    public async Task No_workspace_offered_or_pinned_says_so()
    {
        var data = await ComputeAsync(Exec);

        (data.State, data.Message).Should().Be((PortfolioStates.NoWorkspace, PortfolioStates.NoWorkspaceMessage));
    }

    [Fact]
    public async Task The_only_workspace_offered_is_the_office()
    {
        var data = await ComputeAsync(Exec, offered: [Office]);

        data.State.Should().Be(PortfolioStates.Ready);
        (data.Office!.WorkspaceId, data.Office.IsPinned).Should().Be((Office, false));
        data.Projects.Should().HaveCount(ExpectedForExec.Count);
    }

    [Fact]
    public async Task The_chosen_workspace_is_the_office_and_a_pin_wins_over_it()
    {
        var chosen = await ComputeAsync(Exec, chosen: SubA, offered: [Office, SubA]);
        var pinned = await ComputeAsync(Exec, pinned: Office, chosen: SubA, offered: [Office, SubA]);

        (chosen.Office!.WorkspaceId, chosen.Office.IsPinned).Should().Be((SubA, false));
        chosen.Office.OrgUnitId.Should().Be(UnitA1);
        chosen.Projects.Select(p => p.Code).Should().Equal("PF-07", "PF-02", "PF-04");   // SubA's own subtree
        // Section A1 has no children: everything is "Other", named after the chosen workspace.
        chosen.Departments.Select(d => (d.Id, d.Name, d.ProjectCount)).Should().Equal(((Guid?)null, "TEST — Academic Affairs", 3));
        (pinned.Office!.WorkspaceId, pinned.Office.IsPinned).Should().Be((Office, true));
    }

    [Fact]
    public async Task An_office_the_viewer_cannot_see_is_answered_like_one_that_does_not_exist()
    {
        var unseen  = await ComputeAsync(Vic, pinned: Office);
        var missing = await ComputeAsync(Exec, pinned: Guid.NewGuid());

        foreach (var data in new[] { unseen, missing })
        {
            (data.State, data.Message).Should().Be((PortfolioStates.WorkspaceUnavailable, PortfolioStates.WorkspaceUnavailableMessage));
            data.Office.Should().BeNull();
            data.Projects.Should().BeEmpty();
        }
    }

    [Fact]
    public async Task A_workspace_without_an_org_unit_shows_its_own_projects_ungrouped()
    {
        var data = await ComputeAsync(Exec, pinned: NoUnit);

        data.State.Should().Be(PortfolioStates.Ready);
        data.Message.Should().Be(PortfolioStates.NoOrgUnitMessage);
        data.Office!.HasOrgUnit.Should().BeFalse();
        data.Projects.Select(p => p.Code).Should().Equal("PF-15");
        data.Projects.Single().DepartmentId.Should().BeNull();
        data.Departments.Should().BeEmpty();
    }

    [Fact]
    public async Task The_office_is_decided_once_per_choice()
    {
        var pinnedReads = 0;
        var offeredReads = 0;
        var choice = new PortfolioOfficeChoice(
            _ => { pinnedReads++; return Task.FromResult<Guid?>(null); }, null,
            _ => { offeredReads++; return Task.FromResult<IReadOnlyList<Guid>>([Office]); });

        var first  = await choice.DecideAsync(default);
        var second = await choice.DecideAsync(default);

        second.Should().BeSameAs(first);
        (pinnedReads, offeredReads).Should().Be((1, 1));
    }

    [Fact]
    public async Task A_pin_never_reads_the_offered_workspaces()
    {
        var offeredReads = 0;
        var choice = new PortfolioOfficeChoice(_ => Task.FromResult<Guid?>(Office), SubA,
            _ => { offeredReads++; return Task.FromResult<IReadOnlyList<Guid>>([]); });

        (await choice.DecideAsync(default)).Should().Be(new PortfolioOfficeDecision(PortfolioStates.Ready, Office, IsPinned: true));
        offeredReads.Should().Be(0);
    }

    /// <summary>
    /// WO-2026-12 W-1 (DB-1's rule): a chosen workspace is the office only when the selector offers it — one outside the
    /// dashboard's links (or hidden, or made up) is unavailable, and answered alike.
    /// </summary>
    [Fact]
    public async Task A_choice_is_the_office_only_when_the_selector_offers_it()
    {
        PortfolioOfficeChoice Choice(Guid chosen, params Guid[] offered) =>
            new(_ => Task.FromResult<Guid?>(null), chosen, _ => Task.FromResult<IReadOnlyList<Guid>>(offered));

        (await Choice(SubA, Office, SubA).DecideAsync(default)).Should().Be(new PortfolioOfficeDecision(PortfolioStates.Ready, SubA, false));
        (await Choice(SubA, Office).DecideAsync(default)).Should().Be(new PortfolioOfficeDecision(PortfolioStates.WorkspaceUnavailable, null, false));
        (await Choice(SubA).DecideAsync(default)).State.Should().Be(PortfolioStates.WorkspaceUnavailable);

        var notOffered = await ComputeAsync(Exec, chosen: SubA, offered: [Office]);
        var madeUp     = await ComputeAsync(Exec, chosen: Guid.NewGuid(), offered: [Office]);
        System.Text.Json.JsonSerializer.Serialize(notOffered)
            .Should().Be(System.Text.Json.JsonSerializer.Serialize(madeUp), "the clock is fixed");
        notOffered.State.Should().Be(PortfolioStates.WorkspaceUnavailable);
        notOffered.Office.Should().BeNull();
    }
}
