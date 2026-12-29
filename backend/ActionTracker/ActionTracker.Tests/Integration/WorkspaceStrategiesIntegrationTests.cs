using System.Net;
using System.Text.Json;
using ActionTracker.Application.Features.Projects.DTOs;
using ActionTracker.Application.Features.Workspaces.DTOs;
using ActionTracker.Application.Helpers;
using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using FluentAssertions;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// WO-2026-15 ST-1 through the real pipeline: several strategic plans per workspace
/// (<c>GET / PUT /api/workspaces/{id}/strategies</c>), the old single-plan route, the workspace
/// create / update bodies, the objective list of a workspace and the objective rule on project
/// POST / PUT — Q13 / Q14 as the owner answered them (2026-12-10: a Draft plan may be linked; a new
/// link is refused only for an Archived, deleted or unknown plan). Seeded grants: Workspace Admin =
/// Workspaces.* (+ Project Manager role for the project routes), Team Member = no Workspaces.View.
/// </summary>
public class WorkspaceStrategiesIntegrationTests
    : TagsIntegrationTestBase, IClassFixture<ActionTrackerWebApplicationFactory>
{
    private static readonly DateTime Monday = new(2030, 1, 7);

    public WorkspaceStrategiesIntegrationTests(ActionTrackerWebApplicationFactory factory) : base(factory) { }

    private static string Url(Guid workspaceId, string rest = "/strategies") => $"/api/workspaces/{workspaceId}{rest}";

    private sealed record Plan(Guid Id, string Name, Guid ObjectiveA, Guid ObjectiveB);

    /// <summary>A plan (own org unit) with two objectives, in system context.</summary>
    private async Task<Plan> AddPlanAsync(string name, StrategicPlanStatus status, bool deleted = false)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var n = Guid.NewGuid().ToString("N")[..6];
        var unit = new OrgUnit { Id = Guid.NewGuid(), Name = $"ST-1 unit {n}", Code = $"ST1{n}", Level = 2 };
        var plan = new StrategicPlan
        {
            Id = Guid.NewGuid(), Name = $"{name} {n}", OrgUnitId = unit.Id, Status = status,
            StartYear = 2030, DurationYears = 3, CreatedAt = DateTime.UtcNow, IsDeleted = deleted,
        };
        var a = new StrategicObjective { Id = Guid.NewGuid(), ObjectiveCode = $"SO-A-{n}", Statement = $"{name} A", OrgUnitId = unit.Id, StrategicPlanId = plan.Id };
        var b = new StrategicObjective { Id = Guid.NewGuid(), ObjectiveCode = $"SO-B-{n}", Statement = $"{name} B", OrgUnitId = unit.Id, StrategicPlanId = plan.Id };
        db.OrgUnits.Add(unit);
        db.StrategicPlans.Add(plan);
        db.StrategicObjectives.AddRange(b, a);   // B first: the order of the options is the server's
        await db.SaveChangesAsync();
        return new Plan(plan.Id, plan.Name, a.Id, b.Id);
    }

    private async Task SetPlanAsync(Guid planId, StrategicPlanStatus? status = null, bool? deleted = null)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var plan = await db.StrategicPlans.IgnoreQueryFilters().SingleAsync(p => p.Id == planId);
        if (status is { } s) plan.Status = s;
        if (deleted is { } d) plan.IsDeleted = d;
        await db.SaveChangesAsync();
    }

    private async Task<List<Guid>> StoredLinksAsync(Guid workspaceId)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.WorkspaceStrategicPlans.Where(l => l.WorkspaceId == workspaceId)
            .Select(l => l.StrategicPlanId).OrderBy(id => id).ToListAsync();
    }

    private async Task<Guid?> OldColumnAsync(Guid workspaceId)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return (await db.Workspaces.IgnoreQueryFilters().SingleAsync(w => w.Id == workspaceId)).StrategicPlanId;
    }

    /// <summary>A workspace admin who can also create and edit projects (on the PM list).</summary>
    private async Task<(Session Admin, Guid Workspace)> ManagedWorkspaceAsync(string name, bool isPrivate = false)
    {
        var admin = await SignInAsync($"st1.{name}", AppRoles.WorkspaceAdmin);
        using (var scope = Factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var user = await users.FindByIdAsync(admin.UserId);
            if (!await users.IsInRoleAsync(user!, AppRoles.ProjectManager))
                await users.AddToRoleAsync(user!, AppRoles.ProjectManager);
        }
        var ws = await AddWorkspaceAsync($"ST-1 {name}", [admin.UserId], [], isPrivate);
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.WorkspaceProjectManagers.Add(new WorkspaceProjectManager { WorkspaceId = ws, UserId = admin.UserId, UserName = admin.UserId });
            await db.SaveChangesAsync();
        }
        return (admin, ws);
    }

    private Task<HttpResponseMessage> CreateStrategicProjectAsync(Session as_, Guid workspaceId, Guid objectiveId) =>
        SendAsync(HttpMethod.Post, "/api/projects", as_, new
        {
            name = "ST-1 project " + Guid.NewGuid().ToString("N")[..6], workspaceId, projectType = "strategic",
            strategicObjectiveId = objectiveId, priority = "medium", projectManagerUserId = as_.UserId,
            sponsorUserIds = new[] { as_.UserId }, plannedStartDate = Monday, plannedEndDate = Friday,
        });

    private Task<HttpResponseMessage> UpdateProjectAsync(Session as_, ProjectResponseDto project, Guid objectiveId) =>
        SendAsync(HttpMethod.Put, $"/api/projects/{project.Id}", as_, new
        {
            name = project.Name, projectType = "strategic", strategicObjectiveId = objectiveId, status = "draft",
            priority = "medium", projectManagerUserId = as_.UserId, sponsorUserIds = new[] { as_.UserId },
            plannedStartDate = Monday, plannedEndDate = Friday,
        });

    private Task<HttpResponseMessage> PutStrategiesAsync(Session as_, Guid workspaceId, params Guid[] planIds) =>
        SendAsync(HttpMethod.Put, Url(workspaceId), as_, new { strategicPlanIds = planIds });

    [Fact]
    public async Task Every_route_needs_a_signed_in_user()
    {
        var ws = Guid.NewGuid();
        (await SendAsync(HttpMethod.Get, Url(ws), null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        (await PutStrategiesAsync(null!, ws)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task Reading_needs_Workspaces_View_and_changing_needs_the_settings_right()
    {
        var (admin, ws) = await ManagedWorkspaceAsync("rights");
        var memberAdminRole = await SignInAsync("st1.rights.member", AppRoles.WorkspaceAdmin);
        var teamMember = await SignInAsync("st1.rights.team", AppRoles.TeamMember);
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.WorkspaceMembers.AddRange(
                new WorkspaceMember { WorkspaceId = ws, UserId = memberAdminRole.UserId, UserName = "m" },
                new WorkspaceMember { WorkspaceId = ws, UserId = teamMember.UserId, UserName = "t" });
            await db.SaveChangesAsync();
        }
        var plan = await AddPlanAsync("Rights plan", StrategicPlanStatus.Approved);

        // A member with Workspaces.View reads; changing needs this workspace's admin (403 with the reason).
        (await SendAsync(HttpMethod.Get, Url(ws), memberAdminRole)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await PutStrategiesAsync(memberAdminRole, ws, plan.Id)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        // Without Workspaces.View / Edit: 403 on both.
        (await SendAsync(HttpMethod.Get, Url(ws), teamMember)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await PutStrategiesAsync(teamMember, ws, plan.Id)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        (await StoredLinksAsync(ws)).Should().BeEmpty("no refused call wrote a link");
        (await PutStrategiesAsync(admin, ws, plan.Id)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_workspace_the_caller_cannot_see_is_not_found_and_its_plans_are_never_named()
    {
        var (owner, privateWs) = await ManagedWorkspaceAsync("hidden.owner", isPrivate: true);
        var (outsider, _) = await ManagedWorkspaceAsync("hidden.outsider");
        var secret = await AddPlanAsync("Secret plan", StrategicPlanStatus.Approved);
        (await PutStrategiesAsync(owner, privateWs, secret.Id)).StatusCode.Should().Be(HttpStatusCode.OK);
        var someone = await AddPlanAsync("Other plan", StrategicPlanStatus.Approved);

        foreach (var ws in new[] { privateWs, Guid.NewGuid() })
        {
            var get = await SendAsync(HttpMethod.Get, Url(ws), outsider);
            get.StatusCode.Should().Be(HttpStatusCode.NotFound);
            var put = await PutStrategiesAsync(outsider, ws, someone.Id);
            put.StatusCode.Should().Be(HttpStatusCode.NotFound);
            var old = await SendAsync(HttpMethod.Put, Url(ws, "/strategy"), outsider, new { strategicPlanId = (Guid?)null });
            old.StatusCode.Should().Be(HttpStatusCode.NotFound);
            var objectives = await SendAsync(HttpMethod.Get, $"/api/projects/strategic-objectives-for-workspace/{ws}", outsider);
            objectives.StatusCode.Should().Be(HttpStatusCode.NotFound);
            foreach (var r in new[] { get, put, old, objectives })
                (await r.Content.ReadAsStringAsync()).Should().NotContain(secret.Name).And.NotContain(secret.Id.ToString());
        }
        (await StoredLinksAsync(privateWs)).Should().Equal(secret.Id);
    }

    [Fact]
    public async Task Several_plans_are_linked_and_their_objectives_offered_grouped_by_plan()
    {
        var (admin, ws) = await ManagedWorkspaceAsync("several");
        var approved = await AddPlanAsync("Approved plan", StrategicPlanStatus.Approved);
        var draft    = await AddPlanAsync("Draft plan", StrategicPlanStatus.Draft);   // Q13 answer: linkable
        var pending  = await AddPlanAsync("Pending plan", StrategicPlanStatus.PendingApproval);

        var saved = await PutStrategiesAsync(admin, ws, approved.Id, draft.Id, pending.Id, approved.Id);
        saved.StatusCode.Should().Be(HttpStatusCode.OK);
        var links = await ReadAsync<List<WorkspaceStrategicPlanDto>>(saved);
        links.Select(l => l.StrategicPlanId).Should().BeEquivalentTo(new[] { approved.Id, draft.Id, pending.Id });
        links.Should().OnlyContain(l => !l.IsArchived && l.ProjectCount == 0 && l.StartYear == 2030 && l.EndYear == 2032 && l.OrgUnitName.StartsWith("ST-1 unit"));
        links.Single(l => l.StrategicPlanId == draft.Id).Status.Should().Be("Draft");

        var options = await ReadAsync<List<StrategicObjectiveOptionDto>>(
            await SendAsync(HttpMethod.Get, $"/api/projects/strategic-objectives-for-workspace/{ws}", admin));
        options.Should().HaveCount(6);
        options.Select(o => o.StrategicPlanId).Should().ContainInConsecutiveOrder(
            links[0].StrategicPlanId, links[0].StrategicPlanId, links[1].StrategicPlanId, links[1].StrategicPlanId);
        options.Should().Contain(o => o.Id == draft.ObjectiveA && o.StrategicPlanName == draft.Name);
        foreach (var group in options.GroupBy(o => o.StrategicPlanId))
            group.Select(o => o.ObjectiveCode).Should().BeInAscendingOrder(StringComparer.Ordinal, "inside a plan by objective code");

        // The workspace response carries the list and, deprecated, the first active link.
        var workspace = await ReadAsync<WorkspaceResponseDto>(await SendAsync(HttpMethod.Get, $"/api/workspaces/{ws}", admin));
        workspace.StrategicPlans.Select(l => l.StrategicPlanId).Should().Equal(links.Select(l => l.StrategicPlanId));
        workspace.StrategicPlanId.Should().Be(links[0].StrategicPlanId);
        workspace.StrategicPlanName.Should().Be(links[0].Name);
        (await OldColumnAsync(ws)).Should().BeNull("the old column is no longer written");
    }

    [Fact]
    public async Task A_new_link_is_refused_for_an_archived_deleted_or_unknown_plan_and_nothing_changes()
    {
        var (admin, ws) = await ManagedWorkspaceAsync("refused");
        var kept     = await AddPlanAsync("Kept plan", StrategicPlanStatus.Approved);
        var archived = await AddPlanAsync("Archived plan", StrategicPlanStatus.Archived);
        var deleted  = await AddPlanAsync("Deleted plan", StrategicPlanStatus.Approved, deleted: true);
        (await PutStrategiesAsync(admin, ws, kept.Id)).StatusCode.Should().Be(HttpStatusCode.OK);

        var toArchived = await PutStrategiesAsync(admin, ws, archived.Id);
        toArchived.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await MessageAsync(toArchived)).Should().Be($"\"{archived.Name}\" is an archived strategy and cannot be newly linked to a workspace.");
        (await PutStrategiesAsync(admin, ws, kept.Id, deleted.Id)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await PutStrategiesAsync(admin, ws, Guid.NewGuid())).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await SendAsync(HttpMethod.Put, Url(ws), admin, new { })).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        (await StoredLinksAsync(ws)).Should().Equal(kept.Id);
    }

    [Fact]
    public async Task An_archived_plan_keeps_its_link_and_its_projects_but_offers_nothing_new()
    {
        var (admin, ws) = await ManagedWorkspaceAsync("archived");
        var older = await AddPlanAsync("Older plan", StrategicPlanStatus.Approved);
        var newer = await AddPlanAsync("Newer plan", StrategicPlanStatus.Approved);
        var unlinked = await AddPlanAsync("Unlinked plan", StrategicPlanStatus.Approved);
        (await PutStrategiesAsync(admin, ws, older.Id)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await PutStrategiesAsync(admin, ws, older.Id, newer.Id)).StatusCode.Should().Be(HttpStatusCode.OK);

        var created = await CreateStrategicProjectAsync(admin, ws, older.ObjectiveA);
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var project = await ReadAsync<ProjectResponseDto>(created);
        project.StrategicObjectivePlanId.Should().Be(older.Id);
        project.StrategicObjectivePlanArchived.Should().BeFalse();

        // An objective of a plan that is not linked: 400.
        var notLinked = await CreateStrategicProjectAsync(admin, ws, unlinked.ObjectiveA);
        notLinked.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MessageAsync(notLinked)).Should().Be("This objective does not belong to a strategy linked to this workspace.");

        await SetPlanAsync(older.Id, status: StrategicPlanStatus.Archived);

        // The link stays, marked; the deprecated single field moves to the first active link.
        var links = await ReadAsync<List<WorkspaceStrategicPlanDto>>(await SendAsync(HttpMethod.Get, Url(ws), admin));
        links.Single(l => l.StrategicPlanId == older.Id).Should().Match<WorkspaceStrategicPlanDto>(l => l.IsArchived && l.ProjectCount == 1 && l.Status == "Archived");
        var workspace = await ReadAsync<WorkspaceResponseDto>(await SendAsync(HttpMethod.Get, $"/api/workspaces/{ws}", admin));
        workspace.StrategicPlanId.Should().Be(newer.Id);

        // Its objectives are no longer offered.
        var options = await ReadAsync<List<StrategicObjectiveOptionDto>>(
            await SendAsync(HttpMethod.Get, $"/api/projects/strategic-objectives-for-workspace/{ws}", admin));
        options.Select(o => o.StrategicPlanId).Should().OnlyContain(id => id == newer.Id);

        // The project keeps its objective while unchanged, shown as an archived strategy.
        var kept = await UpdateProjectAsync(admin, project, older.ObjectiveA);
        kept.StatusCode.Should().Be(HttpStatusCode.OK);
        var keptDto = await ReadAsync<ProjectResponseDto>(kept);
        keptDto.StrategicObjectiveId.Should().Be(older.ObjectiveA);
        keptDto.StrategicObjectivePlanArchived.Should().BeTrue();
        keptDto.StrategicObjectivePlanName.Should().Be(older.Name);
        var listed = await ReadAsync<PagedResult<ProjectResponseDto>>(
            await SendAsync(HttpMethod.Get, $"/api/projects?workspaceId={ws}&pageSize=100", admin));
        listed.Items.Single(p => p.Id == project.Id).Should().Match<ProjectResponseDto>(
            p => p.StrategicObjectivePlanArchived == true && p.StrategicObjectivePlanName == older.Name, "the list carries the same plan fields");

        // It cannot be moved to another objective of the archived plan, nor can a new project take one.
        var moved = await UpdateProjectAsync(admin, project, older.ObjectiveB);
        moved.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MessageAsync(moved)).Should().Be("This objective belongs to an archived strategy.");
        var fresh = await CreateStrategicProjectAsync(admin, ws, older.ObjectiveB);
        fresh.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MessageAsync(fresh)).Should().Be("This objective belongs to an archived strategy.");

        // Moving to an objective of an active linked plan is fine.
        (await UpdateProjectAsync(admin, project, newer.ObjectiveA)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadAsync<ProjectResponseDto>(await SendAsync(HttpMethod.Get, $"/api/projects/{project.Id}", admin)))
            .StrategicObjectivePlanId.Should().Be(newer.Id);

        // Keeping the archived link in a save needs no check; re-adding it after a removal would.
        (await PutStrategiesAsync(admin, ws, older.Id, newer.Id)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await PutStrategiesAsync(admin, ws, newer.Id)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await PutStrategiesAsync(admin, ws, older.Id, newer.Id)).StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task A_plan_in_use_cannot_be_removed_and_the_refusal_names_how_many_projects()
    {
        var (admin, ws) = await ManagedWorkspaceAsync("inuse");
        var used = await AddPlanAsync("Used plan", StrategicPlanStatus.Approved);
        var free = await AddPlanAsync("Free plan", StrategicPlanStatus.Approved);
        (await PutStrategiesAsync(admin, ws, used.Id, free.Id)).StatusCode.Should().Be(HttpStatusCode.OK);
        var first  = await ReadAsync<ProjectResponseDto>(await CreateStrategicProjectAsync(admin, ws, used.ObjectiveA));
        var second = await ReadAsync<ProjectResponseDto>(await CreateStrategicProjectAsync(admin, ws, used.ObjectiveB));

        // Another workspace's project using the same plan counts there only.
        var (otherAdmin, otherWs) = await ManagedWorkspaceAsync("inuse-other");
        (await PutStrategiesAsync(otherAdmin, otherWs, used.Id)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await CreateStrategicProjectAsync(otherAdmin, otherWs, used.ObjectiveA)).StatusCode.Should().Be(HttpStatusCode.Created);

        var refused = await PutStrategiesAsync(admin, ws);
        refused.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await MessageAsync(refused)).Should().Be($"\"{used.Name}\" cannot be removed from this workspace: 2 projects use its objectives.");
        (await StoredLinksAsync(ws)).Should().BeEquivalentTo(new[] { used.Id, free.Id }, "a refused save changes nothing, not even the free plan");
        await ListEqualsFigureAsync(2);

        var old = await SendAsync(HttpMethod.Put, Url(ws, "/strategy"), admin, new { strategicPlanId = free.Id });
        old.StatusCode.Should().Be(HttpStatusCode.Conflict);

        // A deleted project no longer counts.
        (await SendAsync(HttpMethod.Delete, $"/api/projects/{second.Id}", admin)).IsSuccessStatusCode.Should().BeTrue();
        (await MessageAsync(await PutStrategiesAsync(admin, ws, free.Id))).Should().Contain(": 1 project uses its objectives.");
        await ListEqualsFigureAsync(1);
        (await SendAsync(HttpMethod.Delete, $"/api/projects/{first.Id}", admin)).IsSuccessStatusCode.Should().BeTrue();
        (await PutStrategiesAsync(admin, ws, free.Id)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await StoredLinksAsync(ws)).Should().Equal(free.Id);

        // A list equals its figure: the link's projectCount = the refusal's number = the workspace's
        // projects listed by the plan's objectives.
        async Task ListEqualsFigureAsync(int expected)
        {
            var links = await ReadAsync<List<WorkspaceStrategicPlanDto>>(await SendAsync(HttpMethod.Get, Url(ws), admin));
            links.Single(l => l.StrategicPlanId == used.Id).ProjectCount.Should().Be(expected);
            var listed = await ReadAsync<PagedResult<ProjectResponseDto>>(await SendAsync(HttpMethod.Get,
                $"/api/projects?workspaceId={ws}&strategicObjectiveIds={used.ObjectiveA}&strategicObjectiveIds={used.ObjectiveB}&pageSize=100", admin));
            listed.TotalCount.Should().Be(expected);
        }
    }

    [Fact]
    public async Task The_old_single_plan_route_replaces_the_list_with_one_plan_or_none()
    {
        var (admin, ws) = await ManagedWorkspaceAsync("oldroute");
        var one = await AddPlanAsync("One plan", StrategicPlanStatus.Approved);
        var two = await AddPlanAsync("Two plan", StrategicPlanStatus.Draft);
        var archived = await AddPlanAsync("Old archived plan", StrategicPlanStatus.Archived);
        (await PutStrategiesAsync(admin, ws, one.Id, two.Id)).StatusCode.Should().Be(HttpStatusCode.OK);

        var set = await SendAsync(HttpMethod.Put, Url(ws, "/strategy"), admin, new { strategicPlanId = two.Id });
        set.StatusCode.Should().Be(HttpStatusCode.OK);
        var dto = await ReadAsync<WorkspaceResponseDto>(set);
        dto.StrategicPlanId.Should().Be(two.Id);
        dto.StrategicPlanName.Should().Be(two.Name);
        dto.StrategicPlans.Should().ContainSingle(l => l.StrategicPlanId == two.Id);

        (await SendAsync(HttpMethod.Put, Url(ws, "/strategy"), admin, new { strategicPlanId = archived.Id })).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await SendAsync(HttpMethod.Put, Url(ws, "/strategy"), admin, new { strategicPlanId = Guid.NewGuid() })).StatusCode.Should().Be(HttpStatusCode.NotFound);

        var cleared = await SendAsync(HttpMethod.Put, Url(ws, "/strategy"), admin, new { strategicPlanId = (Guid?)null });
        cleared.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadAsync<WorkspaceResponseDto>(cleared)).StrategicPlanId.Should().BeNull();
        (await StoredLinksAsync(ws)).Should().BeEmpty();
    }

    [Fact]
    public async Task The_workspace_PUT_ignores_strategicPlanId_and_the_POST_makes_it_the_first_link()
    {
        var (admin, ws) = await ManagedWorkspaceAsync("bodies");
        var one = await AddPlanAsync("Body one", StrategicPlanStatus.Approved);
        var two = await AddPlanAsync("Body two", StrategicPlanStatus.Approved);
        var archived = await AddPlanAsync("Body archived", StrategicPlanStatus.Archived);
        (await PutStrategiesAsync(admin, ws, one.Id, two.Id)).StatusCode.Should().Be(HttpStatusCode.OK);

        // PUT /api/workspaces/{id}: the screens send back what they read, or leave it out — ignored.
        foreach (var sent in new Guid?[] { one.Id, null, archived.Id })
        {
            var put = await SendAsync(HttpMethod.Put, $"/api/workspaces/{ws}", admin, new
            {
                id = ws, title = "ST-1 bodies renamed", organizationUnit = "Integration", strategicPlanId = sent,
                admins = new[] { new { userId = admin.UserId, userName = "a" } }, isActive = true,
            });
            put.StatusCode.Should().Be(HttpStatusCode.OK);
            (await ReadAsync<WorkspaceResponseDto>(put)).StrategicPlans.Should().HaveCount(2);
        }
        (await StoredLinksAsync(ws)).Should().BeEquivalentTo(new[] { one.Id, two.Id });
        (await OldColumnAsync(ws)).Should().BeNull("the workspace PUT writes no plan, not even to the old column");

        // POST /api/workspaces: a sent plan is the first link, under the rules of a new link. (Top-level: a PMO Head — SW-2b.)
        using (var scope = Factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            var u = await users.FindByIdAsync(admin.UserId);
            (await users.AddToRoleAsync(u!, AppRoles.PmoHead)).Succeeded.Should().BeTrue();
        }
        object Body(Guid? planId) => new
        {
            title = "ST-1 new " + Guid.NewGuid().ToString("N")[..6], organizationUnit = "Integration", strategicPlanId = planId,
            admins = new[] { new { userId = admin.UserId, userName = "a" } },
        };
        var created = await SendAsync(HttpMethod.Post, "/api/workspaces", admin, Body(two.Id));
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var createdDto = await ReadAsync<WorkspaceResponseDto>(created);
        createdDto.StrategicPlanId.Should().Be(two.Id);
        createdDto.StrategicPlans.Should().ContainSingle(l => l.StrategicPlanId == two.Id);
        (await StoredLinksAsync(createdDto.Id)).Should().Equal(two.Id);
        (await OldColumnAsync(createdDto.Id)).Should().BeNull();

        int before;
        using (var scope = Factory.Services.CreateScope())
            before = await scope.ServiceProvider.GetRequiredService<AppDbContext>().Workspaces.IgnoreQueryFilters().CountAsync();
        var toArchived = await SendAsync(HttpMethod.Post, "/api/workspaces", admin, Body(archived.Id));
        toArchived.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await SendAsync(HttpMethod.Post, "/api/workspaces", admin, Body(Guid.NewGuid()))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        using (var scope = Factory.Services.CreateScope())
            (await scope.ServiceProvider.GetRequiredService<AppDbContext>().Workspaces.IgnoreQueryFilters().CountAsync())
                .Should().Be(before, "a refused create writes no workspace");
    }

    [Fact]
    public async Task A_link_to_a_soft_deleted_plan_is_not_shown_offered_or_removed()
    {
        var (admin, ws) = await ManagedWorkspaceAsync("softdeleted");
        var gone = await AddPlanAsync("Gone plan", StrategicPlanStatus.Approved);
        var live = await AddPlanAsync("Live plan", StrategicPlanStatus.Approved);
        (await PutStrategiesAsync(admin, ws, gone.Id, live.Id)).StatusCode.Should().Be(HttpStatusCode.OK);
        await SetPlanAsync(gone.Id, deleted: true);

        var links = await ReadAsync<List<WorkspaceStrategicPlanDto>>(await SendAsync(HttpMethod.Get, Url(ws), admin));
        links.Should().ContainSingle(l => l.StrategicPlanId == live.Id);
        var options = await ReadAsync<List<StrategicObjectiveOptionDto>>(
            await SendAsync(HttpMethod.Get, $"/api/projects/strategic-objectives-for-workspace/{ws}", admin));
        options.Should().OnlyContain(o => o.StrategicPlanId == live.Id);
        (await CreateStrategicProjectAsync(admin, ws, gone.ObjectiveA)).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // A replace touches only the shown links: the hidden one stays in the table.
        (await PutStrategiesAsync(admin, ws)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await StoredLinksAsync(ws)).Should().Equal(gone.Id);
        await SetPlanAsync(gone.Id, deleted: false);
        (await ReadAsync<List<WorkspaceStrategicPlanDto>>(await SendAsync(HttpMethod.Get, Url(ws), admin)))
            .Should().ContainSingle(l => l.StrategicPlanId == gone.Id, "restoring the plan brings the link back");
    }

    [Fact]
    public async Task Swagger_lists_the_strategies_routes()
    {
        var json = await Client.GetStringAsync("/swagger/v1/swagger.json");
        using var doc = JsonDocument.Parse(json);
        var paths = doc.RootElement.GetProperty("paths").EnumerateObject().ToDictionary(p => p.Name.ToLowerInvariant(), p => p.Value);
        const string route = "/api/workspaces/{id}/strategies";
        paths.Should().ContainKey(route);
        paths[route].TryGetProperty("get", out _).Should().BeTrue();
        paths[route].TryGetProperty("put", out _).Should().BeTrue();
        paths.Should().ContainKey("/api/workspaces/{id}/strategy");
    }
}
