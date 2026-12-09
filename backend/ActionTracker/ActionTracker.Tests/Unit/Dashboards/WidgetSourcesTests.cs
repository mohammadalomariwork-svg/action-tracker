using ActionTracker.Application.Features.ActionItems.Interfaces;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Dashboard.Services;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Application.Features.Workspaces.Interfaces;
using ActionTracker.Application.Helpers;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Tests.Unit.Tags;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace ActionTracker.Tests.Unit.Dashboards;

/// <summary>
/// WO-2026-11 D-2 — the sources of the new widgets (active risks, behind baseline, action
/// items by tag, projects by internal classification), against hand-counted expectations, on
/// the real access resolver: the same scope as the project and action figures, a dashboard
/// link only narrows, and a private workspace the caller does not see contributes nothing.
/// <para>
/// World: public workspaces Alpha (member ann) and Beta (nobody); private Vault (member vic)
/// whose project has erin as viewer. Admin is privileged but no member of Vault.
/// </para>
/// </summary>
public class WidgetSourcesTests : DashboardTestBase
{
    private static readonly DateTime Today = DateTime.UtcNow.Date;
    private readonly Guid _alpha, _beta, _vault, _alphaProject, _betaProject, _vaultProject;

    public WidgetSourcesTests()
    {
        User("u-admin", "Admin");
        User("u-ann", "Team Member");
        User("u-vic", "Team Member");
        User("u-erin", "Team Member");
        _alpha = Workspace("Alpha", members: ["u-ann"]);
        _beta  = Workspace("Beta");
        _vault = Workspace("Vault", isPrivate: true, members: ["u-vic"]);
        _alphaProject = Project(_alpha, "u-ann");
        _betaProject  = Project(_beta, "u-admin");
        _vaultProject = Project(_vault, "u-vic", ("u-erin", ProjectMemberRole.Viewer));
    }

    private DashboardAnalyticsService Analytics() =>
        new(Db, CurrentUser, Access(), Mock.Of<ActionTracker.Application.Helpers.IStrategicScopeService>(),
            Mock.Of<ActionTracker.Application.Features.Calendars.Interfaces.IWorkCalendarService>(),
            NullLogger<DashboardAnalyticsService>.Instance);

    private IWidgetSources Sources(DashboardNarrowing? narrowing = null, bool tagsAvailable = true) =>
        new WidgetSourceFactory(Db, Analytics(), Access(), Mock.Of<IWorkspaceService>(), Mock.Of<IActionItemService>(),
            new FixedTagSchemaState(tagsAvailable),
            Microsoft.Extensions.Options.Options.Create(new StaffPerformanceOptions())).Create(narrowing, null);

    private static DashboardNarrowing Narrow(params Guid[] workspaces) => new(workspaces, Array.Empty<Guid>());

    // ── Seeding ──────────────────────────────────────────────────────────────

    private void Save() { Db.SaveChanges(); Db.ChangeTracker.Clear(); }

    private Guid Risk(Guid projectId, RiskStatus status, RiskRating rating, int score, DateTime? due = null, string code = "")
    {
        var r = new ProjectRisk
        {
            Id = Guid.NewGuid(), RiskCode = code.Length > 0 ? code : "RISK-" + Guid.NewGuid().ToString("N")[..4], Title = "Risk",
            ProjectId = projectId, Status = status, RiskRating = rating, RiskScore = score, DueDate = due,
        };
        Db.ProjectRisks.Add(r);
        Save();
        return r.Id;
    }

    private void SetProject(Guid id, ProjectStatus status, DateTime plannedEnd, DateTime? baselineEnd, Guid? classification = null)
    {
        var p = Db.Projects.Find(id)!;
        p.Status = status; p.PlannedEndDate = plannedEnd; p.BaselinePlannedEndDate = baselineEnd;
        p.InternalClassificationId = classification;
        Save();
    }

    private Guid Milestone(Guid projectId, MilestoneStatus status, DateTime plannedDue, DateTime? baselineDue)
    {
        var m = new Milestone
        {
            Id = Guid.NewGuid(), MilestoneCode = "MS-" + Guid.NewGuid().ToString("N")[..4], Name = "Milestone",
            ProjectId = projectId, Status = status, PlannedStartDate = plannedDue.AddDays(-10), PlannedDueDate = plannedDue,
            BaselinePlannedDueDate = baselineDue,
        };
        Db.Milestones.Add(m);
        Save();
        return m.Id;
    }

    private Guid Tag(Guid workspaceId, string name)
    {
        var t = new Tag { Id = Guid.NewGuid(), WorkspaceId = workspaceId, Name = name, NormalizedName = name.ToUpperInvariant() };
        Db.Tags.Add(t);
        Save();
        return t.Id;
    }

    private Guid Item(Guid workspaceId, Guid? projectId, ActionStatus status, DateTime due, params Guid[] tags)
    {
        var a = new ActionItem
        {
            Id = Guid.NewGuid(), ActionId = "ACT-" + Guid.NewGuid().ToString("N")[..5], Title = "Item", Description = "",
            WorkspaceId = workspaceId, ProjectId = projectId, IsStandalone = projectId is null,
            Status = status, Priority = ActionPriority.Medium, DueDate = due, CreatedAt = Today.AddDays(-3),
        };
        Db.ActionItems.Add(a);
        foreach (var t in tags) Db.ActionItemTags.Add(new ActionItemTag { ActionItemId = a.Id, TagId = t });
        Save();
        return a.Id;
    }

    private Guid Classification(Guid workspaceId, string name, bool isActive = true, bool deleted = false)
    {
        var c = new WorkspaceProjectClassification
        {
            Id = Guid.NewGuid(), WorkspaceId = workspaceId, Name = name, NormalizedName = name.ToUpperInvariant(),
            SortOrder = 1, IsActive = isActive, IsDeleted = deleted,
        };
        Db.WorkspaceProjectClassifications.Add(c);
        Save();
        return c.Id;
    }

    // ── Active risks ─────────────────────────────────────────────────────────

    [Fact]
    public async Task Active_risks_are_every_status_but_Closed_highest_score_first_then_earliest_due()
    {
        Risk(_betaProject, RiskStatus.Open,        RiskRating.High,     15, Today.AddDays(5),  "R-1");
        Risk(_betaProject, RiskStatus.Mitigating,  RiskRating.Critical, 20, Today.AddDays(-1), "R-2");
        Risk(_betaProject, RiskStatus.Accepted,    RiskRating.High,     15, Today.AddDays(1),  "R-3");
        Risk(_betaProject, RiskStatus.Transferred, RiskRating.Low,       2, null,              "R-4");
        Risk(_betaProject, RiskStatus.Closed,      RiskRating.Critical, 25, Today,             "R-5");

        var risks = await As("u-admin", () => Sources().ActiveRisksAsync(default));

        risks.Select(r => r.Code).Should().Equal("R-2", "R-3", "R-1", "R-4");
        risks.Single(r => r.Code == "R-2").IsOverdue.Should().BeTrue();

        var byRating = await As("u-admin", async () => (RisksByRatingData)await new ActionTracker.Application.Features.Dashboards.Widgets.Providers.RisksByRatingProvider()
            .GetDataAsync(new WidgetDataContext { Sources = Sources(), Settings = new WidgetSettingValues(WidgetCatalog.Find("risks.by-rating")!, "{}") }, default));
        byRating.ByRating.Select(s => (s.Label, s.Count)).Should().Equal(("Critical", 1), ("High", 2), ("Medium", 0), ("Low", 1));
        byRating.Total.Should().Be(4);
    }

    [Fact]
    public async Task Risks_follow_the_dashboard_scope_and_a_link_narrows_them()
    {
        Risk(_alphaProject, RiskStatus.Open, RiskRating.High, 12);
        Risk(_betaProject,  RiskStatus.Open, RiskRating.High, 12);
        Risk(_vaultProject, RiskStatus.Open, RiskRating.High, 12);

        (await As("u-ann",   () => Sources().ActiveRisksAsync(default))).Select(r => r.ProjectId).Should().Equal(_alphaProject);
        (await As("u-admin", () => Sources().ActiveRisksAsync(default))).Select(r => r.ProjectId)
            .Should().BeEquivalentTo([_alphaProject, _betaProject], "Admin is no member of the private Vault");
        (await As("u-erin",  () => Sources().ActiveRisksAsync(default))).Select(r => r.ProjectId)
            .Should().Equal(_vaultProject);
        (await As("u-admin", () => Sources(Narrow(_beta)).ActiveRisksAsync(default))).Select(r => r.ProjectId)
            .Should().Equal(_betaProject);
    }

    // ── Behind baseline ──────────────────────────────────────────────────────

    [Fact]
    public async Task Behind_baseline_lists_active_and_on_hold_projects_whose_planned_end_moved_later()
    {
        var baseline = new DateTime(2030, 6, 28);
        SetProject(_betaProject, ProjectStatus.Active, baseline.AddDays(10), baseline);   // 10 days behind
        var onHold   = Project(_beta, "u-admin"); SetProject(onHold,   ProjectStatus.OnHold,    baseline.AddDays(3), baseline);
        var draft    = Project(_beta, "u-admin"); SetProject(draft,    ProjectStatus.Draft,     baseline.AddDays(3), baseline);
        var done     = Project(_beta, "u-admin"); SetProject(done,     ProjectStatus.Completed, baseline.AddDays(3), baseline);
        var onTime   = Project(_beta, "u-admin"); SetProject(onTime,   ProjectStatus.Active,    baseline,             baseline);
        var earlier  = Project(_beta, "u-admin"); SetProject(earlier,  ProjectStatus.Active,    baseline.AddDays(-2), baseline);
        var noBase   = Project(_beta, "u-admin"); SetProject(noBase,   ProjectStatus.Active,    baseline.AddDays(9), null);

        var lateMs   = Milestone(onTime, MilestoneStatus.InProgress, baseline.AddDays(4), baseline);   // the project is on time, its milestone is not
        Milestone(onTime, MilestoneStatus.Completed,  baseline.AddDays(6), baseline);
        Milestone(onTime, MilestoneStatus.Cancelled,  baseline.AddDays(6), baseline);
        Milestone(onTime, MilestoneStatus.NotStarted, baseline,            baseline);
        Milestone(draft,  MilestoneStatus.InProgress, baseline.AddDays(8), baseline);                  // not under way

        var data = await As("u-admin", () => Sources().BehindBaselineAsync(default));

        data.Projects.Select(p => (p.Id, p.SlipDays)).Should().Equal((_betaProject, 10), (onHold, 3));
        data.Milestones.Select(m => (m.Id, m.SlipDays)).Should().Equal((lateMs, 4));
        (await As("u-admin", () => Sources(Narrow(_alpha)).BehindBaselineAsync(default))).Projects.Should().BeEmpty();
    }

    // ── Action items by tag ──────────────────────────────────────────────────

    [Fact]
    public async Task By_tag_counts_every_item_in_scope_per_tag_id_with_open_completed_and_overdue()
    {
        var urgentAlpha = Tag(_alpha, "Urgent");
        var urgentBeta  = Tag(_beta, "Urgent");   // the same name in another workspace is another tag
        Item(_alpha, null, ActionStatus.ToDo,       Today.AddDays(-2), urgentAlpha);   // open, overdue
        Item(_alpha, null, ActionStatus.InProgress, Today.AddDays(9),  urgentAlpha);   // open
        Item(_alpha, null, ActionStatus.Done,       Today.AddDays(-9), urgentAlpha);   // completed
        Item(_beta,  null, ActionStatus.ToDo,       Today.AddDays(9),  urgentBeta);

        var tags = await As("u-admin", () => Sources().ActionsByTagAsync(default));

        tags.Should().HaveCount(2);
        var alpha = tags.Single(t => t.TagId == urgentAlpha);
        (alpha.Total, alpha.Open, alpha.Completed, alpha.Overdue, alpha.WorkspaceTitle).Should().Be((3, 2, 1, 1, "Alpha"));
        tags.Single(t => t.TagId == urgentBeta).Total.Should().Be(1);

        (await As("u-ann", () => Sources().ActionsByTagAsync(default))).Select(t => t.TagId).Should().Equal(urgentAlpha);
        (await As("u-admin", () => Sources(Narrow(_beta)).ActionsByTagAsync(default))).Select(t => t.TagId).Should().Equal(urgentBeta);
        (await As("u-admin", () => Sources(tagsAvailable: false).ActionsByTagAsync(default))).Should().BeEmpty();
    }

    [Fact]
    public async Task A_tag_of_a_private_workspace_is_never_shown_to_someone_who_does_not_see_the_workspace()
    {
        var secret = Tag(_vault, "Secret");
        Item(_vault, _vaultProject, ActionStatus.ToDo, Today.AddDays(5), secret);

        (await As("u-vic", () => Sources().ActionsByTagAsync(default))).Select(t => t.Name).Should().Equal("Secret");
        (await As("u-admin", () => Sources().ActionsByTagAsync(default))).Should().BeEmpty("Admin is no member of Vault");
        (await As("u-erin", () => Sources().ActionsByTagAsync(default)))
            .Should().BeEmpty("erin sees the item through their project role, not the workspace — its tag names stay hidden");
    }

    // ── Projects by internal classification ──────────────────────────────────

    [Fact]
    public async Task By_classification_groups_by_the_projects_own_classification_with_not_classified_last()
    {
        var capital  = Classification(_beta, "Capital");
        var research = Classification(_beta, "Research", isActive: false);
        var foreign  = Classification(_alpha, "Alpha only");
        var gone     = Classification(_beta, "Retired", deleted: true);
        SetProject(_betaProject, ProjectStatus.Active, new DateTime(2030, 6, 28), null, capital);
        var p2 = Project(_beta, "u-admin"); SetProject(p2, ProjectStatus.Completed, new DateTime(2030, 6, 28), null, capital);
        var p3 = Project(_beta, "u-admin"); SetProject(p3, ProjectStatus.Active, new DateTime(2030, 6, 28), null, research);
        var p4 = Project(_beta, "u-admin"); SetProject(p4, ProjectStatus.Active, new DateTime(2030, 6, 28), null, foreign);   // another workspace's
        var p5 = Project(_beta, "u-admin"); SetProject(p5, ProjectStatus.Draft,  new DateTime(2030, 6, 28), null, gone);      // a deleted one

        var groups = await As("u-admin", () => Sources(Narrow(_beta)).ProjectsByClassificationAsync(default));

        groups.Select(g => (g.Name, g.Total)).Should().Equal(("Capital", 2), ("Research", 1), ("Not classified", 2));
        groups[0].Completed.Should().Be(1);
        groups[1].IsActive.Should().BeFalse();
        groups[2].ProjectIds.Should().BeEquivalentTo([p4, p5]);
        groups.Sum(g => g.Completed + g.OnTrack + g.AtRisk + g.Delayed + g.NotUnderWay).Should().Be(5);
    }

    // ── Settings ─────────────────────────────────────────────────────────────

    [Fact]
    public void Setting_values_fall_back_to_the_catalogue_default()
    {
        var recent = WidgetCatalog.Find("actions.recent")!;
        new WidgetSettingValues(recent, "{}").Int("topN").Should().Be(5);
        new WidgetSettingValues(recent, """{"topN":12}""").Int("topN").Should().Be(12);
        new WidgetSettingValues(recent, """{"topN":99}""").Int("topN").Should().Be(5, "out of range reads as the default");
        new WidgetSettingValues(recent, "not json").Int("topN").Should().Be(5);
        var act = () => new WidgetSettingValues(recent, "{}").Int("weeks");
        act.Should().Throw<ArgumentException>();
    }
}
