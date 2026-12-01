using ActionTracker.Application.Features.Dashboards.DTOs;
using ActionTracker.Domain.Enums;
using FluentAssertions;

namespace ActionTracker.Tests.Unit.Dashboards;

/// <summary>
/// WO-2026-11 D-1 — the data scope D-2 will use (<c>GetScopeAsync</c>): the dashboard's
/// workspaces, narrowed by the widget's, intersected with what the person may already
/// see through the real <c>WorkspaceAccessResolver</c>; no links = their own scope
/// unchanged; plus, for people who get in only through a project role, those projects.
/// A link never grants anything.
/// <para>
/// World: public workspaces Alpha (member: ann) and Beta (nobody); private workspace
/// Vault (member: vic), whose project has erin as viewer. Admins hold the Admin role
/// (unrestricted resolver) but are not members of Vault.
/// </para>
/// </summary>
public class DashboardScopeTests : DashboardTestBase
{
    private readonly Guid _alpha, _beta, _vault, _vaultProject;

    public DashboardScopeTests()
    {
        User("u-admin", "Admin");
        User("u-ann", "Team Member");
        User("u-vic", "Team Member");
        User("u-erin", "Team Member");
        foreach (var role in new[] { "Admin", "Team Member" }) Grant(role, "Dashboard");

        _alpha = Workspace("Alpha", members: ["u-ann"]);
        _beta  = Workspace("Beta");
        _vault = Workspace("Vault", isPrivate: true, members: ["u-vic"]);
        _vaultProject = Project(_vault, "u-vic", ("u-erin", ProjectMemberRole.Viewer));
    }

    /// <summary>A dashboard for everyone in the test, with one plain widget.</summary>
    private (Guid Dashboard, Guid Widget) Board(params Guid[] links)
    {
        var d = Dashboard("Board " + Guid.NewGuid().ToString("N")[..6]);
        foreach (var user in new[] { "u-admin", "u-ann", "u-vic", "u-erin" }) AssignUser(d, user);
        var w = Widget(d, "actions.status");
        if (links.Length > 0) LinkDashboard(d, links);
        return (d, w);
    }

    private Task<DashboardDataScope> ScopeAsync(string user, Guid dashboard, Guid? widget = null) =>
        As(user, () => Viewer().GetScopeAsync(dashboard, widget));

    // ── No links ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task Without_links_the_scope_is_exactly_the_resolvers_answer()
    {
        var (d, _) = Board();

        (await ScopeAsync("u-admin", d)).WorkspaceIds.Should().BeNull("Admin is unrestricted: today's query runs unchanged");
        (await ScopeAsync("u-ann", d)).WorkspaceIds.Should().BeEquivalentTo([_alpha]);
        (await ScopeAsync("u-vic", d)).WorkspaceIds.Should().BeEquivalentTo([_vault]);
        (await ScopeAsync("u-vic", d)).ProjectIds.Should().BeEmpty("vic leads the Vault project but sees Vault as a member: the workspace covers it");
    }

    // ── Links narrow, never widen ────────────────────────────────────────────

    [Fact]
    public async Task Links_are_intersected_with_what_the_user_already_sees()
    {
        var (d, _) = Board(_alpha, _beta);

        (await ScopeAsync("u-admin", d)).WorkspaceIds.Should().BeEquivalentTo([_alpha, _beta]);
        (await ScopeAsync("u-ann", d)).WorkspaceIds.Should().BeEquivalentTo([_alpha], "a link to Beta grants ann nothing");
        (await ScopeAsync("u-vic", d)).WorkspaceIds.Should().BeEmpty("vic belongs to neither linked workspace");
    }

    [Fact]
    public async Task A_linked_private_workspace_the_user_cannot_see_adds_nothing()
    {
        var (d, _) = Board(_alpha, _vault);

        (await ScopeAsync("u-admin", d)).WorkspaceIds.Should().BeEquivalentTo([_alpha], "Admin is not a member of the private Vault");
        (await ScopeAsync("u-vic", d)).WorkspaceIds.Should().BeEquivalentTo([_vault]);
    }

    [Fact]
    public async Task A_dashboard_linked_only_to_a_private_workspace_the_user_cannot_see_gives_an_empty_scope_not_everything()
    {
        var (d, _) = Board(_vault);

        var scope = await ScopeAsync("u-admin", d);
        scope.WorkspaceIds.Should().NotBeNull("the dashboard is linked — it must not fall back to every workspace");
        scope.WorkspaceIds.Should().BeEmpty();
        scope.IsEmpty.Should().BeTrue();
        (await ScopeAsync("u-ann", d)).IsEmpty.Should().BeTrue();
    }

    [Fact]
    public async Task A_widget_narrows_its_dashboard_and_disjoint_links_give_nothing()
    {
        var (d, w) = Board(_alpha, _beta);
        LinkWidget(w, _beta);
        (await ScopeAsync("u-admin", d, w)).WorkspaceIds.Should().BeEquivalentTo([_beta]);
        (await ScopeAsync("u-admin", d)).WorkspaceIds.Should().BeEquivalentTo([_alpha, _beta], "the dashboard itself keeps both");

        var (d2, w2) = Board(_alpha);
        LinkWidget(w2, _beta);
        (await ScopeAsync("u-admin", d2, w2)).IsEmpty.Should().BeTrue("Alpha ∩ Beta is nothing");

        var (d3, w3) = Board();
        LinkWidget(w3, _beta);
        (await ScopeAsync("u-admin", d3, w3)).WorkspaceIds.Should().BeEquivalentTo([_beta], "a widget alone may narrow an unlinked dashboard");
        (await ScopeAsync("u-ann", d3, w3)).IsEmpty.Should().BeTrue();
    }

    // ── Project-only people ──────────────────────────────────────────────────

    [Fact]
    public async Task A_project_only_person_gets_only_their_project()
    {
        var (open, _) = Board();
        var scope = await ScopeAsync("u-erin", open);
        scope.WorkspaceIds.Should().BeEmpty("erin belongs to no workspace");
        scope.ProjectIds.Should().Equal(_vaultProject);

        var (linkedToVault, _) = Board(_vault);
        (await ScopeAsync("u-erin", linkedToVault)).ProjectIds.Should().Equal(_vaultProject);
        (await ScopeAsync("u-erin", linkedToVault)).WorkspaceIds.Should().BeEmpty("the link does not give her the workspace");

        var (linkedElsewhere, _) = Board(_alpha);
        (await ScopeAsync("u-erin", linkedElsewhere)).IsEmpty.Should().BeTrue("her project lies outside the dashboard's workspaces");
    }

    [Fact]
    public async Task A_privileged_lead_PM_of_a_private_project_gets_that_project_but_not_its_workspace()
    {
        var pmProject = Project(_vault, "u-admin");
        var (d, _) = Board(_vault);

        var scope = await ScopeAsync("u-admin", d);
        scope.WorkspaceIds.Should().BeEmpty();
        scope.ProjectIds.Should().Equal(pmProject);
    }

    [Fact]
    public async Task The_scope_is_never_wider_than_the_users_own_access()
    {
        var boards = new[]
        {
            Board(), Board(_alpha), Board(_beta), Board(_vault), Board(_alpha, _beta, _vault),
        };
        foreach (var user in new[] { "u-admin", "u-ann", "u-vic", "u-erin" })
        {
            var own = await As(user, () => Access().GetVisibleWorkspaceIdsAsync(user));
            var roleProjects = await As(user, () => Access().GetProjectRoleProjectIdsAsync(user));
            foreach (var (d, w) in boards)
            foreach (var widget in new Guid?[] { null, w })
            {
                var scope = await ScopeAsync(user, d, widget);
                if (scope.WorkspaceIds is null)
                    own.Should().BeNull($"{user}: only an unrestricted user may get an unnarrowed scope");
                else if (own is not null)
                    scope.WorkspaceIds.Should().BeSubsetOf(own, $"{user} must never see more workspaces than the resolver gives");
                if (scope.WorkspaceIds is not null && own is null)
                    scope.WorkspaceIds.Should().NotContain(_vault, $"{user} is not a member of the private Vault");
                scope.ProjectIds.Should().BeSubsetOf(roleProjects);
            }
        }
    }

    // ── Who may ask ──────────────────────────────────────────────────────────

    [Fact]
    public async Task Asking_for_a_dashboard_or_widget_the_user_is_not_shown_is_404()
    {
        var (d, _) = Board();
        var strategy = Widget(d, "strategy.plans", 2);   // nobody here holds StrategicPlans.View
        var notMine = Dashboard("Not assigned");

        var hiddenWidget = () => ScopeAsync("u-ann", d, strategy);
        await hiddenWidget.Should().ThrowAsync<KeyNotFoundException>();
        var otherDashboardsWidget = () => ScopeAsync("u-ann", d, Widget(notMine, "actions.status"));
        await otherDashboardsWidget.Should().ThrowAsync<KeyNotFoundException>();
        var unassigned = () => ScopeAsync("u-ann", notMine);
        await unassigned.Should().ThrowAsync<KeyNotFoundException>();
    }
}
