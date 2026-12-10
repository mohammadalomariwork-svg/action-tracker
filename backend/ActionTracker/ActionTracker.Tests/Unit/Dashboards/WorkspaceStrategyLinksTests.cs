using ActionTracker.Application.Features.Workspaces.Services;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using FluentAssertions;

namespace ActionTracker.Tests.Unit.Dashboards;

/// <summary>
/// WO-2026-15 DB-2 — <see cref="WorkspaceStrategyLinks.PlanIdsLinkedToAsync"/> on its own: only the workspaces the caller
/// sees <b>as a workspace</b> add their plans (a private workspace reached only through a project role adds none), and a
/// link counts while its plan passes the plan filter. Its one caller today passes a dashboard scope that already holds
/// only such workspaces (<c>DashboardWorkspaceAccess.VisibleAsync</c>), so these cases pin the reader's own guarantee.
/// </summary>
public class WorkspaceStrategyLinksTests : DashboardTestBase
{
    private Guid Plan(string name, bool deleted = false, bool revisionCopy = false)
    {
        var plan = new StrategicPlan
        {
            Id = Guid.NewGuid(), OrgUnitId = Guid.NewGuid(), Name = name, Status = StrategicPlanStatus.Approved,
            StartYear = 2026, DurationYears = 3, IsDeleted = deleted, IsDraft = revisionCopy, CreatedAt = DateTime.UtcNow,
        };
        Db.StrategicPlans.Add(plan);
        Db.SaveChanges();
        Db.ChangeTracker.Clear();
        return plan.Id;
    }

    private void Link(Guid workspaceId, Guid planId)
    {
        Db.WorkspaceStrategicPlans.Add(new WorkspaceStrategicPlan { WorkspaceId = workspaceId, StrategicPlanId = planId, LinkedAt = DateTime.UtcNow });
        Db.SaveChanges();
        Db.ChangeTracker.Clear();
    }

    [Fact]
    public async Task Only_workspaces_seen_as_a_workspace_add_their_plans()
    {
        var me = User("u-me", "Team Member");
        User("u-other", "Team Member");
        var open = Workspace("Open");
        var mine = Workspace("Mine", isPrivate: true, members: [me]);
        var theirs = Workspace("Theirs", isPrivate: true, members: ["u-other"]);
        var viaRole = Workspace("Via a project role", isPrivate: true, members: ["u-other"]);
        Project(viaRole, leadPm: me);
        var (pOpen, pMine, pTheirs, pRole) = (Plan("Open plan"), Plan("Mine plan"), Plan("Theirs plan"), Plan("Role plan"));
        Link(open, pOpen); Link(mine, pMine); Link(theirs, pTheirs); Link(viaRole, pRole);
        Guid[] all = [open, mine, theirs, viaRole, Guid.NewGuid()];

        (await As(me, () => new WorkspaceStrategyLinks(Db).PlanIdsLinkedToAsync(all))).Should().BeEquivalentTo([pOpen, pMine]);
        (await As(me, () => new WorkspaceStrategyLinks(Db).PlanIdsLinkedToAsync([theirs, viaRole])))
            .Should().BeEmpty("a private workspace of others, and one reached only through a project role, add nothing");
        (await new WorkspaceStrategyLinks(Db).PlanIdsLinkedToAsync(all))
            .Should().BeEquivalentTo([pOpen, pMine, pTheirs, pRole], "the system context sees every link");
    }

    [Fact]
    public async Task A_link_counts_while_its_plan_passes_the_plan_filter()
    {
        var me = User("u-me", "Team Member");
        var open = Workspace("Open");
        var (live, deleted, copy) = (Plan("Live"), Plan("Deleted", deleted: true), Plan("Revision copy", revisionCopy: true));
        Link(open, live); Link(open, deleted); Link(open, copy);

        (await As(me, () => new WorkspaceStrategyLinks(Db).PlanIdsLinkedToAsync([open]))).Should().Equal(live);
        (await As(me, () => new WorkspaceStrategyLinks(Db).PlanIdsLinkedToAsync(Array.Empty<Guid>()))).Should().BeEmpty();
    }
}
