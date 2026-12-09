using System.Text.Json;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Dashboards.Portfolio;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;

namespace ActionTracker.Tests.Unit.Dashboards.Portfolio;

/// <summary>
/// WO-2026-12 F-8 — the dashboard context on the portfolio source, against <see cref="PortfolioTestData"/> (viewer
/// <see cref="PortfolioTestData.Exec"/>, office <see cref="PortfolioTestData.Office"/>): the department tabs (the root's
/// children holding a project the viewer sees, then "Other" named after the office workspace when it holds one), each value
/// narrowing the rows, the roll-up, the milestones and the office actions, and a department or project that is unknown,
/// hidden or outside the other values answered exactly alike.
/// </summary>
public class PortfolioContextTests : PortfolioTestData
{
    private Task<PortfolioData> Ctx(PortfolioFilter? filter = null, string user = Exec, PortfolioPeriod? period = null) =>
        As(user, () => Source().ComputeAsync(null, PortfolioOfficeChoice.Fixed(null, Office, [Office]), period, filter, default));

    private static PortfolioFilter Dept(Guid? unit) => new(unit is null ? DepartmentChoice.Other : new DepartmentChoice(unit), null, null, null);
    private static PortfolioFilter OtherDept => new(DepartmentChoice.Other, null, null, null);
    private static PortfolioFilter Proj(Guid id, DepartmentChoice? dept = null) => new(dept, id, null, null);

    private static string Json(PortfolioData data) => JsonSerializer.Serialize(data);

    private static IEnumerable<string> Codes(PortfolioData data) => data.Projects.Select(p => p.Code);

    private void JoinVault()
    {
        Db.WorkspaceMembers.Add(new WorkspaceMember { WorkspaceId = Vault, UserId = Exec, UserName = Exec });
        Db.SaveChanges();
        Db.ChangeTracker.Clear();
        Db.ResetProjectRoles();
    }

    private void Move(string code, Guid workspace, Guid? owner)
    {
        var project = Db.Projects.IgnoreQueryFilters().Single(p => p.Id == P(code));
        project.WorkspaceId = workspace;
        project.OwnerOrgUnitId = owner;
        foreach (var item in Db.ActionItems.IgnoreQueryFilters().Where(a => a.ProjectId == project.Id)) item.WorkspaceId = workspace;
        Db.SaveChanges();
        Db.ChangeTracker.Clear();
    }

    private Guid HiddenProjectInCampusLife()
    {
        var id = Guid.NewGuid();
        Db.Projects.Add(new Project
        {
            Id = id, ProjectCode = "PF-16", Name = "TEST — Hidden campus project", WorkspaceId = Vault, OwnerOrgUnitId = UnitC,
            Status = ProjectStatus.Active, ProjectType = ProjectType.Operational, Priority = ActionPriority.Medium,
            ProjectManagerUserId = Pm, PlannedStartDate = new DateTime(2031, 2, 3), PlannedEndDate = new DateTime(2031, 6, 30),
            CreatedAt = new DateTime(2030, 12, 1),
        });
        Db.SaveChanges();
        Db.ChangeTracker.Clear();
        return id;
    }

    // ── Tabs ─────────────────────────────────────────────────────────────────

    [Fact]
    public async Task The_tabs_are_the_children_holding_a_visible_project_then_other_named_after_the_office()
    {
        var data = await Ctx();

        data.DepartmentTabs.Should().Equal(
            new DepartmentTab(UnitA, "Academic Affairs"), new DepartmentTab(UnitB, "Business Services"), new DepartmentTab(null, OfficeTitle));
        data.DepartmentTabs.Select(t => t.Key).Should().Equal(UnitA.ToString(), UnitB.ToString(), "other");
        (data.DepartmentAvailable, data.ProjectAvailable).Should().Be(((bool?)null, (bool?)null));
    }

    [Fact]
    public async Task Without_a_context_the_row_set_is_exactly_what_F6_computed()
    {
        var withNone = await As(Exec, () => Source().ComputeAsync(null, PortfolioOfficeChoice.Fixed(null, Office, [Office]), null, default));
        var empty = await Ctx(PortfolioFilter.None);

        Codes(withNone).Should().Equal(ExpectedForExec.Select(p => p.Code));
        Json(empty).Should().Be(Json(withNone));
        withNone.Departments.Select(d => DepartmentKey(d.Id)).Should().Equal("A", "B", "C", "Other");
    }

    [Fact]
    public async Task A_department_with_only_a_hidden_project_is_no_tab_and_is_answered_like_an_unknown_one()
    {
        var hidden = HiddenProjectInCampusLife();

        var campus  = await Ctx(Dept(UnitC));
        var unknown = await Ctx(Dept(Guid.NewGuid()));

        campus.DepartmentTabs.Should().NotContain(t => t.Id == UnitC);
        campus.DepartmentAvailable.Should().BeFalse();
        Json(campus).Should().Be(Json(unknown));
        campus.Projects.Should().BeEmpty();
        campus.Milestones.Should().BeEmpty();
        campus.OfficeActions.Should().BeEmpty();
        campus.ProjectOptions.Should().BeEmpty();
        campus.StandaloneWorkspaceIds.Should().BeEmpty();
        unknown.StandaloneWorkspaceIds.Should().BeEmpty();

        // The same department once the viewer may see the project: a tab, and it filters.
        JoinVault();
        var seen = await Ctx(Dept(UnitC));
        seen.DepartmentTabs.Should().Contain(new DepartmentTab(UnitC, "Campus Life"));
        seen.DepartmentAvailable.Should().BeTrue();
        seen.Projects.Select(p => p.Id).Should().Equal(hidden);
    }

    [Fact]
    public async Task The_other_tab_shows_only_while_it_holds_a_project_the_viewer_sees()
    {
        // PF-05 and PF-14 (the "Other" projects) move to the private Vault, still under the root itself.
        Move("PF-05", Vault, RootUnit);
        Move("PF-14", Vault, RootUnit);

        var hidden  = await Ctx(OtherDept);
        var unknown = await Ctx(Dept(Guid.NewGuid()));

        hidden.DepartmentTabs.Should().Equal(new DepartmentTab(UnitA, "Academic Affairs"), new DepartmentTab(UnitB, "Business Services"));
        hidden.DepartmentAvailable.Should().BeFalse();
        Json(hidden).Should().Be(Json(unknown));
        hidden.Projects.Should().BeEmpty();
        hidden.OfficeActions.Should().BeEmpty("the standalone office actions of 'Other' make no tab and are not available either");
        (await Ctx()).OfficeActions.Should().Contain(a => a.DepartmentId == null, "they are still there under All departments");

        JoinVault();
        var seen = await Ctx(OtherDept);
        seen.DepartmentTabs.Last().Should().Be(new DepartmentTab(null, OfficeTitle));
        Codes(seen).Should().BeEquivalentTo("PF-14", "PF-05");
    }

    // ── Department ───────────────────────────────────────────────────────────

    [Fact]
    public async Task A_department_narrows_rows_milestones_office_actions_and_the_roll_up_to_itself()
    {
        var data = await Ctx(Dept(UnitA));

        data.DepartmentAvailable.Should().BeTrue();
        Codes(data).Should().Equal(ExpectedForExec.Where(p => p.Department == "A").Select(p => p.Code));
        data.Milestones.Select(m => m.ProjectId).Distinct().Should().BeSubsetOf(data.Projects.Select(p => p.Id));
        data.Milestones.Should().HaveCount(8);   // PF01-M1/M2, PF02-M1/M2, PF04-M1..M4 (PF-07 has none)
        data.OfficeActions.Select(a => a.Id).Should().BeEquivalentTo(
            ExpectedOfficeActionsForExec.Where(a => a.Department == "A").Select(a => Items[a.Item]));
        var row = data.Departments.Should().ContainSingle().Subject;
        var expected = ExpectedDepartmentsForExec.Single(d => d.Key == "A");
        (row.Id, row.Name, row.ProjectCount, row.UnderWayCount, row.RagRed, row.RagAmber, row.RagGreen, row.MeanPercentComplete,
            row.MeanPlannedPercent, row.MilestonesDueSoon, row.MilestonesOverdue, row.OfficeActionsOpen, row.OfficeActionsOverdue)
            .Should().Be((UnitA, expected.Name, expected.ProjectCount, expected.UnderWay, expected.Red, expected.Amber, expected.Green,
                expected.MeanPercent, expected.MeanPlanned, expected.DueSoon, expected.Overdue, expected.OfficeOpen, expected.OfficeOverdue));
        data.StandaloneWorkspaceIds.Should().Equal(SubA);
        data.ProjectOptions.Select(p => p.Code).Should().Equal("PF-01", "PF-02", "PF-04", "PF-07");
    }

    [Fact]
    public async Task Other_filters_like_any_department()
    {
        var data = await Ctx(OtherDept);

        data.DepartmentAvailable.Should().BeTrue();
        Codes(data).Should().Equal("PF-14", "PF-05");
        data.OfficeActions.Select(a => a.Id).Should().BeEquivalentTo(new[] { Items["i-s1"], Items["i-s6"] });
        var row = data.Departments.Should().ContainSingle().Subject;
        var expected = ExpectedDepartmentsForExec.Single(d => d.Key == "Other");
        (row.Id, row.Name, row.ProjectCount, row.UnderWayCount, row.StrategicCount, row.OperationalCount, row.RagGreen,
            row.OfficeActionsOpen, row.OfficeActionsOverdue)
            .Should().Be(((Guid?)null, OfficeTitle, expected.ProjectCount, expected.UnderWay, expected.Strategic, expected.Operational,
                expected.Green, expected.OfficeOpen, expected.OfficeOverdue));
        data.StandaloneWorkspaceIds.Should().Equal(Office);
    }

    [Fact]
    public async Task Business_services_keeps_its_two_workspaces_for_standalone_items()
    {
        var data = await Ctx(Dept(UnitB));

        Codes(data).Should().Equal(ExpectedForExec.Where(p => p.Department == "B").Select(p => p.Code));
        data.StandaloneWorkspaceIds.Should().BeEquivalentTo(new[] { SubB, Vault }, "the list's own rules decide what of Vault is seen");
        data.OfficeActions.Select(a => a.Id).Should().BeEquivalentTo(
            ExpectedOfficeActionsForExec.Where(a => a.Department == "B").Select(a => Items[a.Item]));
    }

    // ── Project ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task A_project_narrows_to_itself_and_drops_standalone_items()
    {
        var data = await Ctx(Proj(P("PF-01")));

        data.ProjectAvailable.Should().BeTrue();
        Codes(data).Should().Equal("PF-01");
        data.OfficeActions.Select(a => a.Id).Should().Equal(Items["i-01b"]);
        data.Milestones.Should().OnlyContain(m => m.ProjectId == P("PF-01"));
        data.StandaloneWorkspaceIds.Should().BeEmpty();
        data.ProjectOptions.Should().HaveCount(ExpectedForExec.Count, "the picker lists what department, type and RAG leave");
    }

    [Fact]
    public async Task A_hidden_project_is_answered_exactly_like_an_unknown_one()
    {
        var hidden  = await Ctx(Proj(P("PF-12")));
        var deleted = await Ctx(Proj(P("PF-13")));
        var unknown = await Ctx(Proj(Guid.NewGuid()));

        hidden.ProjectAvailable.Should().BeFalse();
        Json(hidden).Should().Be(Json(unknown));
        Json(deleted).Should().Be(Json(unknown));
        hidden.Projects.Should().BeEmpty();
        hidden.OfficeActions.Should().BeEmpty();
        hidden.StandaloneWorkspaceIds.Should().BeEmpty();
        hidden.Milestones.Should().BeEmpty();
        hidden.Departments.Should().BeEmpty("nothing available: no roll-up either, not even rows of zeros");
    }

    [Theory]
    [InlineData("choose")]
    [InlineData("none")]
    [InlineData("unseen")]
    public async Task Without_an_office_a_department_or_project_asked_for_is_not_available(string why)
    {
        var office = why switch
        {
            "choose" => PortfolioOfficeChoice.Fixed(null, null, [Office, Guid.NewGuid()]),
            "none"   => PortfolioOfficeChoice.Fixed(null, null, []),
            _        => PortfolioOfficeChoice.Fixed(Guid.NewGuid(), null, []),   // a pin to a workspace nobody sees
        };
        Task<PortfolioData> Run(PortfolioFilter filter) => As(Exec, () => Source().ComputeAsync(null, office, null, filter, default));

        var asked = await Run(new PortfolioFilter(new DepartmentChoice(UnitA), P("PF-01"), null, null));
        var other = await Run(OtherDept);
        var none  = await Run(PortfolioFilter.None);

        asked.State.Should().NotBe(PortfolioStates.Ready);
        asked.DepartmentAvailable.Should().BeFalse();
        asked.ProjectAvailable.Should().BeFalse();
        other.DepartmentAvailable.Should().BeFalse();
        none.DepartmentAvailable.Should().BeNull("nothing asked for, nothing to flag");
        none.ProjectAvailable.Should().BeNull();
        asked.DepartmentTabs.Should().BeEmpty();
        asked.ProjectOptions.Should().BeEmpty();
        asked.Projects.Should().BeEmpty();
        asked.Departments.Should().BeEmpty();
    }

    [Fact]
    public async Task A_visible_project_outside_the_department_is_not_available_either()
    {
        var outside = await Ctx(Proj(P("PF-03"), new DepartmentChoice(UnitA)));
        var unknown = await Ctx(Proj(Guid.NewGuid(), new DepartmentChoice(UnitA)));

        outside.ProjectAvailable.Should().BeFalse();
        Json(outside).Should().Be(Json(unknown));
        outside.ProjectOptions.Select(p => p.Code).Should().Equal("PF-01", "PF-02", "PF-04", "PF-07");
    }

    // ── Type and RAG ─────────────────────────────────────────────────────────

    [Fact]
    public async Task A_type_keeps_the_projects_of_that_type_and_drops_standalone_items()
    {
        var data = await Ctx(new PortfolioFilter(null, null, ProjectType.Strategic, null));

        Codes(data).Should().Equal("PF-01", "PF-07", "PF-03", "PF-14", "PF-08");
        data.OfficeActions.Select(a => a.Id).Should().Equal(Items["i-01b"]);
        data.StandaloneWorkspaceIds.Should().BeEmpty();
        data.Departments.Sum(d => d.OperationalCount).Should().Be(0);
        data.DepartmentTabs.Should().HaveCount(3, "the tabs are worked out before the filter");
    }

    [Theory]
    [InlineData("Red", new[] { "PF-01", "PF-07" })]
    [InlineData("Amber", new[] { "PF-03", "PF-02", "PF-06" })]
    [InlineData("Green", new[] { "PF-14", "PF-04", "PF-05", "PF-10" })]
    public async Task A_rag_keeps_its_rows_and_never_a_project_without_one(string rag, string[] codes)
    {
        var data = await Ctx(new PortfolioFilter(null, null, null, rag));

        Codes(data).Should().Equal(codes);
        data.ProjectOptions.Select(p => p.Code).Should().BeEquivalentTo(codes);
    }

    [Fact]
    public async Task Department_type_and_rag_together_narrow_to_what_all_of_them_keep()
    {
        var data = await Ctx(new PortfolioFilter(new DepartmentChoice(UnitA), null, ProjectType.Operational, "Green"));

        Codes(data).Should().Equal("PF-04");
        data.Departments.Should().ContainSingle().Which.Id.Should().Be(UnitA);
    }

    // ── Period ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task The_period_reaches_the_in_the_period_figures()
    {
        var month = await Ctx(period: DashboardContextRules.Period("thisMonth", Now));
        var quarter = await Ctx();

        (month.PeriodFrom, month.PeriodTo).Should().Be((new DateOnly(2031, 2, 1), new DateOnly(2031, 2, 28)));
        month.Projects.Single(p => p.Code == "PF-04").MilestonesDueInPeriod.Should().Be(1);
        quarter.Projects.Single(p => p.Code == "PF-04").MilestonesDueInPeriod.Should().Be(2);
    }
}
