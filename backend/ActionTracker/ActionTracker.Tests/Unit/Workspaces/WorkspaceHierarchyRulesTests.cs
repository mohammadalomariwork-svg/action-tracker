using ActionTracker.Application.Features.Projects;
using ActionTracker.Application.Features.Workspaces;
using FluentAssertions;
using Xunit;

namespace ActionTracker.Tests.Unit.Workspaces;

/// <summary>
/// WO-2026-16 SW-1 — every rule of the parent link and the words it is refused with
/// (<see cref="WorkspaceHierarchyRules"/>). Org chart: Division → Department → Team, and Elsewhere.
/// </summary>
public class WorkspaceHierarchyRulesTests
{
    private static readonly Guid Division = Guid.NewGuid(), Department = Guid.NewGuid(), Team = Guid.NewGuid(),
        Elsewhere = Guid.NewGuid(), DeletedUnit = Guid.NewGuid();

    private static readonly Dictionary<Guid, Guid?> Units = new()
    {
        [Division] = null, [Department] = Division, [Team] = Department, [Elsewhere] = null,
    };

    private static WorkspaceNode Node(
        string title, Guid? unit, bool isPrivate = false, bool isActive = true, Guid? parent = null, int subs = 0, int activeSubs = 0) =>
        new(Guid.NewGuid(), title, unit, isPrivate, isActive, parent, subs, activeSubs);

    private static WorkspaceNode Parent => Node("Digital", Division);

    private static void Conflict(Action act, string message) =>
        act.Should().Throw<WorkspaceHierarchyConflictException>().Which.Message.Should().Be(message);

    private static void Violation(Action act, string message) =>
        act.Should().Throw<WorkspaceHierarchyViolationException>().Which.Message.Should().Be(message);

    // ── The org chart ────────────────────────────────────────────────────────

    [Fact]
    public void A_unit_lies_under_itself_its_parent_and_their_parents_and_nowhere_else()
    {
        bool Under(Guid? unit, Guid? root) => WorkspaceHierarchyRules.LiesUnder(unit, root, Units);
        Under(Division, Division).Should().BeTrue("the parent's own unit is allowed");
        Under(Department, Division).Should().BeTrue();
        Under(Team, Division).Should().BeTrue();
        Under(Division, Department).Should().BeFalse();
        Under(Elsewhere, Division).Should().BeFalse();
        Under(null, Division).Should().BeFalse();
        Under(Department, null).Should().BeFalse();
        Under(DeletedUnit, DeletedUnit).Should().BeFalse("a deleted unit counts as none");
        Under(DeletedUnit, Division).Should().BeFalse();
    }

    [Fact]
    public void A_unit_whose_parent_was_deleted_and_a_loop_in_the_chart_end_the_walk()
    {
        Guid orphan = Guid.NewGuid(), a = Guid.NewGuid(), b = Guid.NewGuid();
        var units = new Dictionary<Guid, Guid?>(Units) { [orphan] = DeletedUnit, [a] = b, [b] = a };
        WorkspaceHierarchyRules.LiesUnder(orphan, Division, units).Should().BeFalse();
        WorkspaceHierarchyRules.LiesUnder(a, Division, units).Should().BeFalse();
    }

    [Fact]
    public void The_flag_says_when_the_org_chart_left_the_unit_outside()
    {
        WorkspaceHierarchyRules.OrgUnitOutsideParent(Department, Division, Units).Should().BeFalse();
        WorkspaceHierarchyRules.OrgUnitOutsideParent(Elsewhere, Division, Units).Should().BeTrue();
        WorkspaceHierarchyRules.OrgUnitOutsideParent(DeletedUnit, Division, Units).Should().BeTrue();
        WorkspaceHierarchyRules.OrgUnitOutsideParent(Department, DeletedUnit, Units).Should().BeTrue();
    }

    // ── A new sub-workspace ──────────────────────────────────────────────────

    [Fact]
    public void A_new_sub_workspace_in_the_parents_unit_or_under_it_is_allowed()
    {
        foreach (var unit in new[] { Division, Department, Team })
            FluentActions.Invoking(() => WorkspaceHierarchyRules.EnsureNewSubWorkspace(false, unit, Parent, Units)).Should().NotThrow();
        FluentActions.Invoking(() => WorkspaceHierarchyRules.EnsureNewSubWorkspace(false, Department, Parent with { SubWorkspaceCount = 3 }, Units))
            .Should().NotThrow("a division has many departments");
    }

    [Fact]
    public void The_new_workspaces_own_values_are_refused_with_400()
    {
        Violation(() => WorkspaceHierarchyRules.EnsureNewSubWorkspace(true, Department, Parent, Units),
            "A private workspace cannot be a sub-workspace. Turn Private off, or create it without a parent.");
        Violation(() => WorkspaceHierarchyRules.EnsureNewSubWorkspace(false, null, Parent, Units),
            "Choose the sub-workspace's org unit.");
        foreach (var unit in new[] { Elsewhere, DeletedUnit })
            Violation(() => WorkspaceHierarchyRules.EnsureNewSubWorkspace(false, unit, Parent, Units),
                "The org unit must be the parent workspace's org unit or a unit under it. Choose another org unit.");
    }

    public static TheoryData<string, string> ParentStates => new()
    {
        { "private", "\"Digital\" is private and cannot have sub-workspaces." },
        { "sub", "\"Digital\" is itself a sub-workspace and cannot have sub-workspaces. Choose a top-level workspace." },
        { "inactive", "\"Digital\" is inactive. Reactivate it before giving it sub-workspaces." },
        { "no unit", "\"Digital\" has no org unit. Choose one for it before giving it sub-workspaces." },
        { "deleted unit", "\"Digital\" has no org unit. Choose one for it before giving it sub-workspaces." },
    };

    [Theory]
    [MemberData(nameof(ParentStates))]
    public void A_workspace_that_cannot_be_a_parent_is_refused_with_409_for_a_new_and_an_existing_one(string state, string message)
    {
        var parent = state switch
        {
            "private" => Parent with { IsPrivate = true },
            "sub" => Parent with { ParentWorkspaceId = Guid.NewGuid() },
            "inactive" => Parent with { IsActive = false },
            "no unit" => Parent with { OrgUnitId = null },
            _ => Parent with { OrgUnitId = DeletedUnit },
        };
        WorkspaceHierarchyRules.ParentRefusal(parent, Units).Should().Be(message);
        Conflict(() => WorkspaceHierarchyRules.EnsureNewSubWorkspace(false, Department, parent, Units), message);
        Conflict(() => WorkspaceHierarchyRules.EnsureCanPlace(Node("Apps", Department), parent, Units), message);
        WorkspaceHierarchyRules.ParentRefusal(Parent, Units).Should().BeNull();
    }

    // ── An existing workspace given a parent ─────────────────────────────────

    [Fact]
    public void The_parent_sent_must_be_given_and_be_another_workspace()
    {
        var id = Guid.NewGuid();
        var other = Guid.NewGuid();
        WorkspaceHierarchyRules.EnsureParentId(id, other).Should().Be(other);
        Violation(() => WorkspaceHierarchyRules.EnsureParentId(id, null), "Choose the parent workspace.");
        Violation(() => WorkspaceHierarchyRules.EnsureParentId(id, Guid.Empty), "Choose the parent workspace.");
        Violation(() => WorkspaceHierarchyRules.EnsureParentId(id, id), "A workspace cannot be its own parent. Choose another workspace.");
    }

    [Fact]
    public void An_existing_workspace_that_does_not_fit_is_refused_with_409()
    {
        var workspace = Node("Apps", Department);
        void Place(WorkspaceNode w) => WorkspaceHierarchyRules.EnsureCanPlace(w, Parent, Units);

        FluentActions.Invoking(() => Place(workspace)).Should().NotThrow();
        FluentActions.Invoking(() => Place(workspace with { ParentWorkspaceId = Guid.NewGuid() })).Should().NotThrow("it moves to another parent");
        FluentActions.Invoking(() => Place(workspace with { IsActive = false })).Should().NotThrow("an inactive workspace may be placed");

        // Two levels: also inactive sub-workspaces count.
        Conflict(() => Place(workspace with { SubWorkspaceCount = 1 }), "\"Apps\" has 1 sub-workspace and cannot be given a parent. Move them first.");
        Conflict(() => Place(workspace with { SubWorkspaceCount = 2, ActiveSubWorkspaceCount = 1 }),
            "\"Apps\" has 2 sub-workspaces and cannot be given a parent. Move them first.");
        Conflict(() => Place(workspace with { IsPrivate = true }), "\"Apps\" is private and cannot be a sub-workspace.");
        foreach (var unit in new Guid?[] { null, DeletedUnit })
            Conflict(() => Place(workspace with { OrgUnitId = unit }), "\"Apps\" has no org unit. Choose one for it before giving it a parent.");
        Conflict(() => Place(workspace with { OrgUnitId = Elsewhere }),
            "The org unit of \"Apps\" is not the org unit of \"Digital\" or a unit under it. Change the workspace's org unit first, or choose another parent.");
    }

    // ── A linked workspace changed ───────────────────────────────────────────

    [Fact]
    public void A_linked_workspace_cannot_be_made_private()
    {
        FluentActions.Invoking(() => WorkspaceHierarchyRules.EnsureCanBePrivate(Parent)).Should().NotThrow("it has no link");
        Conflict(() => WorkspaceHierarchyRules.EnsureCanBePrivate(Node("Apps", Department, parent: Guid.NewGuid())),
            "A sub-workspace cannot be made private. Ask an Admin to make it a top-level workspace first.");
        Conflict(() => WorkspaceHierarchyRules.EnsureCanBePrivate(Parent with { SubWorkspaceCount = 1 }),
            "This workspace has 1 sub-workspace and cannot be made private. Ask an Admin to move them first.");
        Conflict(() => WorkspaceHierarchyRules.EnsureCanBePrivate(Parent with { SubWorkspaceCount = 3 }),
            "This workspace has 3 sub-workspaces and cannot be made private. Ask an Admin to move them first.");
    }

    [Fact]
    public void A_parent_with_active_sub_workspaces_is_not_deactivated()
    {
        FluentActions.Invoking(() => WorkspaceHierarchyRules.EnsureCanDeactivate(Parent)).Should().NotThrow();
        FluentActions.Invoking(() => WorkspaceHierarchyRules.EnsureCanDeactivate(Parent with { SubWorkspaceCount = 2 }))
            .Should().NotThrow("only inactive ones are left");
        Conflict(() => WorkspaceHierarchyRules.EnsureCanDeactivate(Parent with { SubWorkspaceCount = 2, ActiveSubWorkspaceCount = 1 }),
            "This workspace has 1 active sub-workspace. Deactivate or move it first.");
        Conflict(() => WorkspaceHierarchyRules.EnsureCanDeactivate(Parent with { SubWorkspaceCount = 2, ActiveSubWorkspaceCount = 2 }),
            "This workspace has 2 active sub-workspaces. Deactivate or move them first.");
    }

    [Fact]
    public void A_sub_workspace_is_not_reactivated_under_an_inactive_parent()
    {
        FluentActions.Invoking(() => WorkspaceHierarchyRules.EnsureCanReactivate(null)).Should().NotThrow("no parent");
        FluentActions.Invoking(() => WorkspaceHierarchyRules.EnsureCanReactivate(true)).Should().NotThrow();
        Conflict(() => WorkspaceHierarchyRules.EnsureCanReactivate(false), "The parent workspace is inactive. Reactivate the parent first.");
    }

    [Fact]
    public void A_sub_workspaces_new_unit_stays_under_its_parents()
    {
        var sub = Node("Apps", Department, parent: Guid.NewGuid());
        void Change(Guid? unit) => WorkspaceHierarchyRules.EnsureCanChangeUnit(sub, unit, Division, Array.Empty<Guid?>(), Units);

        FluentActions.Invoking(() => Change(Team)).Should().NotThrow();
        FluentActions.Invoking(() => Change(Division)).Should().NotThrow();
        Violation(() => Change(null), "A workspace with a parent or with sub-workspaces must have an org unit.");
        Violation(() => Change(Elsewhere), "The org unit must be the parent workspace's org unit or a unit under it. Choose another org unit.");
    }

    [Fact]
    public void A_parents_new_unit_keeps_every_sub_workspace_that_lay_under_the_old_one()
    {
        var parent = Parent with { SubWorkspaceCount = 1 };
        void Change(Guid? unit, params Guid?[] subUnits) => WorkspaceHierarchyRules.EnsureCanChangeUnit(parent, unit, null, subUnits, Units);

        FluentActions.Invoking(() => Change(Department, Team)).Should().NotThrow();
        Violation(() => Change(null, Team), "A workspace with a parent or with sub-workspaces must have an org unit.");
        const string outside = "This workspace has sub-workspaces, and at least one of them has an org unit that is not under the chosen one. Choose another org unit.";
        Violation(() => Change(Elsewhere, Team), outside);
        Violation(() => Change(Team, Team, Department), outside);
        FluentActions.Invoking(() => Change(Department, Team, Elsewhere)).Should().NotThrow("the org chart had already moved that one out");
    }

    [Fact]
    public void A_workspace_without_a_link_may_have_any_unit_or_none()
    {
        foreach (var unit in new Guid?[] { null, Elsewhere, DeletedUnit })
            FluentActions.Invoking(() => WorkspaceHierarchyRules.EnsureCanChangeUnit(Parent, unit, null, Array.Empty<Guid?>(), Units)).Should().NotThrow();
    }

    [Fact]
    public void Every_refusal_reaches_the_user_and_a_hidden_parent_reads_like_an_unknown_one()
    {
        new WorkspaceHierarchyConflictException("x").Should().BeAssignableTo<IUserFacingException>();
        new WorkspaceHierarchyViolationException("x").Should().BeAssignableTo<IUserFacingException>();
        new ParentWorkspaceNotFoundException().Should().BeAssignableTo<IUserFacingException>()
            .Which.Should().BeAssignableTo<KeyNotFoundException>()
            .Which.Message.Should().Be("The parent workspace was not found. Choose another workspace.");
    }
}
