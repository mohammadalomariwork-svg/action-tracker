using ActionTracker.Application.Features.Workspaces;
using ActionTracker.Domain.Enums;
using FluentAssertions;

namespace ActionTracker.Tests.Unit.WorkspaceStrategies;

/// <summary>WO-2026-15 ST-1 — the pure rules of a workspace's strategic plans (Q13 / Q14 as answered).</summary>
public class WorkspaceStrategyRulesTests
{
    [Theory]
    [InlineData(StrategicPlanStatus.Draft, false)]
    [InlineData(StrategicPlanStatus.PendingApproval, false)]
    [InlineData(StrategicPlanStatus.Approved, false)]
    [InlineData(StrategicPlanStatus.Archived, true)]
    public void Only_Archived_is_archived(StrategicPlanStatus status, bool archived)
    {
        WorkspaceStrategyRules.IsArchived(status).Should().Be(archived);
        (WorkspaceStrategyRules.NewLinkRefusal("P", status) is not null).Should().Be(archived,
            "a new link is refused only for an Archived plan (owner, 2026-12-10: a Draft plan may be linked)");
    }

    [Fact]
    public void A_removal_is_refused_while_a_project_uses_the_plan_and_names_how_many()
    {
        WorkspaceStrategyRules.RemovalRefusal("Plan", 0).Should().BeNull();
        WorkspaceStrategyRules.RemovalRefusal("Plan", 1).Should().Be("\"Plan\" cannot be removed from this workspace: 1 project uses its objectives.");
        WorkspaceStrategyRules.RemovalRefusal("Plan", 3).Should().Be("\"Plan\" cannot be removed from this workspace: 3 projects use its objectives.");
    }

    [Fact]
    public void Only_a_set_or_changed_objective_of_a_strategic_project_is_checked()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        WorkspaceStrategyRules.ObjectiveNeedsCheck(ProjectType.Strategic, a, null).Should().BeTrue();
        WorkspaceStrategyRules.ObjectiveNeedsCheck(ProjectType.Strategic, b, a).Should().BeTrue();
        WorkspaceStrategyRules.ObjectiveNeedsCheck(ProjectType.Strategic, a, a).Should().BeFalse("an unchanged objective is kept");
        WorkspaceStrategyRules.ObjectiveNeedsCheck(ProjectType.Strategic, null, a).Should().BeFalse();
        WorkspaceStrategyRules.ObjectiveNeedsCheck(ProjectType.Operational, a, null).Should().BeFalse("an operational project stores none");
    }

    [Fact]
    public void An_objective_must_belong_to_a_linked_plan_that_is_not_archived()
    {
        WorkspaceStrategyRules.ObjectiveRefusal(StrategicPlanStatus.Approved, linked: true).Should().BeNull();
        WorkspaceStrategyRules.ObjectiveRefusal(StrategicPlanStatus.Draft, linked: true).Should().BeNull();
        WorkspaceStrategyRules.ObjectiveRefusal(StrategicPlanStatus.Approved, linked: false)
            .Should().Be(WorkspaceStrategyRules.ObjectiveNotLinkedMessage);
        WorkspaceStrategyRules.ObjectiveRefusal(StrategicPlanStatus.Archived, linked: true)
            .Should().Be("This objective belongs to an archived strategy.");
        WorkspaceStrategyRules.ObjectiveRefusal(StrategicPlanStatus.Archived, linked: false)
            .Should().Be(WorkspaceStrategyRules.ArchivedObjectiveMessage);
        WorkspaceStrategyRules.ObjectiveRefusal(null, linked: false)
            .Should().Be(WorkspaceStrategyRules.ObjectiveNotLinkedMessage, "no plan, a deleted plan or an unknown objective");
    }

    private sealed record Link(Guid Id, string Name, DateTime LinkedAt, bool Archived);

    [Fact]
    public void The_first_active_link_is_the_earliest_linked_then_by_name_skipping_archived_ones()
    {
        var t = new DateTime(2026, 12, 10, 8, 0, 0, DateTimeKind.Utc);
        var oldArchived = new Link(Guid.NewGuid(), "Alpha", t, Archived: true);
        var beta  = new Link(Guid.NewGuid(), "beta", t.AddMinutes(1), Archived: false);
        var aaron = new Link(Guid.NewGuid(), "Aaron", t.AddMinutes(1), Archived: false);
        var later = new Link(Guid.NewGuid(), "Aardvark", t.AddMinutes(2), Archived: false);

        var ordered = WorkspaceStrategyRules.InLinkOrder(new[] { later, beta, oldArchived, aaron },
            l => l.LinkedAt, l => l.Name, l => l.Id).ToList();
        ordered.Should().Equal(oldArchived, aaron, beta, later);
        WorkspaceStrategyRules.FirstActive(ordered, l => l.Archived).Should().Be(aaron);
        WorkspaceStrategyRules.FirstActive(new[] { oldArchived }, l => l.Archived).Should().BeNull();
    }
}
