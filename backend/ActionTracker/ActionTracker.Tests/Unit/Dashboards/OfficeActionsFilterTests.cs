using ActionTracker.Application.Common;
using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Application.Features.ActionItems.Services;
using ActionTracker.Application.Features.Calendars.Services;
using ActionTracker.Application.Features.Dashboard;
using ActionTracker.Application.Features.Dashboard.Services;
using ActionTracker.Application.Features.Notifications;
using ActionTracker.Application.Features.Workflow.Interfaces;
using ActionTracker.Application.Helpers;
using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using ActionTracker.Infrastructure.Services;
using ActionTracker.Tests.Unit.Tags;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;

namespace ActionTracker.Tests.Unit.Dashboards;

/// <summary>
/// WO-2026-12 F-5 (AM-1 / AM-2) — the office scope (<see cref="OfficeScopeService"/>) and the
/// list filter <c>createdByOfficeOf</c> through <see cref="ActionItemService"/>: an office action is
/// created by someone who holds the VP role now and is an admin or member of the office workspace,
/// and lies in the office workspace, a sub-workspace (a workspace whose org unit is in the office
/// unit's subtree) or a project owned by a unit of that subtree. The filter only narrows the list the
/// caller already has.
/// </summary>
public class OfficeActionsFilterTests : IDisposable
{
    private const string Vp        = "user-vp";          // VP, member of the office workspace
    private const string VpAdmin   = "user-vp-admin";    // VP, admin of the office workspace
    private const string VpOutside = "user-vp-outside";  // VP, member of another workspace only
    private const string Staff     = "user-staff";       // member of the office workspace, not a VP
    private const string Caller    = "user-caller";      // reads the lists

    private readonly AppDbContext _db;
    private string? _currentUserId = Caller;
    private List<Guid>? _visible;                         // null = privileged (every workspace)

    private readonly Guid _root = Guid.NewGuid(), _child = Guid.NewGuid(), _grandchild = Guid.NewGuid();
    private readonly Guid _deletedChild = Guid.NewGuid(), _elsewhere = Guid.NewGuid();
    private readonly Guid _office = Guid.NewGuid(), _sub = Guid.NewGuid(), _subDeep = Guid.NewGuid();
    private readonly Guid _underDeleted = Guid.NewGuid(), _other = Guid.NewGuid(), _noUnitOffice = Guid.NewGuid();
    private readonly Guid _privateSub = Guid.NewGuid(), _privateOffice = Guid.NewGuid();
    private readonly Guid _ownedProject = Guid.NewGuid(), _unownedProject = Guid.NewGuid();

    public OfficeActionsFilterTests()
    {
        var currentUser = new Mock<ICurrentUserService>();
        currentUser.SetupGet(c => c.UserId).Returns(() => _currentUserId);
        _db = new AppDbContext(
            new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options,
            currentUser.Object);

        foreach (var id in new[] { Vp, VpAdmin, VpOutside, Staff, Caller })
            _db.Users.Add(new ApplicationUser { Id = id, UserName = id, Email = id + "@t", FirstName = id, LastName = "X", IsActive = true, CreatedAt = DateTime.UtcNow });

        _db.OrgUnits.AddRange(
            new OrgUnit { Id = _root, Name = "Office of the VP", Level = 2 },
            new OrgUnit { Id = _child, Name = "Department", Level = 3, ParentId = _root },
            new OrgUnit { Id = _grandchild, Name = "Section", Level = 4, ParentId = _child },
            new OrgUnit { Id = _deletedChild, Name = "Closed department", Level = 3, ParentId = _root, IsDeleted = true },
            new OrgUnit { Id = _elsewhere, Name = "Another division", Level = 2 });

        Workspace Ws(Guid id, string title, Guid? orgUnit, bool isPrivate = false, string[]? admins = null, string[]? members = null)
        {
            var ws = new Workspace { Id = id, Title = title, OrganizationUnit = "O", OrgUnitId = orgUnit, IsPrivate = isPrivate, CreatedAt = DateTime.UtcNow };
            foreach (var a in admins ?? []) ws.Admins.Add(new WorkspaceAdmin { WorkspaceId = id, AdminUserId = a, AdminUserName = a });
            foreach (var m in members ?? []) ws.Members.Add(new WorkspaceMember { WorkspaceId = id, UserId = m, UserName = m });
            return ws;
        }
        _db.Workspaces.AddRange(
            Ws(_office, "Office", _root, admins: [VpAdmin], members: [Vp, Staff]),
            Ws(_sub, "Department", _child),
            Ws(_subDeep, "Section", _grandchild),
            Ws(_underDeleted, "Under a deleted unit", _deletedChild),
            Ws(_other, "Elsewhere", _elsewhere, members: [VpOutside]),
            Ws(_noUnitOffice, "Office without a unit", null, members: [Vp]),
            Ws(_privateSub, "Private department", _child, isPrivate: true, members: [Vp]),
            Ws(_privateOffice, "Private office", _root, isPrivate: true, members: [Vp]));

        Project P(Guid id, Guid ws, Guid? owner) => new()
        {
            Id = id, ProjectCode = "PRJ-" + id.ToString("N")[..4], Name = "Project", WorkspaceId = ws, OwnerOrgUnitId = owner,
            ProjectType = ProjectType.Operational, Status = ProjectStatus.Active, Priority = ActionPriority.Medium,
            ProjectManagerUserId = Caller, PlannedStartDate = DateTime.UtcNow.Date, PlannedEndDate = DateTime.UtcNow.Date.AddDays(60),
            CreatedAt = DateTime.UtcNow,
        };
        _db.Projects.AddRange(P(_ownedProject, _other, _child), P(_unownedProject, _other, null));

        foreach (var vp in new[] { Vp, VpAdmin, VpOutside })
            TestRoles.Grant(_db, vp, AppRoles.VP);
        TestRoles.Grant(_db, Staff, AppRoles.TeamMember);
        _db.SaveChanges();
    }

    public void Dispose() => _db.Dispose();

    // ── Helpers ───────────────────────────────────────────────────────────────

    private OfficeScopeService Scopes() =>
        new(_db, new FixedWorkspaceAccess(_visible), new OrgUnitScopeResolver(_db, null!));

    private ActionItemService Service()
    {
        var provider = new Mock<IServiceProvider>();
        provider.Setup(p => p.GetService(typeof(IActionItemWorkflowService))).Returns(Mock.Of<IActionItemWorkflowService>());
        var scope = new Mock<IServiceScope>();
        scope.SetupGet(s => s.ServiceProvider).Returns(provider.Object);
        var factory = new Mock<IServiceScopeFactory>();
        factory.Setup(f => f.CreateScope()).Returns(scope.Object);
        var calendars = new WorkCalendarService(_db, new FixedWorkspaceAccess(), new WorkCalendarCache(), NullLogger<WorkCalendarService>.Instance);
        return new ActionItemService(_db, NullLogger<ActionItemService>.Instance, Mock.Of<IEmailSender>(), Mock.Of<INotificationService>(),
            Options.Create(new AppSettings { FrontendBaseUrl = "https://localhost:4200" }), factory.Object, calendars,
            TagTestHelpers.NewTagService(_db), Scopes());
    }

    private Guid Item(string title, string createdBy, Guid workspace, Guid? project = null, ActionSource source = ActionSource.Manual)
    {
        var item = new ActionItem
        {
            Id = Guid.NewGuid(), ActionId = "ACT-" + title, Title = title, Description = "", WorkspaceId = workspace,
            ProjectId = project, IsStandalone = project is null, Priority = ActionPriority.Medium, Status = ActionStatus.ToDo,
            DueDate = DateTime.UtcNow.Date.AddDays(10), CreatedByUserId = createdBy, CreatedAt = DateTime.UtcNow, Source = source,
        };
        _db.ActionItems.Add(item);
        _db.SaveChanges();
        return item.Id;
    }

    private async Task<List<string>> ListAsync(Guid? office, ActionSource? source = null, string? asUser = Caller, List<Guid>? visible = null)
    {
        _currentUserId = asUser;
        _db.ChangeTracker.Clear();
        var filter = new ActionItemFilterDto
        {
            CreatedByOfficeOf = office, Source = source, PageSize = 100, VisibleWorkspaceIds = visible ?? _visible, RoleProjectIds = [],
        };
        var result = await Service().GetAllAsync(filter, CancellationToken.None);
        return result.Items.Select(i => i.Title).OrderBy(t => t).ToList();
    }

    private void SeedTheCases()
    {
        Item("vp-office", Vp, _office);
        Item("vpadmin-office", VpAdmin, _office);
        Item("vp-sub", Vp, _sub);
        Item("vp-subdeep", Vp, _subDeep);
        Item("vp-under-deleted-unit", Vp, _underDeleted);
        Item("vp-other", Vp, _other);
        Item("vp-owned-project", Vp, _other, _ownedProject);
        Item("vp-unowned-project", Vp, _other, _unownedProject);
        Item("vp-private-sub", Vp, _privateSub);
        Item("staff-office", Staff, _office);
        Item("vpoutside-office", VpOutside, _office);
        Item("caller-office", Caller, _office);
    }

    // ── The scope ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task The_scope_is_the_subtree_its_workspaces_and_the_VP_admins_and_members()
    {
        var scope = await Scopes().ResolveAsync(_office);

        scope.Should().NotBeNull();
        scope!.RootOrgUnitId.Should().Be(_root);
        scope.OrgUnitIds.Should().BeEquivalentTo(new[] { _root, _child, _grandchild }, "a deleted unit and its children are left out");
        scope.WorkspaceIds.Should().BeEquivalentTo(new[] { _office, _sub, _subDeep, _privateSub, _privateOffice },
            "structural: a private sub-workspace is in the scope, the list's own rules decide what is seen of it");
        scope.OfficeCreatorIds.Should().BeEquivalentTo(Vp, VpAdmin);
    }

    [Fact]
    public async Task An_office_workspace_without_an_org_unit_is_its_own_scope()
    {
        var scope = await Scopes().ResolveAsync(_noUnitOffice);

        scope!.RootOrgUnitId.Should().BeNull();
        scope.OrgUnitIds.Should().BeEmpty();
        scope.WorkspaceIds.Should().Equal(_noUnitOffice);
        scope.OfficeCreatorIds.Should().BeEquivalentTo(Vp);
    }

    [Fact]
    public async Task A_workspace_the_caller_cannot_open_or_that_does_not_exist_has_no_scope()
    {
        (await Scopes().ResolveAsync(Guid.NewGuid())).Should().BeNull("no such workspace");
        (await Scopes().ResolveAsync(_privateOffice)).Should().BeNull("private, and the caller is not in it — even with a privileged role");

        _visible = [_sub];
        (await Scopes().ResolveAsync(_office)).Should().BeNull("not one of the caller's workspaces");

        _visible = null;
        _currentUserId = Vp;
        (await Scopes().ResolveAsync(_privateOffice)).Should().NotBeNull("Vp is a member of the private office");
    }

    // ── The filter ────────────────────────────────────────────────────────────

    [Fact]
    public async Task The_filter_lists_the_VP_items_in_the_office_scope_and_nothing_else()
    {
        SeedTheCases();

        (await ListAsync(_office)).Should().Equal(
            "vp-office", "vp-owned-project", "vp-sub", "vp-subdeep", "vpadmin-office");
        // Left out: staff-office (not a VP), vpoutside-office (a VP outside the office workspace),
        // vp-other / vp-unowned-project (outside the scope), vp-under-deleted-unit (a deleted unit's
        // workspace), vp-private-sub (hidden from the caller by the private workspace), caller-office.
    }

    [Fact]
    public async Task The_filter_never_returns_an_item_the_caller_could_not_already_list()
    {
        SeedTheCases();

        foreach (var (user, visible) in new (string, List<Guid>?)[]
                 {
                     (Caller, null), (Caller, [_office]), (Caller, [_office, _sub]), (Vp, null), (Vp, [_office, _privateSub]),
                     (Staff, [_office]), (VpOutside, [_other]),
                 })
        {
            _visible = visible;
            var all = await ListAsync(null, asUser: user);
            var office = await ListAsync(_office, asUser: user);
            office.Should().BeSubsetOf(all, $"{user} with {(visible is null ? "every workspace" : visible.Count + " workspaces")}");
        }

        _visible = [_office];
        (await ListAsync(_office)).Should().Equal(new[] { "vp-office", "vpadmin-office" }, "only what the caller's own list has");

        _visible = null;
        (await ListAsync(_office, asUser: Vp)).Should().Contain("vp-private-sub", "Vp sees the private sub-workspace");

        _visible = [_other];
        (await ListAsync(_office, asUser: VpOutside)).Should().BeEmpty("VpOutside cannot open the office workspace");
    }

    [Fact]
    public async Task A_hidden_project_in_the_office_scope_gives_no_sign_through_the_office_filter()
    {
        // WO-2026-12 Section 6.7 (3): a project in a private workspace, owned by a unit of the office
        // subtree, with a VP's item. Its lead PM is the VP — not the caller, who would otherwise see it
        // through the project role.
        var hidden = Guid.NewGuid();
        _db.Projects.Add(new Project
        {
            Id = hidden, ProjectCode = "PRJ-HIDN", Name = "Hidden project", WorkspaceId = _privateSub, OwnerOrgUnitId = _child,
            ProjectType = ProjectType.Operational, Status = ProjectStatus.Active, Priority = ActionPriority.Medium,
            ProjectManagerUserId = Vp, PlannedStartDate = DateTime.UtcNow.Date, PlannedEndDate = DateTime.UtcNow.Date.AddDays(60),
            CreatedAt = DateTime.UtcNow,
        });
        _db.SaveChanges();
        Item("vp-hidden-project", Vp, _privateSub, hidden);
        Item("vp-office", Vp, _office);

        // The caller (privileged: every workspace it may open) cannot see the private workspace or the project.
        (await ListAsync(null)).Should().NotContain("vp-hidden-project");
        (await ListAsync(_office)).Should().Equal("vp-office");
        (await ListAsync(_office, ActionSource.Manual)).Should().Equal("vp-office");

        // The VP, a member of the private workspace, sees the item — through the office filter too.
        (await ListAsync(_office, asUser: Vp)).Should().Contain("vp-hidden-project");
    }

    [Fact]
    public async Task Losing_the_VP_role_or_the_membership_takes_effect_on_the_next_request()
    {
        Item("vp-office", Vp, _office);
        Item("vpadmin-office", VpAdmin, _office);
        (await ListAsync(_office)).Should().Equal("vp-office", "vpadmin-office");

        var vpRole = await _db.Roles.SingleAsync(r => r.Name == AppRoles.VP);
        _db.UserRoles.Remove(await _db.UserRoles.SingleAsync(r => r.UserId == Vp && r.RoleId == vpRole.Id));
        await _db.SaveChangesAsync();
        (await ListAsync(_office)).Should().Equal("vpadmin-office");

        _db.WorkspaceAdmins.Remove(await _db.WorkspaceAdmins.SingleAsync(a => a.AdminUserId == VpAdmin && a.WorkspaceId == _office));
        await _db.SaveChangesAsync();
        (await ListAsync(_office)).Should().BeEmpty("no office creators left: the filter matches nothing");
    }

    [Fact]
    public async Task A_hidden_or_unknown_office_workspace_matches_nothing()
    {
        SeedTheCases();
        (await ListAsync(Guid.NewGuid())).Should().BeEmpty();
        (await ListAsync(_privateOffice)).Should().BeEmpty("the caller cannot open it");
        _visible = [_sub, _office];
        (await ListAsync(_noUnitOffice)).Should().BeEmpty("not one of the caller's workspaces");
    }

    [Fact]
    public async Task The_office_and_source_filters_combine_with_the_other_filters()
    {
        Item("vp-meeting", Vp, _office, source: ActionSource.Meeting);
        Item("vp-email", Vp, _office, source: ActionSource.Email);
        Item("staff-meeting", Staff, _office, source: ActionSource.Meeting);
        Item("vp-manual", Vp, _office);

        (await ListAsync(null, ActionSource.Meeting)).Should().Equal("staff-meeting", "vp-meeting");
        (await ListAsync(_office, ActionSource.Meeting)).Should().Equal("vp-meeting");
        (await ListAsync(null, ActionSource.Manual)).Should().Equal("vp-manual");
        (await ListAsync(_office)).Should().Equal("vp-email", "vp-manual", "vp-meeting");

        // The counts of a list are the list's rows (the same FilterAsync).
        _db.ChangeTracker.Clear();
        var counts = await Service().CountByStatusAsync(
            new ActionItemFilterDto { CreatedByOfficeOf = _office, VisibleWorkspaceIds = null, RoleProjectIds = [] }, null, CancellationToken.None);
        counts.Values.Sum().Should().Be(3);
    }

    [Fact]
    public async Task The_service_result_equals_the_rule_function_for_every_item()
    {
        SeedTheCases();
        var scope = (await Scopes().ResolveAsync(_office))!;
        var listed = await ListAsync(_office);

        _currentUserId = Caller;
        var expected = (await _db.ActionItems.AsNoTracking().Include(a => a.Project).ToListAsync())
            .Where(a => OfficeActionRules.IsOfficeAction(a.CreatedByUserId, a.WorkspaceId, a.ProjectId, a.Project?.OwnerOrgUnitId, scope))
            .Select(a => a.Title).OrderBy(t => t).ToList();
        listed.Should().Equal(expected);
    }
}
