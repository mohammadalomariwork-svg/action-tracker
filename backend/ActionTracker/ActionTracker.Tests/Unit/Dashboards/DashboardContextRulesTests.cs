using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using FluentAssertions;

namespace ActionTracker.Tests.Unit.Dashboards;

/// <summary>
/// WO-2026-12 F-8 — <see cref="DashboardContextRules"/>: parsing the dashboard context (period, department, type, RAG),
/// the department tabs (the root's children holding a visible project, then "Other" when it holds one), availability,
/// narrowing, the item condition of a portfolio list and the required parameter. Boundaries included.
/// </summary>
public class DashboardContextRulesTests
{
    private static readonly DateTime Today = new(2031, 2, 12, 0, 0, 0, DateTimeKind.Utc);
    private static DateOnly D(int y, int m, int d) => new(y, m, d);

    // ── Period ───────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(null, "2031-01-01", "2031-03-31")]
    [InlineData("", "2031-01-01", "2031-03-31")]
    [InlineData("  ", "2031-01-01", "2031-03-31")]
    [InlineData("thisQuarter", "2031-01-01", "2031-03-31")]
    [InlineData("THISQUARTER", "2031-01-01", "2031-03-31")]
    [InlineData("thisMonth", "2031-02-01", "2031-02-28")]
    [InlineData(" thismonth ", "2031-02-01", "2031-02-28")]
    [InlineData("thisYear", "2031-01-01", "2031-12-31")]
    [InlineData("2031-02-12..2031-02-12", "2031-02-12", "2031-02-12")]
    [InlineData("2030-01-01..2032-12-31", "2030-01-01", "2032-12-31")]
    public void A_period_is_named_or_a_range_of_days(string? value, string from, string to)
    {
        var period = DashboardContextRules.Period(value, Today);
        (period.From, period.To).Should().Be((DateOnly.Parse(from), DateOnly.Parse(to)));
    }

    [Fact]
    public void This_month_ends_on_the_last_day_of_the_month_in_a_leap_year_and_in_december()
    {
        DashboardContextRules.Period("thisMonth", new DateTime(2032, 2, 29)).Should().Be(new PortfolioPeriod(D(2032, 2, 1), D(2032, 2, 29)));
        DashboardContextRules.Period("thisMonth", new DateTime(2031, 12, 31)).Should().Be(new PortfolioPeriod(D(2031, 12, 1), D(2031, 12, 31)));
        DashboardContextRules.Period("thisQuarter", new DateTime(2031, 12, 31)).Should().Be(new PortfolioPeriod(D(2031, 10, 1), D(2031, 12, 31)));
    }

    [Fact]
    public void A_range_may_be_just_under_three_years_long_and_no_longer()
    {
        DashboardContextRules.Period("2031-01-01..2033-12-31", Today).Should().Be(new PortfolioPeriod(D(2031, 1, 1), D(2033, 12, 31)));
        FluentActions.Invoking(() => DashboardContextRules.Period("2031-01-01..2034-01-01", Today))
            .Should().Throw<DashboardContextRequestException>().WithMessage("A period can be at most 3 years long.");
    }

    [Fact]
    public void A_range_cannot_end_before_it_starts()
    {
        FluentActions.Invoking(() => DashboardContextRules.Period("2031-02-13..2031-02-12", Today))
            .Should().Throw<DashboardContextRequestException>().WithMessage("A period cannot end before it starts.");
    }

    [Theory]
    [InlineData("lastWeek")]
    [InlineData("2031-02-12")]
    [InlineData("2031-2-1..2031-02-12")]
    [InlineData("2031-02-30..2031-03-01")]
    [InlineData("2031-02-01..2031-02-12..2031-03-01")]
    [InlineData("2031-02-01 .. 2031-02-12")]
    [InlineData("12/02/2031..13/02/2031")]
    public void Anything_else_is_not_a_period(string value)
    {
        FluentActions.Invoking(() => DashboardContextRules.Period(value, Today))
            .Should().Throw<DashboardContextRequestException>().WithMessage($"\"{value}\" is not a period.*");
        FluentActions.Invoking(() => DashboardContextRules.PeriodValue(value))
            .Should().Throw<DashboardContextRequestException>();
    }

    [Theory]
    [InlineData(null, "thisQuarter")]
    [InlineData("THISMONTH", "thisMonth")]
    [InlineData("thisyear", "thisYear")]
    [InlineData(" 2031-01-01..2031-03-31 ", "2031-01-01..2031-03-31")]
    public void The_period_value_is_written_as_the_address_carries_it(string? value, string expected) =>
        DashboardContextRules.PeriodValue(value).Should().Be(expected);

    // ── Department, type, RAG ────────────────────────────────────────────────

    [Fact]
    public void A_department_is_none_other_or_a_unit_id()
    {
        var id = Guid.NewGuid();
        DashboardContextRules.Department(null).Should().BeNull();
        DashboardContextRules.Department(" ").Should().BeNull();
        DashboardContextRules.Department("other").Should().Be(DepartmentChoice.Other);
        DashboardContextRules.Department("OTHER").Should().Be(DepartmentChoice.Other);
        DashboardContextRules.Department(id.ToString()).Should().Be(new DepartmentChoice(id));
        DashboardContextRules.Department(id.ToString().ToUpperInvariant()).Should().Be(new DepartmentChoice(id));
        FluentActions.Invoking(() => DashboardContextRules.Department("Academic Affairs"))
            .Should().Throw<DashboardContextRequestException>();
        DepartmentChoice.Other.Key.Should().Be("other");
        new DepartmentChoice(id).Key.Should().Be(id.ToString());
    }

    [Fact]
    public void A_type_and_a_rag_take_their_names_in_any_case()
    {
        DashboardContextRules.ProjectTypeOf(null).Should().BeNull();
        DashboardContextRules.ProjectTypeOf("strategic").Should().Be(ProjectType.Strategic);
        DashboardContextRules.ProjectTypeOf("OPERATIONAL").Should().Be(ProjectType.Operational);
        FluentActions.Invoking(() => DashboardContextRules.ProjectTypeOf("1")).Should().Throw<DashboardContextRequestException>();
        FluentActions.Invoking(() => DashboardContextRules.ProjectTypeOf("Both")).Should().Throw<DashboardContextRequestException>();

        DashboardContextRules.RagOf(null).Should().BeNull();
        DashboardContextRules.RagOf("red").Should().Be("Red");
        DashboardContextRules.RagOf(" AMBER ").Should().Be("Amber");
        DashboardContextRules.RagOf("Green").Should().Be("Green");
        FluentActions.Invoking(() => DashboardContextRules.RagOf("Purple")).Should().Throw<DashboardContextRequestException>();
    }

    // ── Tabs and availability ────────────────────────────────────────────────

    private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid(), C = Guid.NewGuid();
    private static readonly (Guid, string)[] Children = [(A, "Academic"), (B, "Business"), (C, "Campus")];

    [Fact]
    public void A_tab_is_a_child_unit_holding_a_project_and_other_comes_last_when_it_holds_one()
    {
        DashboardContextRules.Tabs(Children, "The Office", [B, A, A, null])
            .Should().Equal(new DepartmentTab(A, "Academic"), new DepartmentTab(B, "Business"), new DepartmentTab(null, "The Office"));
    }

    [Fact]
    public void Without_a_project_under_none_of_the_children_there_is_no_other_tab()
    {
        DashboardContextRules.Tabs(Children, "The Office", [C]).Should().Equal(new DepartmentTab(C, "Campus"));
        DashboardContextRules.Tabs(Children, "The Office", []).Should().BeEmpty();
        DashboardContextRules.Tabs(Children, "The Office", [null]).Should().Equal(new DepartmentTab(null, "The Office"));
        DashboardContextRules.Tabs(Children, "The Office", [null]).Single().Key.Should().Be("other");
    }

    [Fact]
    public void A_department_is_available_exactly_when_it_is_a_tab()
    {
        var tabs = DashboardContextRules.Tabs(Children, "The Office", [A]);
        DashboardContextRules.IsAvailable(new DepartmentChoice(A), tabs).Should().BeTrue();
        DashboardContextRules.IsAvailable(new DepartmentChoice(B), tabs).Should().BeFalse();
        DashboardContextRules.IsAvailable(DepartmentChoice.Other, tabs).Should().BeFalse();
        DashboardContextRules.IsAvailable(DepartmentChoice.Other, DashboardContextRules.Tabs(Children, "x", [null])).Should().BeTrue();
    }

    // ── Narrowing ────────────────────────────────────────────────────────────

    [Fact]
    public void A_project_row_matches_every_value_given_and_a_row_without_a_rag_never_matches_a_rag()
    {
        var p = Guid.NewGuid();
        bool M(PortfolioFilter f, Guid? dept = null, ProjectType type = ProjectType.Strategic, string? rag = "Red") =>
            DashboardContextRules.Matches(p, dept, type, rag, f);

        M(PortfolioFilter.None).Should().BeTrue();
        M(PortfolioFilter.None, rag: null).Should().BeTrue();
        M(new(new DepartmentChoice(A), null, null, null), dept: A).Should().BeTrue();
        M(new(new DepartmentChoice(A), null, null, null), dept: B).Should().BeFalse();
        M(new(DepartmentChoice.Other, null, null, null), dept: null).Should().BeTrue();
        M(new(DepartmentChoice.Other, null, null, null), dept: A).Should().BeFalse();
        M(new(null, null, ProjectType.Strategic, null)).Should().BeTrue();
        M(new(null, null, ProjectType.Operational, null)).Should().BeFalse();
        M(new(null, null, null, "Red")).Should().BeTrue();
        M(new(null, null, null, "Amber")).Should().BeFalse();
        M(new(null, null, null, "Red"), rag: null).Should().BeFalse();
        M(new(null, p, null, null)).Should().BeTrue();
        M(new(null, Guid.NewGuid(), null, null)).Should().BeFalse();
        DashboardContextRules.MatchesBeforeProject(A, ProjectType.Strategic, "Red", new(new DepartmentChoice(A), Guid.NewGuid(), null, null))
            .Should().BeTrue("the project is checked by Matches");
    }

    [Fact]
    public void An_item_follows_its_project_and_a_standalone_item_only_its_department_without_project_type_or_rag()
    {
        var kept = Guid.NewGuid();
        var keptSet = new HashSet<Guid> { kept };
        DashboardContextRules.ItemMatches(kept, A, PortfolioFilter.None, keptSet).Should().BeTrue();
        DashboardContextRules.ItemMatches(Guid.NewGuid(), A, PortfolioFilter.None, keptSet).Should().BeFalse();
        DashboardContextRules.ItemMatches(null, A, PortfolioFilter.None, keptSet).Should().BeTrue();
        DashboardContextRules.ItemMatches(null, A, new(new DepartmentChoice(A), null, null, null), keptSet).Should().BeTrue();
        DashboardContextRules.ItemMatches(null, B, new(new DepartmentChoice(A), null, null, null), keptSet).Should().BeFalse();
        DashboardContextRules.ItemMatches(null, null, new(DepartmentChoice.Other, null, null, null), keptSet).Should().BeTrue();
        DashboardContextRules.ItemMatches(null, A, new(null, kept, null, null), keptSet).Should().BeFalse();
        DashboardContextRules.ItemMatches(null, A, new(null, null, ProjectType.Strategic, null), keptSet).Should().BeFalse();
        DashboardContextRules.ItemMatches(null, A, new(null, null, null, "Green"), keptSet).Should().BeFalse();
    }

    [Fact]
    public void The_item_condition_keeps_the_items_of_kept_projects_and_standalone_items_of_kept_workspaces()
    {
        Guid kept = Guid.NewGuid(), dropped = Guid.NewGuid(), wsKept = Guid.NewGuid(), wsDropped = Guid.NewGuid();
        var rule = DashboardContextRules.ItemPredicate([kept], [wsKept]).Compile();

        rule(new ActionItem { ProjectId = kept, WorkspaceId = wsDropped }).Should().BeTrue();
        rule(new ActionItem { ProjectId = dropped, WorkspaceId = wsKept }).Should().BeFalse("an item of a project follows the project");
        rule(new ActionItem { ProjectId = null, WorkspaceId = wsKept }).Should().BeTrue();
        rule(new ActionItem { ProjectId = null, WorkspaceId = wsDropped }).Should().BeFalse();
        DashboardContextRules.ItemPredicate([], []).Compile()(new ActionItem { ProjectId = kept, WorkspaceId = wsKept }).Should().BeFalse();
    }

    // ── Required parameter ───────────────────────────────────────────────────

    [Fact]
    public void A_required_parameter_is_missing_until_one_that_is_available_is_given()
    {
        var a = new DepartmentChoice(A);
        var p = Guid.NewGuid();
        DashboardContextRules.MissingParameter(DashboardParameter.None, null, null, null, null).Should().BeNull();
        DashboardContextRules.MissingParameter(DashboardParameter.None, a, false, p, false).Should().BeNull();

        DashboardContextRules.MissingParameter(DashboardParameter.Department, null, null, p, true).Should().Be(DashboardParameter.Department);
        DashboardContextRules.MissingParameter(DashboardParameter.Department, a, false, null, null).Should().Be(DashboardParameter.Department);
        DashboardContextRules.MissingParameter(DashboardParameter.Department, a, true, null, null).Should().BeNull();

        DashboardContextRules.MissingParameter(DashboardParameter.Project, a, true, null, null).Should().Be(DashboardParameter.Project);
        DashboardContextRules.MissingParameter(DashboardParameter.Project, null, null, p, false).Should().Be(DashboardParameter.Project);
        DashboardContextRules.MissingParameter(DashboardParameter.Project, null, null, p, true).Should().BeNull();

        DashboardContextRules.ChooseMessage(DashboardParameter.Department).Should().Be("Choose a department.");
        DashboardContextRules.ChooseMessage(DashboardParameter.Project).Should().Be("Choose a project.");
    }
}
