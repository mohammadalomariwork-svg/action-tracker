using ActionTracker.Application.Features.Dashboard.Interfaces;
using ActionTracker.Application.Common;
using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.ActionItems.Services;
using ActionTracker.Application.Features.Calendars.Interfaces;
using ActionTracker.Application.Features.Milestones.Services;
using ActionTracker.Application.Features.Notifications;
using ActionTracker.Application.Features.ProjectPeople;
using ActionTracker.Application.Features.ProjectPeople.Interfaces;
using ActionTracker.Application.Features.ProjectPeople.Services;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Application.Features.Projects.Services;
using ActionTracker.Application.Helpers;
using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using ActionTracker.Tests.Unit.Tags;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Xunit;

namespace ActionTracker.Tests.Unit.ProjectPeople;

/// <summary>
/// WO-2026-11 P-2b on the EF model (InMemory): for every kind of person and record,
/// each response flag equals the decision of the guard behind the matching write —
/// <c>canWork</c> / <c>canDelete</c> on items (the delete itself, run on a fresh copy),
/// <c>canManage</c> / <c>canSubmit</c> on projects, <c>canManageSettings</c> on
/// workspaces — in a public and a private workspace. So the UI, which follows the
/// flags, never offers what the server refuses. Also the status-transition table
/// (fix 1) and the e-mail encoding (fix 7).
/// </summary>
public class OwnershipRuleTests
{
    // People. "Pub" = public workspace, "Priv" = private one.
    private const string WsAdmin = "u-wsadmin", Member = "u-member", Lead = "u-lead", AddPm = "u-addpm",
        Sponsor = "u-sponsor", Viewer = "u-viewer", Team = "u-team", Creator = "u-creator", Assignee = "u-assignee",
        SubAssignee = "u-subassignee", Outsider = "u-outsider", AdminRole = "u-adminrole", PmoHead = "u-pmohead",
        PmoAnalyst = "u-pmoanalyst", PrivAdmin = "u-privadmin", PrivMember = "u-privmember", PrivLead = "u-privlead",
        PrivTeam = "u-privteam",
        // WO-2026-16 SW-2: a division, its sub-workspace and a sibling department. Both = a direct member of the sub-workspace who is also an admin of the division.
        DivAdmin = "u-divadmin", DivMember = "u-divmember", DeptAdmin = "u-deptadmin", DeptMember = "u-deptmember", Both = "u-both";

    private static readonly string[] People =
    {
        WsAdmin, Member, Lead, AddPm, Sponsor, Viewer, Team, Creator, Assignee, SubAssignee, Outsider,
        AdminRole, PmoHead, PmoAnalyst, PrivAdmin, PrivMember, PrivLead, PrivTeam,
        DivAdmin, DivMember, DeptAdmin, DeptMember, Both,
    };

    private static readonly Guid Pub = Guid.NewGuid(), Priv = Guid.NewGuid(),
        DraftProject = Guid.NewGuid(), ActiveProject = Guid.NewGuid(), PrivProject = Guid.NewGuid(),
        ItemTeam = Guid.NewGuid(), ItemOther = Guid.NewGuid(), ItemActive = Guid.NewGuid(), ItemDeleted = Guid.NewGuid(),
        Standalone = Guid.NewGuid(), StandaloneDeleted = Guid.NewGuid(), PrivItem = Guid.NewGuid(), PrivStandalone = Guid.NewGuid(),
        SubOfStandalone = Guid.NewGuid();

    // WO-2026-16 SW-2: Sub and Sibling lie under Div; each holds a project with an item, and a standalone item (creator Creator, assignee Assignee).
    private static readonly Guid Div = Guid.NewGuid(), Sub = Guid.NewGuid(), Sibling = Guid.NewGuid();
    private static readonly Guid[] AllWorkspaces = { Pub, Priv, Div, Sub, Sibling };
    private static readonly Dictionary<Guid, (Guid Project, Guid Item, Guid Standalone, Guid Milestone)> InHierarchy =
        new[] { Div, Sub, Sibling }.ToDictionary(w => w, _ => (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()));

    // WO-2026-11 P-4: a project in every other status, each with an item, and milestones (empty / holding an item).
    private static readonly Guid OnHoldProject = Guid.NewGuid(), PendingProject = Guid.NewGuid(),
        CompletedProject = Guid.NewGuid(), CancelledProject = Guid.NewGuid(),
        ItemOnHold = Guid.NewGuid(), ItemPending = Guid.NewGuid(), ItemCompleted = Guid.NewGuid(), ItemCancelled = Guid.NewGuid(),
        ItemCompletedDeleted = Guid.NewGuid(), ItemInMilestone = Guid.NewGuid(),
        MsDraftEmpty = Guid.NewGuid(), MsDraftHeld = Guid.NewGuid(), MsActiveEmpty = Guid.NewGuid(), MsCompletedEmpty = Guid.NewGuid();

    private static readonly Guid[] LiveItems =
        { ItemTeam, ItemOther, ItemActive, Standalone, PrivItem, PrivStandalone, ItemOnHold, ItemPending, ItemCompleted, ItemCancelled, ItemInMilestone };
    private static readonly Guid[] DeletedItems = { ItemDeleted, StandaloneDeleted, ItemCompletedDeleted };

    private sealed class Ctx : IDisposable
    {
        public string? User;
        public readonly AppDbContext Db;

        public Ctx()
        {
            var currentUser = new Mock<ICurrentUserService>();
            currentUser.SetupGet(c => c.UserId).Returns(() => User);
            Db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options, currentUser.Object);
            Seed(Db);
        }

        /// <summary>A new context per user: roles and project-role ids are worked out once per context, as per request.</summary>
        public AppDbContext As(string? user)
        {
            User = user;
            Db.ChangeTracker.Clear();
            return Db;
        }

        public void Dispose() => Db.Dispose();
    }

    private static void Seed(AppDbContext db)
    {
        foreach (var id in People)
            db.Users.Add(new ApplicationUser { Id = id, UserName = id, Email = id + "@t", FirstName = id, LastName = "x", IsActive = true });
        TestRoles.Grant(db, AdminRole, AppRoles.Admin);
        TestRoles.Grant(db, PmoHead, AppRoles.PmoHead);
        TestRoles.Grant(db, PmoAnalyst, AppRoles.PmoAnalyst);
        // An Admin who is not part of the private workspace must not see it (P-2 stays).
        var pub = new Workspace { Id = Pub, Title = "Public", OrganizationUnit = "x" };
        pub.Admins.Add(new WorkspaceAdmin { WorkspaceId = Pub, AdminUserId = WsAdmin, AdminUserName = WsAdmin });
        foreach (var m in new[] { Member, Creator, Assignee, SubAssignee })
            pub.Members.Add(new WorkspaceMember { WorkspaceId = Pub, UserId = m, UserName = m });
        var priv = new Workspace { Id = Priv, Title = "Private", OrganizationUnit = "x", IsPrivate = true };
        priv.Admins.Add(new WorkspaceAdmin { WorkspaceId = Priv, AdminUserId = PrivAdmin, AdminUserName = PrivAdmin });
        priv.Members.Add(new WorkspaceMember { WorkspaceId = Priv, UserId = PrivMember, UserName = PrivMember });
        db.Workspaces.AddRange(pub, priv);

        var draft = Project(DraftProject, Pub, Lead, ProjectStatus.Draft);
        draft.Sponsors.Add(new ProjectSponsor { ProjectId = DraftProject, UserId = Sponsor });
        draft.People.Add(new ProjectMember { Id = Guid.NewGuid(), ProjectId = DraftProject, UserId = AddPm, Role = ProjectMemberRole.ProjectManager });
        draft.People.Add(new ProjectMember { Id = Guid.NewGuid(), ProjectId = DraftProject, UserId = Viewer, Role = ProjectMemberRole.Viewer });
        draft.People.Add(new ProjectMember { Id = Guid.NewGuid(), ProjectId = DraftProject, UserId = Team, Role = ProjectMemberRole.TeamMember });
        var active = Project(ActiveProject, Pub, Lead, ProjectStatus.Active);
        var privProject = Project(PrivProject, Priv, PrivLead, ProjectStatus.Draft);
        privProject.People.Add(new ProjectMember { Id = Guid.NewGuid(), ProjectId = PrivProject, UserId = PrivTeam, Role = ProjectMemberRole.TeamMember });
        db.Projects.AddRange(draft, active, privProject,
            Project(OnHoldProject, Pub, Lead, ProjectStatus.OnHold), Project(PendingProject, Pub, Lead, ProjectStatus.PendingApproval),
            Project(CompletedProject, Pub, Lead, ProjectStatus.Completed), Project(CancelledProject, Pub, Lead, ProjectStatus.Cancelled));
        db.Milestones.AddRange(
            Milestone(MsDraftEmpty, DraftProject), Milestone(MsDraftHeld, DraftProject),
            Milestone(MsActiveEmpty, ActiveProject), Milestone(MsCompletedEmpty, CompletedProject));

        db.ActionItems.AddRange(
            Item(ItemTeam, Pub, DraftProject, creator: null, Team),
            Item(ItemOther, Pub, DraftProject, creator: Creator, WsAdmin),
            Item(ItemActive, Pub, ActiveProject, creator: Creator, Assignee),
            Item(ItemDeleted, Pub, DraftProject, creator: Creator, Assignee, deleted: true),
            Item(Standalone, Pub, null, creator: Creator, Assignee),
            Item(StandaloneDeleted, Pub, null, creator: Creator, Assignee, deleted: true),
            Item(PrivItem, Priv, PrivProject, creator: PrivMember, PrivTeam),
            Item(PrivStandalone, Priv, null, creator: PrivMember, PrivMember),
            Item(ItemOnHold, Pub, OnHoldProject, creator: Creator, Assignee),
            Item(ItemPending, Pub, PendingProject, creator: Creator, Assignee),
            Item(ItemCompleted, Pub, CompletedProject, creator: Creator, Assignee),
            Item(ItemCancelled, Pub, CancelledProject, creator: Creator, Assignee),
            Item(ItemCompletedDeleted, Pub, CompletedProject, creator: Creator, Assignee, deleted: true),
            Item(ItemInMilestone, Pub, DraftProject, creator: Creator, Assignee, milestone: MsDraftHeld));
        var sub = new ActionItemSubItem { Id = SubOfStandalone, ActionItemId = Standalone, Title = "Sub", EndDate = new DateTime(2030, 6, 28) };
        sub.Assignees.Add(new ActionItemSubItemAssignee { SubItemId = SubOfStandalone, UserId = SubAssignee });
        db.ActionItemSubItems.Add(sub);

        foreach (var (id, title, admin, members) in new[]
                 {
                     (Div, "Division", DivAdmin, new[] { DivMember }), (Sub, "Department", DeptAdmin, new[] { DeptMember, Both }), (Sibling, "Sibling", WsAdmin, new[] { Member }),
                 })
        {
            var ws = new Workspace { Id = id, Title = title, OrganizationUnit = "x", ParentWorkspaceId = id == Div ? null : Div };
            ws.Admins.Add(new WorkspaceAdmin { WorkspaceId = id, AdminUserId = admin, AdminUserName = admin });
            if (id == Div) ws.Admins.Add(new WorkspaceAdmin { WorkspaceId = id, AdminUserId = Both, AdminUserName = Both });
            foreach (var m in members) ws.Members.Add(new WorkspaceMember { WorkspaceId = id, UserId = m, UserName = m });
            db.Workspaces.Add(ws);
            var (project, item, standalone, milestone) = InHierarchy[id];
            db.Projects.Add(Project(project, id, Lead, ProjectStatus.Active));
            db.Milestones.Add(Milestone(milestone, project));
            db.ActionItems.AddRange(Item(item, id, project, creator: Creator, Assignee), Item(standalone, id, null, creator: Creator, Assignee));
        }
        db.SaveChanges();
    }

    private static Project Project(Guid id, Guid ws, string lead, ProjectStatus status) => new()
    {
        Id = id, ProjectCode = "PRJ-" + id.ToString("N")[..6], Name = "P " + id.ToString("N")[..4], WorkspaceId = ws,
        ProjectType = ProjectType.Operational, Status = status, Priority = ActionPriority.Medium, ProjectManagerUserId = lead,
        PlannedStartDate = new DateTime(2030, 6, 3), PlannedEndDate = new DateTime(2030, 6, 28), CreatedAt = DateTime.UtcNow,
    };

    private static ActionItem Item(Guid id, Guid ws, Guid? project, string? creator, string assignee, bool deleted = false, Guid? milestone = null)
    {
        var item = new ActionItem
        {
            Id = id, ActionId = "ACT-" + id.ToString("N")[..6], Title = "Item", Description = "", WorkspaceId = ws, ProjectId = project,
            MilestoneId = milestone,
            IsStandalone = project == null, Status = ActionStatus.ToDo, Priority = ActionPriority.Medium, DueDate = new DateTime(2030, 6, 28),
            CreatedByUserId = creator, CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow, IsDeleted = deleted,
        };
        item.Assignees.Add(new ActionItemAssignee { ActionItemId = id, UserId = assignee });
        return item;
    }

    private static Milestone Milestone(Guid id, Guid project) => new()
    {
        Id = id, MilestoneCode = "MS-" + id.ToString("N")[..6], Name = "M " + id.ToString("N")[..4], ProjectId = project,
        SequenceOrder = 1, PlannedStartDate = new DateTime(2030, 6, 3), PlannedDueDate = new DateTime(2030, 6, 28), CreatedAt = DateTime.UtcNow,
    };

    private static ActionItemService ItemService(AppDbContext db) => new(
        db, NullLogger<ActionItemService>.Instance, Mock.Of<IEmailSender>(), Mock.Of<INotificationService>(),
        Options.Create(new AppSettings { FrontendBaseUrl = "http://localhost" }), WorkflowScope(),
        Mock.Of<IWorkCalendarService>(), TagTestHelpers.NewTagService(db), Mock.Of<IOfficeScopeService>());

    /// <summary>The standalone edit path resolves the workflow service from a scope (P-4 edits standalone items).</summary>
    private static IServiceScopeFactory WorkflowScope()
    {
        var provider = new Mock<IServiceProvider>();
        provider.Setup(p => p.GetService(typeof(ActionTracker.Application.Features.Workflow.Interfaces.IActionItemWorkflowService)))
            .Returns(Mock.Of<ActionTracker.Application.Features.Workflow.Interfaces.IActionItemWorkflowService>());
        var scope = new Mock<IServiceScope>();
        scope.SetupGet(s => s.ServiceProvider).Returns(provider.Object);
        var factory = new Mock<IServiceScopeFactory>();
        factory.Setup(f => f.CreateScope()).Returns(scope.Object);
        return factory.Object;
    }

    private static MilestoneService MilestoneSvc(AppDbContext db) => new(
        db, NullLogger<MilestoneService>.Instance, Mock.Of<IEmailSender>(), Mock.Of<INotificationService>(),
        Options.Create(new AppSettings { FrontendBaseUrl = "http://localhost" }), Mock.Of<IServiceScopeFactory>(),
        Mock.Of<IWorkCalendarService>());

    private static async Task<bool> Succeeds(Func<Task> act)
    {
        try { await act(); return true; }
        catch (ProjectAccessDeniedException) { return false; }
        catch (KeyNotFoundException) { return false; }
        catch (ArgumentException) { return false; }          // a rule refusal (400)
        catch (InvalidOperationException) { return false; }  // a closed project (409), a deleted parent project
    }

    private static async Task<List<ItemFacts>> VisibleFactsAsync(AppDbContext db, bool deleted)
    {
        var query = deleted
            ? db.ActionItems.IgnoreQueryFilters().Where(a => a.IsDeleted).WhereWorkspaceVisibleTo(db)
            : db.ActionItems.AsQueryable();
        return await query.AsNoTracking()
            .Select(a => new ItemFacts(a.Id, a.WorkspaceId, a.ProjectId, a.Assignees.Select(x => x.UserId).ToList(), a.IsDeleted, a.Status))
            .ToListAsync();
    }

    [Fact]
    public async Task Item_flags_equal_the_work_and_delete_guards_for_everyone()
    {
        var mismatches = new List<string>();
        foreach (var user in People)
        {
            using var ctx = new Ctx();
            var db = ctx.As(user);
            var access = new ProjectAccessService(db);
            var facts = await VisibleFactsAsync(db, deleted: false);
            facts.AddRange(await VisibleFactsAsync(db, deleted: true));
            var rights = await access.GetItemRightsAsync(facts);

            foreach (var f in facts)
            {
                if (!f.IsDeleted)
                {
                    var canWork = await access.CanWorkOnItemAsync(f.ItemId);
                    if (rights[f.ItemId].CanWork != canWork) mismatches.Add($"{user} work {Name(f.ItemId)}: flag {rights[f.ItemId].CanWork}, guard {canWork}");
                }

                // The real delete / restore, on a copy of the data of its own.
                using var copy = new Ctx();
                var cdb = copy.As(user);
                var service = ItemService(cdb);
                var did = await Succeeds(() => f.IsDeleted ? service.RestoreAsync(f.ItemId, default) : service.DeleteAsync(f.ItemId, default));
                if (rights[f.ItemId].CanDelete != did) mismatches.Add($"{user} {(f.IsDeleted ? "restore" : "delete")} {Name(f.ItemId)}: flag {rights[f.ItemId].CanDelete}, server {did}");
            }
        }
        mismatches.Should().BeEmpty();
    }

    [Fact]
    public async Task The_matrix_matches_the_approved_rights_table()
    {
        using var ctx = new Ctx();
        async Task<bool> Works(string user, Guid item, Guid? sub = null) =>
            await new ProjectAccessService(ctx.As(user)).CanWorkOnItemAsync(item, sub);
        async Task<bool> Manages(string user, Guid project) =>
            (await new ProjectAccessService(ctx.As(user)).GetAsync(project))?.CanManage == true;

        // Manage a project: lead / additional PM, workspace admins, Admin, PMO Head.
        foreach (var u in new[] { Lead, AddPm, WsAdmin, AdminRole, PmoHead }) (await Manages(u, DraftProject)).Should().BeTrue(u);
        foreach (var u in new[] { Member, Sponsor, Viewer, Team, Creator, Assignee, Outsider, PmoAnalyst }) (await Manages(u, DraftProject)).Should().BeFalse(u);

        // Work on a project item: its managers, its creator and assignees.
        foreach (var u in new[] { Lead, AddPm, WsAdmin, AdminRole, PmoHead, Creator }) (await Works(u, ItemOther)).Should().BeTrue(u);
        foreach (var u in new[] { Member, Sponsor, Viewer, Team, Assignee, Outsider, PmoAnalyst }) (await Works(u, ItemOther)).Should().BeFalse(u);
        (await Works(Team, ItemTeam)).Should().BeTrue("the team member is its assignee");

        // A standalone item: creator, assignees, workspace admins, the Admin role; a sub-item's assignee only for that sub-item.
        foreach (var u in new[] { Creator, Assignee, WsAdmin, AdminRole }) (await Works(u, Standalone)).Should().BeTrue(u);
        foreach (var u in new[] { Member, Lead, AddPm, PmoHead, PmoAnalyst, SubAssignee, Outsider }) (await Works(u, Standalone)).Should().BeFalse(u);
        (await Works(SubAssignee, Standalone, SubOfStandalone)).Should().BeTrue();

        // Private workspace: P-2 unchanged; an unlinked Admin does not see it.
        (await Works(PrivTeam, PrivItem)).Should().BeTrue();
        (await Works(PrivMember, PrivItem)).Should().BeTrue("the creator, seen at workspace level");
        (await Works(PrivAdmin, PrivItem)).Should().BeTrue();
        (await Works(AdminRole, PrivItem)).Should().BeFalse();
        (await new ProjectAccessService(ctx.As(AdminRole)).GetAsync(PrivProject)).Should().BeNull();
        (await Manages(PrivTeam, PrivProject)).Should().BeFalse();
        (await Manages(PrivLead, PrivProject)).Should().BeTrue();
    }

    [Fact]
    public async Task Project_and_workspace_flags_equal_their_guards()
    {
        var mismatches = new List<string>();
        foreach (var user in People)
        {
            using var ctx = new Ctx();
            var db = ctx.As(user);
            var access = new ProjectAccessService(db);
            var projects = await db.Projects.AsNoTracking()
                .Select(p => new ProjectFacts(p.Id, p.WorkspaceId, p.ProjectManagerUserId, p.Status)).ToListAsync();
            var many = await access.GetManyAsync(projects);
            foreach (var p in projects)
            {
                var single = await access.GetAsync(p.ProjectId);
                if (single == null) { mismatches.Add($"{user} sees {p.ProjectId} in the list but not by id"); continue; }
                if (many[p.ProjectId] != single) mismatches.Add($"{user} project {p.ProjectId}: batch {many[p.ProjectId]} vs single {single}");
                var guard = await Succeeds(() => access.EnsureCanManageAsync(p.ProjectId));
                if (many[p.ProjectId].CanManage != guard) mismatches.Add($"{user} manage {p.ProjectId}: flag {many[p.ProjectId].CanManage}, guard {guard}");
            }

            var workspaceIds = AllWorkspaces;
            var manageable = await access.GetManageableWorkspaceIdsAsync(workspaceIds);
            foreach (var ws in workspaceIds)
            {
                var guard = await Succeeds(() => access.EnsureCanManageWorkspaceAsync(ws));
                if (manageable.Contains(ws) != guard) mismatches.Add($"{user} settings {ws}: flag {manageable.Contains(ws)}, guard {guard}");
            }
        }
        mismatches.Should().BeEmpty();

        using var check = new Ctx();
        (await new ProjectAccessService(check.As(WsAdmin)).GetManageableWorkspaceIdsAsync(new[] { Pub, Priv })).Should().BeEquivalentTo(new[] { Pub });
        (await new ProjectAccessService(check.As(AdminRole)).GetManageableWorkspaceIdsAsync(new[] { Pub, Priv })).Should().BeEquivalentTo(new[] { Pub });
        (await new ProjectAccessService(check.As(PrivAdmin)).GetManageableWorkspaceIdsAsync(new[] { Pub, Priv })).Should().BeEquivalentTo(new[] { Priv });
        (await new ProjectAccessService(check.As(Member)).GetManageableWorkspaceIdsAsync(new[] { Pub, Priv })).Should().BeEmpty();
        (await new ProjectAccessService(check.As(PmoHead)).GetManageableWorkspaceIdsAsync(new[] { Pub, Priv })).Should().BeEmpty("B1: PMO Head does not change workspace settings");
    }

    /// <summary>WO-2026-16 SW-2b: <c>canCreateTopLevelWorkspace</c> equals its guard — the Admin and PMO Head roles, nobody else.</summary>
    [Fact]
    public void The_top_level_workspace_flag_equals_its_guard()
    {
        using var ctx = new Ctx();
        var may = new List<string>();
        foreach (var user in People)
        {
            var access = new ProjectAccessService(ctx.As(user));
            var refused = Record.Exception(access.EnsureCanCreateTopLevelWorkspace);
            (refused is null).Should().Be(access.CanCreateTopLevelWorkspace(), user);
            if (refused is null) may.Add(user);
            else refused.Should().BeOfType<ProjectAccessDeniedException>().Which.Message.Should().Be(ProjectAccessDeniedException.TopLevelWorkspaceRolesOnly);
        }
        may.Should().BeEquivalentTo(AdminRole, PmoHead);
        new ProjectAccessService(ctx.As(null)).CanCreateTopLevelWorkspace().Should().BeTrue("the system context");
    }

    /// <summary>WO-2026-16 SW-2b: who has which workspace in their list, for <c>inWorkspaceList</c> (that the routes agree: WorkspaceReadAccessIntegrationTests).</summary>
    [Fact]
    public async Task The_workspace_list_holds_what_was_decided()
    {
        using var ctx = new Ctx();
        async Task<IEnumerable<Guid>> List(string? user) => await new ProjectAccessService(ctx.As(user)).GetListedWorkspaceIdsAsync(AllWorkspaces);
        foreach (var user in new[] { AdminRole, PmoHead, PmoAnalyst }) (await List(user)).Should().BeEquivalentTo(new[] { Pub, Div, Sub, Sibling }, user);
        foreach (var user in new[] { DivAdmin, DivMember, Both }) (await List(user)).Should().BeEquivalentTo(new[] { Div, Sub, Sibling }, user);
        foreach (var user in new[] { DeptAdmin, DeptMember }) (await List(user)).Should().BeEquivalentTo(new[] { Sub }, user);
        foreach (var user in new[] { PrivAdmin, PrivMember }) (await List(user)).Should().BeEquivalentTo(new[] { Priv }, user);
        foreach (var user in new[] { Lead, AddPm, Sponsor, Viewer, Team, Outsider, PrivLead, PrivTeam }) (await List(user)).Should().BeEmpty(user);
        (await List(null)).Should().BeEquivalentTo(AllWorkspaces, "the system context");
    }

    /// <summary>
    /// WO-2026-16 SW-1: <c>canAddSubWorkspace</c> and <c>canChangeParent</c> equal their guards for everyone, on a
    /// workspace in every state the parent-link rules know.
    /// </summary>
    [Fact]
    public async Task The_parent_link_flags_equal_their_guards()
    {
        Guid division = Guid.NewGuid(), sub = Guid.NewGuid(), free = Guid.NewGuid(), inactive = Guid.NewGuid(),
            noUnit = Guid.NewGuid(), deletedUnit = Guid.NewGuid(), unit = Guid.NewGuid(), goneUnit = Guid.NewGuid();
        var ids = new[] { Pub, Priv, division, sub, free, inactive, noUnit, deletedUnit, Div, Sub, Sibling };

        using var ctx = new Ctx();
        var seed = ctx.As(null);
        seed.OrgUnits.AddRange(
            new OrgUnit { Id = unit, Name = "Unit", Level = 2, CreatedAt = DateTime.UtcNow },
            new OrgUnit { Id = goneUnit, Name = "Gone", Level = 2, CreatedAt = DateTime.UtcNow, IsDeleted = true });
        Workspace Ws(Guid id, Guid? orgUnit, bool active = true, Guid? parent = null)
        {
            var w = new Workspace { Id = id, Title = "SW-1", OrganizationUnit = "x", OrgUnitId = orgUnit, IsActive = active, ParentWorkspaceId = parent };
            w.Admins.Add(new WorkspaceAdmin { WorkspaceId = id, AdminUserId = WsAdmin, AdminUserName = WsAdmin });
            w.Members.Add(new WorkspaceMember { WorkspaceId = id, UserId = Member, UserName = Member });
            return w;
        }
        seed.Workspaces.AddRange(Ws(division, unit), Ws(sub, unit, parent: division), Ws(free, unit),
            Ws(inactive, unit, active: false), Ws(noUnit, null), Ws(deletedUnit, goneUnit));
        (await seed.Workspaces.SingleAsync(w => w.Id == Priv)).OrgUnitId = unit;
        await seed.SaveChangesAsync();

        var mismatches = new List<string>();
        foreach (var user in People)
        {
            var access = new ProjectAccessService(ctx.As(user));
            var rights = await access.GetWorkspaceParentRightsAsync(ids);
            foreach (var id in ids)
            {
                var flag = rights.GetValueOrDefault(id) ?? new WorkspaceParentRights(false, false);
                var canAdd = await Succeeds(() => access.EnsureCanAddSubWorkspaceAsync(id));
                if (flag.CanAddSubWorkspace != canAdd) mismatches.Add($"{user} add under {id}: flag {flag.CanAddSubWorkspace}, guard {canAdd}");
                // Could be set, or — when it has a parent — cleared.
                var canChange = await Succeeds(() => access.EnsureCanChangeParentAsync(id, clearing: id == sub || id == Sub || id == Sibling));
                if (flag.CanChangeParent != canChange) mismatches.Add($"{user} parent of {id}: flag {flag.CanChangeParent}, guard {canChange}");
            }
        }
        mismatches.Should().BeEmpty();

        async Task<Guid[]> Adds(string user) => (await new ProjectAccessService(ctx.As(user)).GetWorkspaceParentRightsAsync(ids))
            .Where(r => r.Value.CanAddSubWorkspace).Select(r => r.Key).ToArray();
        async Task<Guid[]> Changes(string user) => (await new ProjectAccessService(ctx.As(user)).GetWorkspaceParentRightsAsync(ids))
            .Where(r => r.Value.CanChangeParent).Select(r => r.Key).ToArray();
        (await Adds(WsAdmin)).Should().BeEquivalentTo(new[] { division, free }, "active, not private, top-level, with a unit");
        (await Adds(AdminRole)).Should().BeEquivalentTo(new[] { division, free });
        (await Changes(AdminRole)).Should().BeEquivalentTo(new[] { sub, free, inactive, Sub, Sibling }, "a division with sub-workspaces cannot become one");
        foreach (var user in new[] { WsAdmin, PrivAdmin, PmoHead, Member, Outsider }) (await Changes(user)).Should().BeEmpty("only the Admin role: " + user);
        foreach (var user in new[] { PrivAdmin, PmoHead, PmoAnalyst, Member, Lead, Outsider }) (await Adds(user)).Should().BeEmpty(user);
    }

    /// <summary>
    /// WO-2026-16 SW-2: the rights each person of a division and of a department has in the division, in the sub-workspace and in
    /// a sibling department — downward only; an inherited admin is an admin, an inherited member only reads. (That each flag
    /// equals its guard for the same people is checked by the tests that go through <see cref="People"/>.)
    /// </summary>
    [Fact]
    public async Task Division_and_department_rights_are_as_decided()
    {
        using var ctx = new Ctx();
        // What the person may do: S settings, M manage the project, W / D work on and delete the standalone item, w / d the project's, I / P create items / projects.
        async Task<string> Rights(string user, Guid ws)
        {
            var (project, item, standalone, _) = InHierarchy[ws];
            var access = new ProjectAccessService(ctx.As(user));
            var rights = await access.GetItemRightsAsync((await VisibleFactsAsync(ctx.Db, deleted: false)).Where(f => f.WorkspaceId == ws).ToList());
            var p = await access.GetAsync(project);
            return string.Concat(
                (await access.GetManageableWorkspaceIdsAsync(new[] { ws })).Contains(ws) ? "S" : "", p?.CanManage == true ? "M" : "",
                rights[standalone].CanWork ? "W" : "", rights[standalone].CanDelete ? "D" : "", rights[item].CanWork ? "w" : "", rights[item].CanDelete ? "d" : "",
                await access.CanCreateInWorkspaceAsync(ws, false) ? "I" : "", await access.CanCreateInWorkspaceAsync(ws, true) ? "P" : "");
        }

        const string admin = "SMWDwdIP", member = "IP", none = "";
        foreach (var (user, div, sub, sibling) in new[]
                 {
                     (DivAdmin, admin, admin, admin), (DivMember, member, none, none), (DeptAdmin, none, admin, none), (DeptMember, none, member, none),
                     (Both, admin, admin, admin), (Outsider, none, none, none), (WsAdmin, none, none, admin), (Member, none, none, member),
                 })
        {
            (await Rights(user, Div)).Should().Be(div, user + " in the division");
            (await Rights(user, Sub)).Should().Be(sub, user + " in the sub-workspace");
            (await Rights(user, Sibling)).Should().Be(sibling, user + " in the sibling");
        }

        // On the sub-workspace's Project Managers list: projects as anyone on that list, still no standalone item.
        ctx.As(null).WorkspaceProjectManagers.Add(new WorkspaceProjectManager { WorkspaceId = Sub, UserId = DivMember, UserName = DivMember });
        await ctx.Db.SaveChangesAsync();
        (await Rights(DivMember, Sub)).Should().Be("P");
        // The new admin of a division has the rights in its departments at once; without the link they are gone.
        ctx.As(null).WorkspaceAdmins.Add(new WorkspaceAdmin { WorkspaceId = Div, AdminUserId = DivMember, AdminUserName = DivMember });
        await ctx.Db.SaveChangesAsync();
        (await Rights(DivMember, Sub)).Should().Be(admin, "a member and an admin of the division: the admin counts");
        (await ctx.As(null).Workspaces.SingleAsync(w => w.Id == Sub)).ParentWorkspaceId = null;
        await ctx.Db.SaveChangesAsync();
        (await Rights(DivMember, Sub)).Should().Be("P");
        (await Rights(Both, Sub)).Should().Be(member, "what is left is their own membership");
    }

    [Fact]
    public async Task Submit_is_for_the_projects_PMs_and_the_Admin_role()
    {
        using var ctx = new Ctx();
        async Task<bool> CanSubmit(string user) => (await new ProjectAccessService(ctx.As(user)).GetAsync(DraftProject))?.CanSubmit == true;
        foreach (var u in new[] { Lead, AddPm, AdminRole }) (await CanSubmit(u)).Should().BeTrue(u);
        foreach (var u in new[] { WsAdmin, PmoHead, Member, Sponsor, Viewer, Team, Outsider }) (await CanSubmit(u)).Should().BeFalse(u);
    }

    [Fact]
    public async Task Direction_follows_B4()
    {
        using var ctx = new Ctx();
        async Task<bool> Can(string user, Guid item) => await new ProjectAccessService(ctx.As(user)).CanGiveDirectionAsync(item);

        foreach (var u in new[] { Creator, Lead, AddPm, WsAdmin, AdminRole, PmoHead }) (await Can(u, ItemOther)).Should().BeTrue(u);
        foreach (var u in new[] { Member, Viewer, Sponsor, Team, Outsider }) (await Can(u, ItemOther)).Should().BeFalse(u);
        (await Can(Team, ItemTeam)).Should().BeFalse("an assignee never gives direction");
        foreach (var u in new[] { Creator, WsAdmin, AdminRole }) (await Can(u, Standalone)).Should().BeTrue(u);
        foreach (var u in new[] { Assignee, SubAssignee, Member, Lead, PmoHead }) (await Can(u, Standalone)).Should().BeFalse(u);
        (await Can(PrivTeam, PrivItem)).Should().BeFalse("the private team member is its assignee, not its creator");
        (await Can(PrivLead, PrivItem)).Should().BeTrue();
    }

    [Fact]
    public async Task Creating_follows_B2()
    {
        using var ctx = new Ctx();
        async Task<bool> Can(string user, Guid ws, bool project)
        {
            var guard = await Succeeds(() => new ProjectAccessService(ctx.As(user)).EnsureCanCreateInWorkspaceAsync(ws, project));
            var flag = await new ProjectAccessService(ctx.As(user)).CanCreateInWorkspaceAsync(ws, project);
            flag.Should().Be(guard, $"the create flag equals the guard for {user} (project: {project})");
            // WO-2026-13 O-1: the batch (the add-in's target lists) decides the same, asked alone or with others.
            var alone = await new ProjectAccessService(ctx.As(user)).GetCreatableWorkspaceIdsAsync(new[] { ws }, project);
            var many = await new ProjectAccessService(ctx.As(user)).GetCreatableWorkspaceIdsAsync(new[] { Pub, Priv, Guid.NewGuid(), ws }, project);
            alone.Contains(ws).Should().Be(guard, $"the batch equals the guard for {user} (project: {project})");
            many.Contains(ws).Should().Be(guard, $"the batch of several equals the guard for {user} (project: {project})");
            alone.Should().BeSubsetOf(new[] { ws });
            return guard;
        }

        foreach (var u in new[] { WsAdmin, Member, Creator, AdminRole, PmoHead, PmoAnalyst })
        {
            (await Can(u, Pub, project: false)).Should().BeTrue(u);
            (await Can(u, Pub, project: true)).Should().BeTrue(u);
        }
        foreach (var u in new[] { Lead, Sponsor, Viewer, Team, Outsider }) (await Can(u, Pub, project: false)).Should().BeFalse(u);
        (await Can(AdminRole, Priv, project: false)).Should().BeFalse("a private workspace stays hidden");
        (await Can(PrivMember, Priv, project: false)).Should().BeTrue();

        // The Project Managers list allows projects only.
        ctx.Db.WorkspaceProjectManagers.Add(new WorkspaceProjectManager { WorkspaceId = Pub, UserId = Lead, UserName = Lead });
        await ctx.Db.SaveChangesAsync();
        (await Can(Lead, Pub, project: true)).Should().BeTrue();
        (await Can(Lead, Pub, project: false)).Should().BeFalse();
    }

    /// <summary>
    /// WO-2026-13 O-1: the batch behind the add-in's target lists, for every person and both
    /// workspaces in one call, equals the single-workspace guard — also with a private
    /// workspace's PM list and with the system context (every id).
    /// </summary>
    [Fact]
    public async Task The_create_batch_equals_the_guard_for_every_person_and_workspace()
    {
        using var ctx = new Ctx();
        ctx.Db.WorkspaceProjectManagers.AddRange(
            new WorkspaceProjectManager { WorkspaceId = Pub, UserId = Lead, UserName = Lead },
            new WorkspaceProjectManager { WorkspaceId = Priv, UserId = PrivLead, UserName = PrivLead });
        await ctx.Db.SaveChangesAsync();

        var checkedPairs = 0;
        foreach (var project in new[] { false, true })
        foreach (var user in People)
        {
            var batch = await new ProjectAccessService(ctx.As(user)).GetCreatableWorkspaceIdsAsync(AllWorkspaces, project);
            batch.Should().BeSubsetOf(AllWorkspaces);
            foreach (var ws in AllWorkspaces)
            {
                var guard = await Succeeds(() => new ProjectAccessService(ctx.As(user)).EnsureCanCreateInWorkspaceAsync(ws, project));
                batch.Contains(ws).Should().Be(guard, $"{user} in workspace {Array.IndexOf(AllWorkspaces, ws)} (project: {project})");
                checkedPairs++;
            }
        }
        checkedPairs.Should().Be(People.Length * AllWorkspaces.Length * 2);

        // The private workspace's PM list: projects there, never a standalone item; hidden to outsiders.
        (await new ProjectAccessService(ctx.As(PrivLead)).GetCreatableWorkspaceIdsAsync(new[] { Pub, Priv }, true)).Should().BeEmpty(
            "PrivLead is not a member of Priv: a PM-list entry alone does not show the workspace at workspace level");
        (await new ProjectAccessService(ctx.As(AdminRole)).GetCreatableWorkspaceIdsAsync(new[] { Pub, Priv }, false))
            .Should().BeEquivalentTo(new[] { Pub }, "the Admin role does not see a private workspace it is not part of");
        (await new ProjectAccessService(ctx.As(null)).GetCreatableWorkspaceIdsAsync(new[] { Pub, Priv }, true))
            .Should().BeEquivalentTo(new[] { Pub, Priv }, "the system context may create anywhere");
        (await new ProjectAccessService(ctx.As(Member)).GetCreatableWorkspaceIdsAsync(Array.Empty<Guid>(), false)).Should().BeEmpty();
    }

    // ── WO-2026-11 P-4: the flags that follow the project's status ───────────

    private static readonly DateTime P4Start = new(2030, 6, 3), P4End = new(2030, 6, 28);

    [Fact]
    public async Task P4_canManageItems_equals_the_real_milestone_and_project_item_creates_in_every_status()
    {
        var mismatches = new List<string>();
        foreach (var user in People)
        {
            using var ctx = new Ctx();
            var db = ctx.As(user);
            var projects = await db.Projects.AsNoTracking()
                .Select(p => new ProjectFacts(p.Id, p.WorkspaceId, p.ProjectManagerUserId, p.Status)).ToListAsync();
            var many = await new ProjectAccessService(db).GetManyAsync(projects);

            foreach (var p in projects)
            {
                using var copy1 = new Ctx();
                var milestone = await Succeeds(() => MilestoneSvc(copy1.As(user)).CreateAsync(p.ProjectId,
                    new() { Name = "New", SequenceOrder = 9, PlannedStartDate = P4Start, PlannedDueDate = P4End }, default));
                if (many[p.ProjectId].CanManageItems != milestone)
                    mismatches.Add($"{user} add milestone {Name(p.ProjectId)}: flag {many[p.ProjectId].CanManageItems}, server {milestone}");

                using var copy2 = new Ctx();
                var item = await Succeeds(() => ItemService(copy2.As(user)).CreateAsync(new()
                {
                    Title = "New", WorkspaceId = p.WorkspaceId, ProjectId = p.ProjectId, AssigneeIds = new() { user },
                    Priority = ActionPriority.Medium, Status = ActionStatus.ToDo, StartDate = P4Start, DueDate = P4End,
                }, user, default));
                if (many[p.ProjectId].CanManageItems != item)
                    mismatches.Add($"{user} add item {Name(p.ProjectId)}: flag {many[p.ProjectId].CanManageItems}, server {item}");
            }
        }
        mismatches.Should().BeEmpty();
    }

    [Fact]
    public async Task P4_canEdit_equals_the_real_edit_for_everyone()
    {
        var mismatches = new List<string>();
        foreach (var user in People)
        {
            using var ctx = new Ctx();
            var db = ctx.As(user);
            var facts = await VisibleFactsAsync(db, deleted: false);
            var rights = await new ProjectAccessService(db).GetItemRightsAsync(facts);

            foreach (var f in facts)
            {
                // A project item: closing it (the one edit a Cancelled project still takes);
                // a standalone one: a title change (closing it would go for approval).
                using var copy = new Ctx();
                var did = await Succeeds(() => ItemService(copy.As(user)).UpdateAsync(f.ItemId, f.ProjectId != null
                    ? new() { Id = f.ItemId, Status = ActionStatus.Cancelled }
                    : new() { Id = f.ItemId, Title = "Renamed" }, user, default));
                if (rights[f.ItemId].CanEdit != did)
                    mismatches.Add($"{user} edit {Name(f.ItemId)}: flag {rights[f.ItemId].CanEdit}, server {did}");
            }
        }
        mismatches.Should().BeEmpty();
    }

    [Fact]
    public async Task P4_milestone_canDelete_equals_the_real_delete_for_everyone()
    {
        var mismatches = new List<string>();
        foreach (var user in People)
        {
            using var ctx = new Ctx();
            var db = ctx.As(user);
            foreach (var projectId in await db.Projects.AsNoTracking().Select(p => p.Id).ToListAsync())
            {
                foreach (var m in await MilestoneSvc(db).GetByProjectAsync(projectId, default))
                {
                    using var copy = new Ctx();
                    var did = await Succeeds(() => MilestoneSvc(copy.As(user)).DeleteAsync(projectId, m.Id, default));
                    if (m.CanDelete != did) mismatches.Add($"{user} delete milestone {Name(m.Id)}: flag {m.CanDelete}, server {did}");
                }
            }
        }
        mismatches.Should().BeEmpty();
    }

    [Fact]
    public async Task P4_the_status_table_is_as_approved()
    {
        using var ctx = new Ctx();
        async Task<bool> ManagesItems(string user, Guid project) =>
            (await new ProjectAccessService(ctx.As(user)).GetAsync(project))?.CanManageItems == true;
        async Task<ItemRights> Rights(string user, Guid item)
        {
            var db = ctx.As(user);
            var facts = await VisibleFactsAsync(db, deleted: false);
            facts.AddRange(await VisibleFactsAsync(db, deleted: true));
            return (await new ProjectAccessService(db).GetItemRightsAsync(facts))[item];
        }

        // Open = Draft, Active, On Hold; closed = Pending Approval, Completed, Cancelled (D1).
        foreach (var u in new[] { Lead, WsAdmin, AdminRole, PmoHead })
        {
            foreach (var open in new[] { DraftProject, ActiveProject, OnHoldProject }) (await ManagesItems(u, open)).Should().BeTrue($"{u} {Name(open)}");
            foreach (var closed in new[] { PendingProject, CompletedProject, CancelledProject }) (await ManagesItems(u, closed)).Should().BeFalse($"{u} {Name(closed)}");
        }
        foreach (var u in new[] { Member, Sponsor, Viewer, Team, Creator, Assignee, Outsider, PmoAnalyst })
            (await ManagesItems(u, ActiveProject)).Should().BeFalse(u + " does not manage the project");

        // Delete on an open project — Active newly (AM-3) — never on a closed one; restore likewise.
        (await Rights(Lead, ItemActive)).CanDelete.Should().BeTrue("AM-3: an Active project's items can be deleted");
        (await Rights(Lead, ItemOnHold)).CanDelete.Should().BeTrue();
        (await Rights(Lead, ItemCompleted)).CanDelete.Should().BeFalse();
        (await Rights(Lead, ItemCompletedDeleted)).CanDelete.Should().BeFalse("no restore into a closed project");

        // Edit: the item's workers; closed projects only the closing on a Cancelled one (D1 b).
        (await Rights(Assignee, ItemActive)).CanEdit.Should().BeTrue();
        (await Rights(Assignee, ItemCancelled)).CanEdit.Should().BeTrue("an open item of a Cancelled project may be closed");
        (await Rights(Assignee, ItemCompleted)).CanEdit.Should().BeFalse();
        (await Rights(Assignee, ItemPending)).CanEdit.Should().BeFalse();
        (await Rights(Assignee, ItemCompleted)).CanWork.Should().BeTrue("updates, files and sub-items still follow canWork");
        (await Rights(Member, ItemActive)).CanEdit.Should().BeFalse("no link to the item");

        // P-4b: planned dates per caller — Draft: the item's workers; Active / On Hold: managers only.
        (await Rights(Assignee, ItemActive)).PlannedDatesFrozen.Should().BeTrue("an assignee who does not manage the project");
        (await Rights(Lead, ItemActive)).PlannedDatesFrozen.Should().BeFalse("the lead PM manages it");
        (await Rights(Creator, ItemOther)).PlannedDatesFrozen.Should().BeFalse("Draft: whoever may edit the item");
        (await Rights(Assignee, Standalone)).PlannedDatesFrozen.Should().BeFalse("standalone items are unchanged");
    }

    [Theory]
    [InlineData(ProjectStatus.Draft, new[] { ProjectStatus.Draft, ProjectStatus.Cancelled })]
    [InlineData(ProjectStatus.PendingApproval, new[] { ProjectStatus.PendingApproval })]
    [InlineData(ProjectStatus.Active, new[] { ProjectStatus.Active, ProjectStatus.OnHold, ProjectStatus.Completed, ProjectStatus.Cancelled })]
    [InlineData(ProjectStatus.OnHold, new[] { ProjectStatus.OnHold, ProjectStatus.Active, ProjectStatus.Completed, ProjectStatus.Cancelled })]
    [InlineData(ProjectStatus.Completed, new[] { ProjectStatus.Completed })]
    [InlineData(ProjectStatus.Cancelled, new[] { ProjectStatus.Cancelled })]
    public void A_plain_edit_may_make_only_these_status_changes(ProjectStatus from, ProjectStatus[] allowed)
    {
        ProjectStatusRules.AllowedTargets(from).Should().BeEquivalentTo(allowed);
        foreach (var to in Enum.GetValues<ProjectStatus>().Except(allowed))
            ProjectStatusRules.RefusalReason(from, to).Should().NotBeNullOrWhiteSpace($"{from} → {to}");
    }

    [Fact]
    public void Project_and_milestone_email_values_are_HTML_encoded()
    {
        var project = Project(Guid.NewGuid(), Pub, Lead, ProjectStatus.Draft);
        project.Name = "<b>Big</b> & co";
        project.Description = "\"quoted\"";
        project.Workspace = new Workspace { Title = "R&D <ws>" };
        var p = ProjectService.BuildProjectPlaceholders(project, "http://x");
        p["ProjectName"].Should().Be("&lt;b&gt;Big&lt;/b&gt; &amp; co");
        p["Description"].Should().Be("&quot;quoted&quot;");
        p["WorkspaceName"].Should().Be("R&amp;D &lt;ws&gt;");

        var m = MilestoneService.BuildMilestonePlaceholders(new Milestone { Id = Guid.NewGuid(), MilestoneCode = "M<1>", Name = "Go & <live>" }, project, "http://x");
        m["MilestoneName"].Should().Be("Go &amp; &lt;live&gt;");
        m["ProjectName"].Should().Be("&lt;b&gt;Big&lt;/b&gt; &amp; co");
        m["MilestoneCode"].Should().Be("M&lt;1&gt;");
    }

    private static readonly Dictionary<Guid, string> Names = new()
    {
        [ItemTeam] = "ItemTeam", [ItemOther] = "ItemOther", [ItemActive] = "ItemActive", [ItemDeleted] = "ItemDeleted",
        [Standalone] = "Standalone", [StandaloneDeleted] = "StandaloneDeleted", [PrivItem] = "PrivItem", [PrivStandalone] = "PrivStandalone",
        [ItemOnHold] = "ItemOnHold", [ItemPending] = "ItemPending", [ItemCompleted] = "ItemCompleted", [ItemCancelled] = "ItemCancelled",
        [ItemCompletedDeleted] = "ItemCompletedDeleted", [ItemInMilestone] = "ItemInMilestone",
        [DraftProject] = "DraftProject", [ActiveProject] = "ActiveProject", [PrivProject] = "PrivProject", [OnHoldProject] = "OnHoldProject",
        [PendingProject] = "PendingProject", [CompletedProject] = "CompletedProject", [CancelledProject] = "CancelledProject",
        [MsDraftEmpty] = "MsDraftEmpty", [MsDraftHeld] = "MsDraftHeld", [MsActiveEmpty] = "MsActiveEmpty", [MsCompletedEmpty] = "MsCompletedEmpty",
    };

    private static string Name(Guid id) => Names.TryGetValue(id, out var n) ? n : id.ToString();

    // ── WO-2026-11 P-4b: planned dates — every flag equals the real write, for every person and status ──

    private static readonly DateTime NewDue = new(2030, 6, 27), LaterEnd = new(2030, 7, 5), LaterStart = new(2030, 6, 4);

    private static ActionTracker.Infrastructure.Services.ActionItemWorkflowService WorkflowSvc(AppDbContext db) => new(
        db, Mock.Of<INotificationService>(), Mock.Of<IEmailSender>(),
        Options.Create(new AppSettings { FrontendBaseUrl = "http://localhost" }), WorkflowScope(),
        NullLogger<ActionTracker.Infrastructure.Services.ActionItemWorkflowService>.Instance, Mock.Of<IWorkCalendarService>());

    private static ProjectService ProjectSvc(AppDbContext db) => new(
        db, NullLogger<ProjectService>.Instance, Mock.Of<IEmailSender>(), Mock.Of<INotificationService>(),
        Options.Create(new AppSettings { FrontendBaseUrl = "http://localhost" }), WorkflowScope(), Mock.Of<IWorkCalendarService>(),
        Mock.Of<ActionTracker.Application.Features.ProjectClassifications.Interfaces.IProjectClassificationService>(),
        ProjectPeopleTestHelpers.NewPeopleService(db));

    [Fact]
    public async Task P4b_item_plannedDatesFrozen_equals_the_real_planned_date_change_for_everyone_in_every_status()
    {
        var mismatches = new List<string>();
        foreach (var user in People)
        {
            using var ctx = new Ctx();
            var db = ctx.As(user);
            var facts = await VisibleFactsAsync(db, deleted: false);
            var rights = await new ProjectAccessService(db).GetItemRightsAsync(facts);
            foreach (var f in facts)
            {
                if (f.ProjectId == null)
                {
                    // Standalone items are unchanged: never "frozen" (a date edit becomes a request).
                    if (rights[f.ItemId].PlannedDatesFrozen) mismatches.Add($"{user} standalone {Name(f.ItemId)} frozen");
                    continue;
                }
                using var copy = new Ctx();
                var did = await Succeeds(() => ItemService(copy.As(user)).UpdateAsync(
                    f.ItemId, new() { Id = f.ItemId, DueDate = NewDue }, user, default));
                if (rights[f.ItemId].PlannedDatesFrozen == did)
                    mismatches.Add($"{user} planned dates {Name(f.ItemId)}: frozen {rights[f.ItemId].PlannedDatesFrozen}, server changed {did}");
            }
        }
        mismatches.Should().BeEmpty();
    }

    [Fact]
    public async Task P4b_item_canRequestDateChange_equals_the_real_request_for_everyone_in_every_status()
    {
        var mismatches = new List<string>();
        foreach (var user in People)
        {
            using var ctx = new Ctx();
            var db = ctx.As(user);
            var facts = await VisibleFactsAsync(db, deleted: false);
            facts.AddRange(await VisibleFactsAsync(db, deleted: true));
            var rights = await new ProjectAccessService(db).GetItemRightsAsync(facts);
            foreach (var f in facts)
            {
                using var copy = new Ctx();
                var did = await Succeeds(() => WorkflowSvc(copy.As(user)).CreateDateChangeRequestAsync(
                    new() { ActionItemId = f.ItemId, NewDueDate = NewDue, Reason = "r" }, user));
                if (rights[f.ItemId].CanRequestDateChange != did)
                    mismatches.Add($"{user} request {Name(f.ItemId)}: flag {rights[f.ItemId].CanRequestDateChange}, server {did}");
            }
        }
        mismatches.Should().BeEmpty();

        // A pending request turns the flag off (the request guard refuses a second one).
        using var c = new Ctx();
        await WorkflowSvc(c.As(Assignee)).CreateDateChangeRequestAsync(new() { ActionItemId = ItemActive, NewDueDate = NewDue, Reason = "r" }, Assignee);
        var again = await new ProjectAccessService(c.As(Assignee)).GetItemRightsAsync(await VisibleFactsAsync(c.As(Assignee), deleted: false));
        again[ItemActive].CanRequestDateChange.Should().BeFalse();
    }

    [Fact]
    public async Task P4b_project_plannedDatesFrozen_equals_the_real_project_and_milestone_date_changes_for_everyone_in_every_status()
    {
        var mismatches = new List<string>();
        foreach (var user in People)
        {
            using var ctx = new Ctx();
            var db = ctx.As(user);
            foreach (var projectId in await db.Projects.AsNoTracking().Select(p => p.Id).ToListAsync())
            {
                var dto = (await ProjectSvc(ctx.As(user)).GetByIdAsync(projectId, default))!;

                using (var copy = new Ctx())
                {
                    var cdb = copy.As(user);
                    var put = new ActionTracker.Application.Features.Projects.DTOs.ProjectUpdateDto
                    {
                        Name = dto.Name, ProjectType = dto.ProjectType, Status = dto.Status, Priority = dto.Priority,
                        ProjectManagerUserId = dto.ProjectManagerUserId,
                        SponsorUserIds = dto.Sponsors.Count > 0 ? dto.Sponsors.Select(s => s.UserId).ToList() : new List<string> { Sponsor },
                        PlannedStartDate = dto.PlannedStartDate, PlannedEndDate = LaterEnd,
                    };
                    var did = await Succeeds(() => ProjectSvc(cdb).UpdateAsync(projectId, put, default));
                    if (dto.PlannedDatesFrozen == did)
                        mismatches.Add($"{user} project dates {Name(projectId)}: frozen {dto.PlannedDatesFrozen}, server changed {did}");
                }

                foreach (var m in await MilestoneSvc(ctx.As(user)).GetByProjectAsync(projectId, default))
                {
                    using var copy = new Ctx();
                    var did = await Succeeds(() => MilestoneSvc(copy.As(user)).UpdateAsync(projectId, m.Id, new()
                    {
                        Name = m.Name, SequenceOrder = m.SequenceOrder, Phase = m.Phase, PlannedStartDate = LaterStart,
                        PlannedDueDate = m.PlannedDueDate, Status = m.Status, CompletionPercentage = m.CompletionPercentage,
                    }, default));
                    if (dto.PlannedDatesFrozen == did)
                        mismatches.Add($"{user} milestone dates {Name(m.Id)}: frozen {dto.PlannedDatesFrozen}, server changed {did}");
                }
            }
        }
        mismatches.Should().BeEmpty();
    }
    // ── WO-2026-12 F-2: status updates — canRequestStatusUpdate and canWrite equal the real request / write ──

    private static ActionTracker.Application.Features.ProjectStatusUpdates.Services.ProjectStatusUpdateService StatusUpdateSvc(AppDbContext db) => new(
        db, Mock.Of<IWorkCalendarService>(), new ActionTracker.Infrastructure.Services.StatusUpdateRequestRecorder(db),
        Mock.Of<IServiceScopeFactory>(), NullLogger<ActionTracker.Application.Features.ProjectStatusUpdates.Services.ProjectStatusUpdateService>.Instance,
        Options.Create(new ActionTracker.Application.Features.Dashboards.Widgets.PortfolioOptions()));

    [Fact]
    public async Task F2_canRequestStatusUpdate_and_canWrite_equal_the_real_request_and_write_for_everyone_in_every_status()
    {
        var mismatches = new List<string>();
        var nobodyToAsk = new List<string>();
        foreach (var user in People)
        {
            using var ctx = new Ctx();
            var db = ctx.As(user);
            var projects = await db.Projects.AsNoTracking()
                .Select(p => new ProjectFacts(p.Id, p.WorkspaceId, p.ProjectManagerUserId, p.Status)).ToListAsync();
            var many = await new ProjectAccessService(db).GetManyAsync(projects);
            foreach (var p in projects)
            {
                // The same flags on the project response and on the status-update state.
                var dto = (await ProjectSvc(ctx.As(user)).GetByIdAsync(p.ProjectId, default))!;
                if (dto.CanRequestStatusUpdate != many[p.ProjectId].CanRequestStatusUpdate)
                    mismatches.Add($"{user} {Name(p.ProjectId)}: project response {dto.CanRequestStatusUpdate}, access {many[p.ProjectId].CanRequestStatusUpdate}");
                var state = await StatusUpdateSvc(ctx.As(user)).GetLatestAsync(p.ProjectId);
                if (state.CanRequestStatusUpdate != dto.CanRequestStatusUpdate || state.CanWrite != dto.CanManage)
                    mismatches.Add($"{user} {Name(p.ProjectId)}: state request {state.CanRequestStatusUpdate} / write {state.CanWrite}, project {dto.CanRequestStatusUpdate} / {dto.CanManage}");

                bool asked;
                using (var copy = new Ctx())
                {
                    try
                    {
                        await StatusUpdateSvc(copy.As(user)).RequestAsync(p.ProjectId, user);
                        asked = true;
                    }
                    catch (ActionTracker.Application.Features.ProjectStatusUpdates.ProjectStatusUpdateConflictException ex)
                        when (ex.Message == ActionTracker.Application.Features.ProjectStatusUpdates.ProjectStatusUpdateConflictException.NobodyToAsk)
                    {
                        // The right is there; the project has nobody else to ask (a state, like the 24-hour window).
                        nobodyToAsk.Add($"{user} {Name(p.ProjectId)}");
                        asked = true;
                    }
                    catch (Exception ex) when (ex is ProjectAccessDeniedException or KeyNotFoundException or InvalidOperationException)
                    {
                        asked = false;
                    }
                }
                if (many[p.ProjectId].CanRequestStatusUpdate != asked)
                    mismatches.Add($"{user} request {Name(p.ProjectId)}: flag {many[p.ProjectId].CanRequestStatusUpdate}, server {asked}");

                using (var copy = new Ctx())
                {
                    var wrote = await Succeeds(() => StatusUpdateSvc(copy.As(user)).CreateAsync(p.ProjectId,
                        new() { ReportDate = DateTime.UtcNow.Date, Done = "d" }, user));
                    if (many[p.ProjectId].CanManage != wrote)
                        mismatches.Add($"{user} write {Name(p.ProjectId)}: canWrite {many[p.ProjectId].CanManage}, server {wrote}");
                }
            }
        }
        mismatches.Should().BeEmpty();
        // Only the lead PM of a project without another PM has nobody to ask.
        nobodyToAsk.Should().OnlyContain(s => s.StartsWith(Lead + " ") || s.StartsWith(PrivLead + " "));

        // The approved table on the Active project: sponsors, viewers and managers; Admin and PMO Head through managing.
        using var check = new Ctx();
        async Task<bool> CanAsk(string u) => (await new ProjectAccessService(check.As(u)).GetAsync(ActiveProject))?.CanRequestStatusUpdate == true;
        foreach (var u in new[] { Lead, WsAdmin, AdminRole, PmoHead }) (await CanAsk(u)).Should().BeTrue(u);
        foreach (var u in new[] { Member, Creator, Assignee, Outsider, PmoAnalyst, PrivAdmin }) (await CanAsk(u)).Should().BeFalse(u);
        async Task<bool> CanAskDraft(string u) => (await new ProjectAccessService(check.As(u)).GetAsync(DraftProject))?.CanRequestStatusUpdate == true;
        foreach (var u in new[] { Lead, AddPm, Sponsor, Viewer, Team, AdminRole }) (await CanAskDraft(u)).Should().BeFalse(u + " (Draft is not watched)");
    }

    // ── WO-2026-12 F-3: decisions — every flag equals the real write, for every person and project status ──

    private static readonly Guid[] F3Projects =
        { DraftProject, ActiveProject, PrivProject, OnHoldProject, PendingProject, CompletedProject, CancelledProject,
          InHierarchy[Div].Project, InHierarchy[Sub].Project, InHierarchy[Sibling].Project };

    /// <summary>Per project: a pending decision, a deleted pending one and a decided one (fixed ids, so every copy matches).</summary>
    private static readonly Dictionary<Guid, (Guid Pending, Guid Deleted, Guid Decided)> F3 =
        F3Projects.ToDictionary(p => p, _ => (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid()));

    /// <summary>The decision owner: a member of the public workspace; on the private project its team member.</summary>
    private static string F3Owner(Guid project) => project == PrivProject ? PrivTeam : Member;
    private static string F3Lead(Guid project) => project == PrivProject ? PrivLead : Lead;

    private static Ctx DecisionWorld()
    {
        var c = new Ctx();
        var db = c.As(null);
        foreach (var p in F3Projects)
        {
            var (pending, deleted, decided) = F3[p];
            db.ProjectDecisions.AddRange(
                F3Decision(pending, p, "DEC-001", ProjectDecisionStatus.Pending, deleted: false),
                F3Decision(deleted, p, "DEC-002", ProjectDecisionStatus.Pending, deleted: true),
                F3Decision(decided, p, "DEC-003", ProjectDecisionStatus.Decided, deleted: false));
        }
        db.SaveChanges();
        db.ChangeTracker.Clear();
        return c;
    }

    private static ProjectDecision F3Decision(Guid id, Guid project, string code, ProjectDecisionStatus status, bool deleted) => new()
    {
        Id = id, ProjectId = project, DecisionCode = code, Title = "Decision " + code, DecisionOwnerUserId = F3Owner(project),
        Status = status, RaisedByUserId = F3Lead(project), RaisedAt = DateTime.UtcNow, CreatedAt = DateTime.UtcNow, IsDeleted = deleted,
        DecisionText = status == ProjectDecisionStatus.Decided ? "Decided" : null,
        DecidedByUserId = status == ProjectDecisionStatus.Decided ? F3Owner(project) : null,
        DecidedAt = status == ProjectDecisionStatus.Decided ? DateTime.UtcNow : null,
    };

    private static ActionTracker.Application.Features.ProjectDecisions.Services.ProjectDecisionService DecisionSvc(AppDbContext db) => new(
        db, Mock.Of<IWorkCalendarService>(), Mock.Of<IServiceScopeFactory>(),
        NullLogger<ActionTracker.Application.Features.ProjectDecisions.Services.ProjectDecisionService>.Instance,
        Options.Create(new ActionTracker.Application.Features.Dashboards.Widgets.PortfolioOptions()));

    [Fact]
    public async Task F3_decision_flags_equal_the_real_raise_edit_delete_withdraw_decide_and_restore_for_everyone_in_every_status()
    {
        var mismatches = new List<string>();
        var compared = 0;
        foreach (var user in People)
        {
            using var ctx = DecisionWorld();
            var projects = await ctx.As(user).Projects.AsNoTracking().Select(p => p.Id).ToListAsync();
            foreach (var projectId in projects)
            {
                var (pendingId, deletedId, decidedId) = F3[projectId];
                var list = await DecisionSvc(ctx.As(user)).GetListAsync(projectId, null, false);
                var pending = list.Items.Single(i => i.Id == pendingId);
                var decided = list.Items.Single(i => i.Id == decidedId);
                bool restoreFlag;
                try
                {
                    restoreFlag = (await DecisionSvc(ctx.As(user)).GetListAsync(projectId, null, true)).Items.Single(i => i.Id == deletedId).CanRestore;
                }
                catch (ProjectAccessDeniedException)
                {
                    restoreFlag = false;   // the deleted list itself is for managers only
                }

                async Task Compare(string what, bool flag, Func<AppDbContext, Task> act)
                {
                    using var copy = DecisionWorld();
                    var did = await Succeeds(() => act(copy.As(user)));
                    compared++;
                    if (flag != did) mismatches.Add($"{user} {what} {Name(projectId)}: flag {flag}, server {did}");
                }

                await Compare("raise", list.CanRaise, db => DecisionSvc(db).CreateAsync(projectId,
                    new() { Title = "New", DecisionOwnerUserId = F3Lead(projectId) }, user));
                await Compare("edit", pending.CanManage, db => DecisionSvc(db).UpdateAsync(projectId, pendingId,
                    new() { Title = "Edited", DecisionOwnerUserId = pending.DecisionOwnerUserId }, user));
                await Compare("delete", pending.CanManage, db => DecisionSvc(db).DeleteAsync(projectId, pendingId, user));
                await Compare("withdraw", pending.CanWithdraw, db => DecisionSvc(db).WithdrawAsync(projectId, pendingId, user));
                await Compare("decide", pending.CanDecide, db => DecisionSvc(db).DecideAsync(projectId, pendingId, new() { DecisionText = "Yes" }, user));
                await Compare("restore", restoreFlag, db => DecisionSvc(db).RestoreAsync(projectId, deletedId, user));

                // A decided decision: no flag, and every write refused (409 for every role).
                if (decided.CanManage || decided.CanWithdraw || decided.CanDecide || decided.CanRestore)
                    mismatches.Add($"{user} decided {Name(projectId)}: a flag is set");
                await Compare("edit decided", false, db => DecisionSvc(db).UpdateAsync(projectId, decidedId,
                    new() { Title = "Edited", DecisionOwnerUserId = decided.DecisionOwnerUserId }, user));
                await Compare("decide decided", false, db => DecisionSvc(db).DecideAsync(projectId, decidedId, new() { DecisionText = "Again" }, user));
                await Compare("withdraw decided", false, db => DecisionSvc(db).WithdrawAsync(projectId, decidedId, user));
                await Compare("delete decided", false, db => DecisionSvc(db).DeleteAsync(projectId, decidedId, user));
            }
        }
        mismatches.Should().BeEmpty();
        compared.Should().BeGreaterThan(1000);

        // The approved table on the Draft project (acceptance 2 and 3).
        using var check = DecisionWorld();
        async Task<bool> CanRaise(string u) => (await DecisionSvc(check.As(u)).GetListAsync(DraftProject, null, false)).CanRaise;
        async Task<bool> CanDecide(string u) =>
            (await DecisionSvc(check.As(u)).GetAsync(DraftProject, F3[DraftProject].Pending)).CanDecide;
        foreach (var u in new[] { Lead, AddPm, WsAdmin, AdminRole, PmoHead }) (await CanRaise(u)).Should().BeTrue(u);
        foreach (var u in new[] { Team, Viewer, Sponsor, Member, Creator, Assignee, Outsider, PmoAnalyst }) (await CanRaise(u)).Should().BeFalse(u);
        foreach (var u in new[] { Sponsor, Member, AdminRole }) (await CanDecide(u)).Should().BeTrue(u);
        foreach (var u in new[] { Lead, AddPm, WsAdmin, PmoHead, PmoAnalyst, Viewer, Team, Outsider }) (await CanDecide(u)).Should().BeFalse(u);
    }

    // ── WO-2026-12 F-4: dependencies — every flag equals the real write, for every person and project status ──

    private static readonly Guid[] F4Projects =
        { DraftProject, ActiveProject, PrivProject, OnHoldProject, PendingProject, CompletedProject, CancelledProject,
          InHierarchy[Div].Project, InHierarchy[Sub].Project, InHierarchy[Sibling].Project };

    /// <summary>
    /// Three public Active projects that are never a subject here: FeedA is the predecessor of every
    /// create, FeedB the predecessor of a stored dependency on each project, FeedC (led by Creator) the
    /// successor of a stored dependency on each — so a row's delete right is on the other project.
    /// </summary>
    private static readonly Guid FeedA = Guid.NewGuid(), FeedB = Guid.NewGuid(), FeedC = Guid.NewGuid();

    private static readonly Dictionary<Guid, (Guid Needs, Guid NeededBy)> F4 =
        F4Projects.ToDictionary(p => p, _ => (Guid.NewGuid(), Guid.NewGuid()));

    private static Ctx DependencyWorld()
    {
        var c = new Ctx();
        var db = c.As(null);
        db.Projects.AddRange(Project(FeedA, Pub, Lead, ProjectStatus.Active), Project(FeedB, Pub, Lead, ProjectStatus.Active),
            Project(FeedC, Pub, Creator, ProjectStatus.Active));
        foreach (var p in F4Projects)
        {
            var (needs, neededBy) = F4[p];
            db.ProjectDependencies.AddRange(
                new ProjectDependency { Id = needs, PredecessorProjectId = FeedB, SuccessorProjectId = p, CreatedByUserId = Lead, CreatedAt = DateTime.UtcNow },
                new ProjectDependency { Id = neededBy, PredecessorProjectId = p, SuccessorProjectId = FeedC, CreatedByUserId = Lead, CreatedAt = DateTime.UtcNow });
        }
        db.SaveChanges();
        db.ChangeTracker.Clear();
        return c;
    }

    private static ActionTracker.Application.Features.ProjectDependencies.Services.ProjectDependencyService DependencySvc(AppDbContext db)
    {
        var calendars = new Mock<IWorkCalendarService>();
        calendars.Setup(x => x.GetForWorkspaceAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ActionTracker.Tests.Unit.ProjectDependencies.ProjectDependencyServiceTests.MonToFri());
        return new(db, calendars.Object, Mock.Of<IWorkspaceAccessResolver>(),
            new ActionTracker.Infrastructure.Services.ProjectDependencyWriteLock(db),
            NullLogger<ActionTracker.Application.Features.ProjectDependencies.Services.ProjectDependencyService>.Instance);
    }

    [Fact]
    public async Task F4_dependency_flags_equal_the_real_add_and_delete_for_everyone_in_every_status()
    {
        var mismatches = new List<string>();
        var compared = 0;
        foreach (var user in People)
        {
            using var ctx = DependencyWorld();
            var projects = (await ctx.As(user).Projects.AsNoTracking().Select(p => p.Id).ToListAsync())
                .Where(F4Projects.Contains).ToList();
            foreach (var projectId in projects)
            {
                var list = await DependencySvc(ctx.As(user)).GetListAsync(projectId);
                var rows = list.Needs.Concat(list.NeededBy).Concat(list.Inside).ToList();
                if (rows.Select(r => r.Id).OrderBy(x => x).SequenceEqual(new[] { F4[projectId].Needs, F4[projectId].NeededBy }.OrderBy(x => x)) is false)
                    mismatches.Add($"{user} {Name(projectId)}: rows {string.Join(",", rows.Select(r => r.Id))}");

                async Task Compare(string what, bool flag, Func<AppDbContext, Task> act)
                {
                    using var copy = DependencyWorld();
                    var did = await Succeeds(() => act(copy.As(user)));
                    compared++;
                    if (flag != did) mismatches.Add($"{user} {what} {Name(projectId)}: flag {flag}, server {did}");
                }

                await Compare("add", list.CanAdd, db => DependencySvc(db).CreateAsync(projectId,
                    new() { PredecessorProjectId = FeedA }, user));
                foreach (var row in rows)
                    await Compare(row.Successor.ProjectId == projectId ? "delete needs" : "delete needed-by", row.CanDelete,
                        db => DependencySvc(db).DeleteAsync(projectId, row.Id, user));
            }
        }
        mismatches.Should().BeEmpty();
        compared.Should().BeGreaterThan(250);

        // The approved table on the Active project (owner's carry-over: like milestones — managers, open project).
        using var check = DependencyWorld();
        async Task<bool> CanAdd(string u, Guid p) => (await DependencySvc(check.As(u)).GetListAsync(p)).CanAdd;
        foreach (var u in new[] { Lead, AddPm, WsAdmin, AdminRole, PmoHead }) (await CanAdd(u, DraftProject)).Should().BeTrue(u);
        foreach (var u in new[] { Lead, WsAdmin, AdminRole, PmoHead })
        {
            (await CanAdd(u, ActiveProject)).Should().BeTrue(u);
            (await CanAdd(u, OnHoldProject)).Should().BeTrue(u);
            foreach (var closed in new[] { PendingProject, CompletedProject, CancelledProject }) (await CanAdd(u, closed)).Should().BeFalse(u);
        }
        foreach (var u in new[] { Team, Viewer, Sponsor, Member, Creator, Assignee, Outsider, PmoAnalyst, PrivLead, PrivAdmin })
            (await CanAdd(u, DraftProject)).Should().BeFalse(u);
        // Creator leads FeedC: may delete "FeedC needs Draft" from Draft's page, not "Draft needs FeedB".
        var fromDraft = await DependencySvc(check.As(Creator)).GetListAsync(DraftProject);
        fromDraft.NeededBy.Single().CanDelete.Should().BeTrue();
        fromDraft.Needs.Single().CanDelete.Should().BeFalse();
    }
}
