using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using FluentAssertions;

namespace ActionTracker.Tests.Unit.Dashboards;

/// <summary>
/// WO-2026-12 F-5 — the closure rules added to <see cref="ActionItemRules"/> and the office rule
/// (<see cref="OfficeActionRules"/>): hand-built cases on both sides of each boundary, and every
/// function equal to its predicate over a status × date matrix (acceptance point 3 of F-5).
/// </summary>
public class F5ActionItemRulesTests
{
    private static readonly DateTime Today = new(2026, 12, 8);
    private static readonly DateTime Since = new(2026, 11, 24);   // actual dates reliable from

    private static readonly ActionStatus[] Statuses = Enum.GetValues<ActionStatus>();

    /// <summary>Day offsets with times inside the day (a stored date can carry one).</summary>
    private static IEnumerable<DateTime> Days(int from, int to)
    {
        for (var d = from; d <= to; d++)
            foreach (var hours in new[] { 0.0, 9.5, 23.99 })
                yield return Today.AddDays(d).AddHours(hours);
    }

    // ── Overdue by at least N days ──────────────────────────────────────────

    [Theory]
    [InlineData(ActionStatus.InProgress, 0, 0)]     // planned end today: not overdue
    [InlineData(ActionStatus.InProgress, -1, 1)]    // yesterday: one day
    [InlineData(ActionStatus.ToDo, -30, 30)]
    [InlineData(ActionStatus.Overdue, 3, 0)]        // flagged Overdue, planned end still ahead: 0 days
    [InlineData(ActionStatus.Overdue, -5, 5)]
    [InlineData(ActionStatus.Done, -5, 0)]          // not open: never overdue
    [InlineData(ActionStatus.Deferred, -5, 0)]
    [InlineData(ActionStatus.Cancelled, -5, 0)]
    public void Days_overdue_counts_whole_days_past_the_planned_end_of_an_overdue_item(ActionStatus status, int dueInDays, int expected)
    {
        ActionItemRules.DaysOverdue(status, Today.AddDays(dueInDays).AddHours(14), Today).Should().Be(expected);
    }

    [Theory]
    [InlineData(-7, 7, true)]
    [InlineData(-6, 7, false)]
    [InlineData(-30, 30, true)]
    [InlineData(-29, 30, false)]
    [InlineData(-1, 1, true)]
    [InlineData(0, 1, false)]
    public void Overdue_by_at_least_is_inclusive_at_the_threshold(int dueInDays, int days, bool expected)
    {
        ActionItemRules.IsOverdueByAtLeast(ActionStatus.InProgress, Today.AddDays(dueInDays), Today, days).Should().Be(expected);
    }

    [Fact]
    public void Overdue_by_at_least_equals_its_predicate_over_the_matrix()
    {
        var checkedCases = 0;
        foreach (var days in new[] { -3, 0, 1, 2, 7, 8, 30, 31, 60 })
        {
            var predicate = ActionItemRules.OverdueByAtLeastPredicate(days, Today).Compile();
            foreach (var status in Statuses)
            foreach (var due in Days(-70, 10))
            {
                var item = new ActionItem { Status = status, DueDate = due };
                predicate(item).Should().Be(ActionItemRules.IsOverdueByAtLeast(status, due, Today, days),
                    $"status {status}, planned end {due:yyyy-MM-dd HH:mm}, at least {days}");
                checkedCases++;
            }
        }
        checkedCases.Should().BeGreaterThan(10_000);
    }

    [Fact]
    public void Zero_or_fewer_days_is_the_overdue_rule_itself()
    {
        foreach (var status in Statuses)
        foreach (var due in Days(-5, 5))
        {
            ActionItemRules.IsOverdueByAtLeast(status, due, Today, 0).Should().Be(ActionItemRules.IsOverdue(status, due, Today));
            ActionItemRules.OverdueByAtLeastPredicate(0, Today).Compile()(new ActionItem { Status = status, DueDate = due })
                .Should().Be(ActionItemRules.OverduePredicate(Today).Compile()(new ActionItem { Status = status, DueDate = due }));
        }
    }

    // ── Days to close ────────────────────────────────────────────────────────

    [Theory]
    [InlineData(ActionStatus.Done, -10, -2, 8)]
    [InlineData(ActionStatus.Done, -3, -3, 0)]        // closed the day it was created
    [InlineData(ActionStatus.Done, -3, -5, 0)]        // actual end before creation: never below 0
    [InlineData(ActionStatus.InProgress, -10, -2, null)]
    [InlineData(ActionStatus.Cancelled, -10, -2, null)]
    public void Days_to_close_counts_from_creation_to_the_actual_end_of_a_Done_item(
        ActionStatus status, int createdInDays, int endInDays, int? expected)
    {
        ActionItemRules.DaysToClose(status, Today.AddDays(createdInDays).AddHours(16), Today.AddDays(endInDays).AddHours(8), Since)
            .Should().Be(expected);
    }

    [Fact]
    public void Days_to_close_is_not_judged_before_the_reliable_day_nor_without_an_actual_end()
    {
        ActionItemRules.DaysToClose(ActionStatus.Done, Since.AddDays(-30), Since.AddDays(-1), Since).Should().BeNull("an A-1 backfilled end");
        ActionItemRules.DaysToClose(ActionStatus.Done, Since.AddDays(-30), Since, Since).Should().Be(30);
        ActionItemRules.DaysToClose(ActionStatus.Done, Since.AddDays(-30), null, Since).Should().BeNull();
        ActionItemRules.DaysToClose(ActionStatus.Done, Since.AddDays(-30), Since.AddDays(-1), null).Should().Be(29, "no reliable day = every end");
    }

    [Fact]
    public void Counts_for_days_to_close_equals_its_predicate_over_the_matrix()
    {
        var checkedCases = 0;
        var ends = Days(-40, 1).Select(d => (DateTime?)d).Append(null).ToList();
        foreach (var from in new[] { Today.AddDays(-29), Today.AddDays(-89), Since, DateTime.MinValue })
        foreach (var reliable in new DateTime?[] { Since, Since.AddHours(13), null })
        {
            var predicate = ActionItemRules.DaysToClosePredicate(from, reliable).Compile();
            foreach (var status in Statuses)
            foreach (var end in ends)
            {
                var item = new ActionItem { Status = status, ActualEndDate = end, CreatedAt = Today.AddDays(-50) };
                var counts = ActionItemRules.CountsForDaysToClose(status, end, from, reliable);
                predicate(item).Should().Be(counts, $"status {status}, end {end:yyyy-MM-dd HH:mm}, from {from:yyyy-MM-dd}, reliable {reliable:yyyy-MM-dd HH:mm}");
                if (counts) ActionItemRules.DaysToClose(status, item.CreatedAt, end, reliable).Should().NotBeNull();
                checkedCases++;
            }
        }
        checkedCases.Should().BeGreaterThan(5_000);
    }

    // ── Office ageing windows ────────────────────────────────────────────────

    [Theory]
    [InlineData(0, "0-7")]
    [InlineData(-7, "0-7")]
    [InlineData(-8, "8-30")]
    [InlineData(-30, "8-30")]
    [InlineData(-31, "31-60")]
    [InlineData(-60, "31-60")]
    [InlineData(-61, "60+")]
    [InlineData(-400, "60+")]
    public void Office_ageing_windows_have_their_boundaries_where_the_labels_say(int createdInDays, string expected)
    {
        ActionItemRules.OfficeAgeBucket(ActionStatus.ToDo, Today.AddDays(createdInDays), Today).Should().Be(expected);
    }

    [Fact]
    public void A_closed_item_is_in_no_office_ageing_window()
    {
        foreach (var status in new[] { ActionStatus.Done, ActionStatus.Deferred, ActionStatus.Cancelled })
            ActionItemRules.OfficeAgeBucket(status, Today.AddDays(-20), Today).Should().BeNull();
        ActionItemRules.OfficeAgeBucketPredicate("nonsense", Today).Should().BeNull();
        ActionItemRules.OfficeAgeBuckets.Select(b => b.Key).Should().Equal("0-7", "8-30", "31-60", "60+");
    }

    [Fact]
    public void Office_ageing_windows_equal_their_predicates_over_the_matrix()
    {
        var predicates = ActionItemRules.OfficeAgeBuckets
            .ToDictionary(b => b.Key, b => ActionItemRules.OfficeAgeBucketPredicate(" " + b.Key.ToUpperInvariant() + " ", Today)!.Compile());
        var checkedCases = 0;
        foreach (var status in Statuses)
        foreach (var created in Days(-100, 1))
        {
            var bucket = ActionItemRules.OfficeAgeBucket(status, created, Today);
            var item = new ActionItem { Status = status, CreatedAt = created };
            foreach (var (key, predicate) in predicates)
                predicate(item).Should().Be(bucket == key, $"status {status}, created {created:yyyy-MM-dd HH:mm}, window {key}");
            predicates.Count(p => p.Value(item)).Should().Be(bucket is null ? 0 : 1, "the windows do not overlap");
            checkedCases++;
        }
        checkedCases.Should().BeGreaterThan(2_000);
    }

    [Fact]
    public void The_existing_age_windows_are_unchanged()
    {
        ActionItemRules.AgeBuckets.Select(b => b.Key).Should().Equal("0-7", "8-30", "31-90", "90+");
        ActionItemRules.AgeBucket(ActionStatus.ToDo, Today.AddDays(-61), Today).Should().Be("31-90");
    }

    // ── Extension requests ───────────────────────────────────────────────────

    [Theory]
    [InlineData(WorkflowRequestType.DateChangeRequest, WorkflowRequestStatus.Pending, false, 1, true)]
    [InlineData(WorkflowRequestType.DateChangeRequest, WorkflowRequestStatus.Pending, false, 0, false)]    // same day, later hour
    [InlineData(WorkflowRequestType.DateChangeRequest, WorkflowRequestStatus.Pending, false, -3, false)]   // earlier: not an extension
    [InlineData(WorkflowRequestType.DateChangeRequest, WorkflowRequestStatus.Approved, false, 5, false)]
    [InlineData(WorkflowRequestType.DateChangeRequest, WorkflowRequestStatus.Rejected, false, 5, false)]
    [InlineData(WorkflowRequestType.DateChangeRequest, WorkflowRequestStatus.Pending, true, 5, false)]     // deleted
    [InlineData(WorkflowRequestType.StatusChangeRequest, WorkflowRequestStatus.Pending, false, 5, false)]
    public void An_extension_is_a_pending_date_change_to_a_later_planned_end(
        WorkflowRequestType type, WorkflowRequestStatus status, bool deleted, int requestedInDays, bool expected)
    {
        var current = Today.AddDays(10).AddHours(8);
        ActionItemRules.IsExtensionRequest(type, status, deleted, current.Date.AddDays(requestedInDays).AddHours(20), current)
            .Should().Be(expected);
        ActionItemRules.IsExtensionRequest(type, status, deleted, null, current).Should().BeFalse("no requested planned end");
    }

    [Fact]
    public void Extension_requests_equal_their_predicates_over_the_matrix()
    {
        var predicate = ActionItemRules.ExtensionRequestPredicate().Compile();
        var itemPredicate = ActionItemRules.HasExtensionRequestPredicate().Compile();
        var requested = Days(-3, 13).Select(d => (DateTime?)d).Append(null).ToList();
        var checkedCases = 0;
        foreach (var current in new[] { Today.AddDays(5), Today.AddDays(5).AddHours(23) })
        foreach (var type in Enum.GetValues<WorkflowRequestType>())
        foreach (var status in Enum.GetValues<WorkflowRequestStatus>())
        foreach (var deleted in new[] { false, true })
        foreach (var due in requested)
        {
            var item = new ActionItem { DueDate = current, Status = ActionStatus.InProgress };
            var request = new ActionItemWorkflowRequest
            {
                RequestType = type, Status = status, IsDeleted = deleted, RequestedNewDueDate = due, ActionItem = item,
            };
            item.WorkflowRequests.Add(request);
            var expected = ActionItemRules.IsExtensionRequest(type, status, deleted, due, current);
            predicate(request).Should().Be(expected, $"{type} {status} deleted={deleted} requested {due:yyyy-MM-dd HH:mm}");
            itemPredicate(item).Should().Be(expected);
            checkedCases++;
        }
        checkedCases.Should().BeGreaterThan(500);
    }

    // ── Office actions (AM-2) ────────────────────────────────────────────────

    private static readonly Guid Office = Guid.NewGuid(), SubWorkspace = Guid.NewGuid(), Outside = Guid.NewGuid();
    private static readonly Guid Root = Guid.NewGuid(), Child = Guid.NewGuid(), Elsewhere = Guid.NewGuid();

    private static OfficeScope Scope(params string[] creators) => new(
        Office, Root, new HashSet<Guid> { Root, Child }, new HashSet<Guid> { Office, SubWorkspace },
        new HashSet<string>(creators, StringComparer.OrdinalIgnoreCase));

    [Theory]
    [InlineData("vp", "office", null, null, true)]           // standalone in the office workspace
    [InlineData("vp", "sub", null, null, true)]              // standalone in a sub-workspace
    [InlineData("vp", "outside", null, null, false)]         // standalone outside the scope
    [InlineData("staff", "office", null, null, false)]       // created by someone who is not an office creator
    [InlineData(null, "office", null, null, false)]          // no creator
    [InlineData("vp", "outside", "project", "child", true)]  // project owned by a unit in the subtree
    [InlineData("vp", "outside", "project", "root", true)]
    [InlineData("vp", "outside", "project", "elsewhere", false)]
    [InlineData("vp", "outside", "project", null, false)]    // project without an owner, outside
    [InlineData("vp", "sub", "project", null, true)]         // project in a sub-workspace
    public void An_office_action_is_created_by_an_office_creator_inside_the_scope(
        string? creator, string workspace, string? project, string? owner, bool expected)
    {
        var ws = workspace switch { "office" => Office, "sub" => SubWorkspace, _ => Outside };
        Guid? ownerId = owner switch { "root" => Root, "child" => Child, "elsewhere" => Elsewhere, _ => null };
        Guid? projectId = project is null ? null : Guid.NewGuid();
        var scope = Scope("vp");

        OfficeActionRules.IsOfficeAction(creator, ws, projectId, ownerId, scope).Should().Be(expected);

        var item = new ActionItem
        {
            CreatedByUserId = creator, WorkspaceId = ws, ProjectId = projectId,
            Project = projectId is null ? null : new Project { Id = projectId.Value, WorkspaceId = ws, OwnerOrgUnitId = ownerId },
        };
        OfficeActionRules.Predicate(scope).Compile()(item).Should().Be(expected);
        if (projectId is not null)
            OfficeActionRules.ProjectPredicate(scope).Compile()(item.Project!).Should().Be(OfficeActionRules.ProjectInScope(ws, ownerId, scope));
    }

    [Fact]
    public void Office_actions_equal_their_predicate_over_the_matrix()
    {
        var scope = Scope("vp1", "vp2");
        var checkedCases = 0;
        foreach (var creator in new[] { "vp1", "vp2", "staff", null })
        foreach (var ws in new[] { Office, SubWorkspace, Outside })
        foreach (var hasProject in new[] { false, true })
        foreach (var owner in new Guid?[] { null, Root, Child, Elsewhere })
        {
            if (!hasProject && owner is not null) continue;
            var projectId = hasProject ? Guid.NewGuid() : (Guid?)null;
            var item = new ActionItem
            {
                CreatedByUserId = creator, WorkspaceId = ws, ProjectId = projectId,
                Project = projectId is null ? null : new Project { Id = projectId.Value, WorkspaceId = ws, OwnerOrgUnitId = owner },
            };
            OfficeActionRules.Predicate(scope).Compile()(item)
                .Should().Be(OfficeActionRules.IsOfficeAction(creator, ws, projectId, owner, scope),
                    $"creator {creator}, workspace {ws}, project {hasProject}, owner {owner}");
            checkedCases++;
        }
        checkedCases.Should().Be(4 * 3 * 5);
    }

    [Fact]
    public void A_scope_without_creators_matches_nothing()
    {
        var scope = Scope();
        OfficeActionRules.IsOfficeAction("vp", Office, null, null, scope).Should().BeFalse();
        OfficeActionRules.Predicate(scope).Compile()(new ActionItem { CreatedByUserId = "vp", WorkspaceId = Office }).Should().BeFalse();
    }
}
