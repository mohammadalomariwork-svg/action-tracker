using System.Net;
using System.Text.Json.Nodes;
using ActionTracker.Application.Features.ProjectPeople;
using ActionTracker.Application.Features.Workspaces;
using ActionTracker.Application.Features.Workspaces.DTOs;
using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Entities;
using ActionTracker.Infrastructure.Data;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ActionTracker.Tests.Integration.WorkspaceHierarchy;

/// <summary>
/// WO-2026-16 SW-1 through the real pipeline: the parent link of workspaces. Org chart: Division → Department →
/// Team, and Elsewhere. Workspaces: the division D (admin DivAdmin, member DivMember), its sub-workspace S
/// (Department; admin DeptAdmin), a top-level T (Team; admin DeptAdmin) and a private P (admin PrivAdmin, so also
/// the Admin role does not see it). Everyone but the Admin and the PMO Head holds the Workspace Admin role, i.e.
/// every Workspaces permission: what stops them is who they are, not a missing grant.
/// </summary>
public class WorkspaceHierarchyIntegrationTests : ProjectPeopleIntegrationTestBase, IClassFixture<ActionTrackerWebApplicationFactory>
{
    public WorkspaceHierarchyIntegrationTests(ActionTrackerWebApplicationFactory factory) : base(factory) { }

    private sealed class Sw
    {
        public Guid Division, Department, Team, Elsewhere;   // org units
        public Guid D, S, T, P;                              // workspaces
        public string DTitle = "", STitle = "", TTitle = "";
        public Session Admin = null!, PmoHead = null!, DivAdmin = null!, DivMember = null!, DeptAdmin = null!, PrivAdmin = null!, Outsider = null!;
        public (string Name, Session Who)[] Everyone => new[]
        {
            ("Admin", Admin), ("PMO Head", PmoHead), ("division admin", DivAdmin), ("division member", DivMember),
            ("department admin", DeptAdmin), ("outsider", Outsider),
        };
    }

    private async Task<Sw> BuildAsync()
    {
        var n = Guid.NewGuid().ToString("N")[..8];
        var w = new Sw
        {
            Admin = await SignInAsync($"sw1.admin.{n}", AppRoles.Admin), PmoHead = await SignInAsync($"sw1.pmo.{n}", AppRoles.PmoHead),
            DivAdmin = await SignInAsync($"sw1.divadmin.{n}", AppRoles.WorkspaceAdmin), DivMember = await SignInAsync($"sw1.divmember.{n}", AppRoles.WorkspaceAdmin),
            DeptAdmin = await SignInAsync($"sw1.deptadmin.{n}", AppRoles.WorkspaceAdmin), PrivAdmin = await SignInAsync($"sw1.priv.{n}", AppRoles.WorkspaceAdmin),
            Outsider = await SignInAsync($"sw1.out.{n}", AppRoles.WorkspaceAdmin),
        };
        await InDbAsync(async db =>
        {
            OrgUnit Unit(string name, int level, Guid? parent = null)
            {
                var u = new OrgUnit { Id = Guid.NewGuid(), Name = $"SW-1 {name} {n}", Level = level, ParentId = parent, CreatedAt = DateTime.UtcNow };
                db.OrgUnits.Add(u);
                return u;
            }
            w.Division = Unit("Division", 2).Id;
            w.Department = Unit("Department", 3, w.Division).Id;
            w.Team = Unit("Team", 4, w.Department).Id;
            w.Elsewhere = Unit("Elsewhere", 2).Id;
            await db.SaveChangesAsync();
        });
        w.D = await AddWorkspaceAsync("SW-1 D", [w.DivAdmin.UserId], [w.DivMember.UserId]);
        w.S = await AddWorkspaceAsync("SW-1 S", [w.DeptAdmin.UserId], []);
        w.T = await AddWorkspaceAsync("SW-1 T", [w.DeptAdmin.UserId], []);
        w.P = await AddWorkspaceAsync("SW-1 P", [w.PrivAdmin.UserId], [], isPrivate: true);
        await ChangeAsync(w.D, x => x.OrgUnitId = w.Division);
        await ChangeAsync(w.S, x => { x.OrgUnitId = w.Department; x.ParentWorkspaceId = w.D; });
        await ChangeAsync(w.T, x => x.OrgUnitId = w.Team);
        await ChangeAsync(w.P, x => x.OrgUnitId = w.Department);
        (w.DTitle, w.STitle, w.TTitle) = ((await StoredAsync(w.D)).Title, (await StoredAsync(w.S)).Title, (await StoredAsync(w.T)).Title);
        return w;
    }

    // ── Plumbing ─────────────────────────────────────────────────────────────

    private async Task InDbAsync(Func<AppDbContext, Task> work)
    {
        using var scope = Factory.Services.CreateScope();
        await work(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private Task ChangeAsync(Guid id, Action<Workspace> change) => InDbAsync(async db =>
    {
        change(await db.Workspaces.IgnoreQueryFilters().SingleAsync(x => x.Id == id));
        await db.SaveChangesAsync();
    });

    private async Task<Workspace> StoredAsync(Guid id)
    {
        Workspace? found = null;
        await InDbAsync(async db => found = await db.Workspaces.IgnoreQueryFilters().AsNoTracking().SingleAsync(x => x.Id == id));
        return found!;
    }

    private Task<HttpResponseMessage> PutParentAsync(Session who, Guid id, Guid? parent) =>
        SendAsync(HttpMethod.Put, $"/api/workspaces/{id}/parent", who, new { parentWorkspaceId = parent });

    private Task<HttpResponseMessage> CreateAsync(Session who, Guid? parent, Guid? unit, bool isPrivate = false, string? title = null) =>
        SendAsync(HttpMethod.Post, "/api/workspaces", who, new
        {
            title = title ?? "SW-1 new", organizationUnit = "Integration", orgUnitId = unit, parentWorkspaceId = parent, isPrivate,
            admins = new[] { new { userId = who.UserId, userName = "SW-1" } },
        });

    /// <summary>The workspace edit as the screens send it: every field, plus what the test changes.</summary>
    private async Task<HttpResponseMessage> EditAsync(
        Session who, Guid id, bool? isActive = null, bool? isPrivate = null, Guid? unit = null, bool noUnit = false, Guid? parent = null)
    {
        var now = await StoredAsync(id);
        return await SendAsync(HttpMethod.Put, $"/api/workspaces/{id}", who, new
        {
            id, title = now.Title, organizationUnit = now.OrganizationUnit, orgUnitId = noUnit ? null : unit ?? now.OrgUnitId,
            isActive = isActive ?? now.IsActive, isPrivate, parentWorkspaceId = parent,
            admins = new[] { new { userId = who.UserId, userName = "SW-1" } },
        });
    }

    private async Task<WorkspaceResponseDto> GetAsync(Session who, Guid id) =>
        await ReadAsync<WorkspaceResponseDto>(await SendAsync(HttpMethod.Get, $"/api/workspaces/{id}", who));

    private static async Task RefusedAsync(HttpResponseMessage response, HttpStatusCode status, string message)
    {
        (await MessageAsync(response)).Should().Be(message);
        response.StatusCode.Should().Be(status);
    }

    /// <summary>Status and body with the ids asked for and the trace taken out: what a caller can compare.</summary>
    private static async Task<string> ShapeAsync(HttpResponseMessage response, params Guid[] ids)
    {
        var text = await response.Content.ReadAsStringAsync();
        foreach (var id in ids) text = text.Replace(id.ToString(), "<id>", StringComparison.OrdinalIgnoreCase);
        if (JsonNode.Parse(text) is JsonObject o)
        {
            foreach (var key in o.Select(p => p.Key).Where(k => k is "traceId" or "detail").ToList()) o.Remove(key);
            text = o.ToJsonString();
        }
        return $"{(int)response.StatusCode} {text}";
    }

    // ── GET /{id}/sub-workspaces ─────────────────────────────────────────────

    [Fact]
    public async Task The_sub_workspaces_are_listed_to_who_sees_the_division_and_only_those_they_see()
    {
        var w = await BuildAsync();
        var expected = new Dictionary<string, (HttpStatusCode, int)>
        {
            ["Admin"] = (HttpStatusCode.OK, 1), ["PMO Head"] = (HttpStatusCode.OK, 1),
            // WO-2026-16 SW-2: the division's own people see its departments (before: only the ones they belonged to).
            ["division admin"] = (HttpStatusCode.OK, 1), ["division member"] = (HttpStatusCode.OK, 1),
            ["department admin"] = (HttpStatusCode.NotFound, 0), ["outsider"] = (HttpStatusCode.NotFound, 0),
        };
        foreach (var (name, who) in w.Everyone)
        {
            var response = await SendAsync(HttpMethod.Get, $"/api/workspaces/{w.D}/sub-workspaces", who);
            response.StatusCode.Should().Be(expected[name].Item1, name);
            if (response.StatusCode != HttpStatusCode.OK) continue;
            var rows = await ReadAsync<List<WorkspaceListDto>>(response);
            rows.Should().HaveCount(expected[name].Item2, name);
            if (rows.Count == 1)
            {
                rows[0].Id.Should().Be(w.S);
                rows[0].ParentWorkspaceId.Should().Be(w.D);
                rows[0].ParentWorkspaceTitle.Should().Be(w.DTitle);
            }
            (await GetAsync(who, w.D)).SubWorkspaceCount.Should().Be(rows.Count, name + ": the count is the active rows of the list");
        }
        (await SendAsync(HttpMethod.Get, $"/api/workspaces/{w.D}/sub-workspaces", null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var viewer = await SignInAsync("sw1.viewer." + Guid.NewGuid().ToString("N")[..6], AppRoles.TeamMember);
        (await SendAsync(HttpMethod.Get, $"/api/workspaces/{w.D}/sub-workspaces", viewer)).StatusCode.Should().Be(HttpStatusCode.Forbidden, "Workspaces.View");
    }

    [Fact]
    public async Task An_inactive_sub_workspace_is_listed_and_not_counted_and_the_list_is_by_title()
    {
        var w = await BuildAsync();
        await ChangeAsync(w.T, x => { x.ParentWorkspaceId = w.D; x.IsActive = false; x.Title = "AAA " + x.Title; });
        var rows = await ReadAsync<List<WorkspaceListDto>>(await SendAsync(HttpMethod.Get, $"/api/workspaces/{w.D}/sub-workspaces", w.Admin));
        rows.Select(r => r.Id).Should().Equal(w.T, w.S);
        rows.Select(r => r.IsActive).Should().Equal(false, true);
        (await GetAsync(w.Admin, w.D)).SubWorkspaceCount.Should().Be(1);
    }

    // ── Hidden = unknown ─────────────────────────────────────────────────────

    [Fact]
    public async Task A_workspace_or_parent_the_caller_does_not_see_answers_like_a_made_up_one()
    {
        var w = await BuildAsync();
        var madeUp = Guid.NewGuid();
        async Task Same(Func<Guid, Task<HttpResponseMessage>> call, Guid hidden, string what)
        {
            var forHidden = await ShapeAsync(await call(hidden), hidden, madeUp);
            forHidden.Should().Be(await ShapeAsync(await call(madeUp), hidden, madeUp), what);
            forHidden.Should().StartWith("404", what);
        }

        // The private workspace, for everyone, the Admin role included.
        foreach (var (name, who) in w.Everyone)
        {
            await Same(id => SendAsync(HttpMethod.Get, $"/api/workspaces/{id}/sub-workspaces", who), w.P, name + " lists");
            await Same(id => PutParentAsync(who, id, w.D), w.P, name + " sets the parent of");
            await Same(id => SendAsync(HttpMethod.Delete, $"/api/workspaces/{id}/parent", who), w.P, name + " clears the parent of");
            await Same(id => CreateAsync(who, id, w.Department), w.P, name + " creates under");
        }
        await Same(id => PutParentAsync(w.Admin, w.T, id), w.P, "the Admin names it as the parent");

        // The public division, for people whose workspace list does not hold it.
        foreach (var who in new[] { w.DeptAdmin, w.Outsider })
        {
            await Same(id => SendAsync(HttpMethod.Get, $"/api/workspaces/{id}/sub-workspaces", who), w.D, "lists a division outside their list");
            await Same(id => CreateAsync(who, id, w.Department), w.D, "creates under a division outside their list");
        }
        await RefusedAsync(await CreateAsync(w.Outsider, w.D, w.Department), HttpStatusCode.NotFound, WorkspaceHierarchyRules.ParentNotFoundMessage);
        // The department's admin does not see the division: nothing about it on their own workspace.
        var own = await (await SendAsync(HttpMethod.Get, $"/api/workspaces/{w.S}", w.DeptAdmin)).Content.ReadAsStringAsync();
        own.Should().NotContain(w.D.ToString()).And.NotContain(w.DTitle);
        (await GetAsync(w.DeptAdmin, w.S)).OrgUnitOutsideParent.Should().BeFalse();
    }

    // ── PUT / DELETE /{id}/parent ────────────────────────────────────────────

    [Fact]
    public async Task Only_the_Admin_role_changes_the_parent_of_an_existing_workspace()
    {
        var w = await BuildAsync();
        // WO-2026-16 SW-2: the division's people see S (403 with the reason, before 404); T, which is not under D, stays 404.
        foreach (var (who, onT, onS) in new[]
                 {
                     (w.PmoHead, HttpStatusCode.Forbidden, HttpStatusCode.Forbidden), (w.DeptAdmin, HttpStatusCode.Forbidden, HttpStatusCode.Forbidden),
                     (w.DivAdmin, HttpStatusCode.NotFound, HttpStatusCode.Forbidden), (w.DivMember, HttpStatusCode.NotFound, HttpStatusCode.Forbidden),
                     (w.Outsider, HttpStatusCode.NotFound, HttpStatusCode.NotFound),
                 })
        {
            (await PutParentAsync(who, w.T, w.D)).StatusCode.Should().Be(onT);
            (await SendAsync(HttpMethod.Delete, $"/api/workspaces/{w.S}/parent", who)).StatusCode.Should().Be(onS);
        }
        await RefusedAsync(await SendAsync(HttpMethod.Delete, $"/api/workspaces/{w.S}/parent", w.DivAdmin), HttpStatusCode.Forbidden, ProjectAccessDeniedException.WorkspaceParentAdminOnly);
        await RefusedAsync(await PutParentAsync(w.DeptAdmin, w.T, w.D), HttpStatusCode.Forbidden, ProjectAccessDeniedException.WorkspaceParentAdminOnly);
        (await StoredAsync(w.T)).ParentWorkspaceId.Should().BeNull();
        (await StoredAsync(w.S)).ParentWorkspaceId.Should().Be(w.D);

        var set = await PutParentAsync(w.Admin, w.T, w.D);
        set.StatusCode.Should().Be(HttpStatusCode.OK);
        var answer = await ReadAsync<WorkspaceResponseDto>(set);
        (answer.ParentWorkspaceId, answer.ParentWorkspaceTitle, answer.CanAddSubWorkspace, answer.CanChangeParent)
            .Should().Be((w.D, w.DTitle, false, true));
        (await StoredAsync(w.T)).ParentWorkspaceId.Should().Be(w.D);

        // Again the same: nothing is saved.
        var stamp = (await StoredAsync(w.T)).UpdatedAt;
        (await PutParentAsync(w.Admin, w.T, w.D)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await StoredAsync(w.T)).UpdatedAt.Should().Be(stamp);

        for (var i = 0; i < 2; i++)
            (await SendAsync(HttpMethod.Delete, $"/api/workspaces/{w.T}/parent", w.Admin)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await StoredAsync(w.T)).ParentWorkspaceId.Should().BeNull();
    }

    [Fact]
    public async Task Setting_a_parent_is_refused_with_the_reason_and_changes_nothing()
    {
        var w = await BuildAsync();
        await RefusedAsync(await PutParentAsync(w.Admin, w.T, null), HttpStatusCode.BadRequest, WorkspaceHierarchyRules.ParentRequiredMessage);
        await RefusedAsync(await PutParentAsync(w.Admin, w.T, w.T), HttpStatusCode.BadRequest, WorkspaceHierarchyRules.OwnParentMessage);
        await RefusedAsync(await PutParentAsync(w.Admin, w.T, w.S), HttpStatusCode.Conflict,
            $"\"{w.STitle}\" is itself a sub-workspace and cannot have sub-workspaces. Choose a top-level workspace.");
        await RefusedAsync(await PutParentAsync(w.Admin, w.D, w.T), HttpStatusCode.Conflict,
            $"\"{w.DTitle}\" has 1 sub-workspace and cannot be given a parent. Move them first.");
        await ChangeAsync(w.T, x => x.OrgUnitId = w.Elsewhere);
        await RefusedAsync(await PutParentAsync(w.Admin, w.T, w.D), HttpStatusCode.Conflict,
            $"The org unit of \"{w.TTitle}\" is not the org unit of \"{w.DTitle}\" or a unit under it. Change the workspace's org unit first, or choose another parent.");
        (await StoredAsync(w.T)).ParentWorkspaceId.Should().BeNull();
        (await StoredAsync(w.D)).ParentWorkspaceId.Should().BeNull();
    }

    // ── POST with a parent ───────────────────────────────────────────────────

    [Fact]
    public async Task A_sub_workspace_is_created_by_the_divisions_admins_and_the_Admin_role()
    {
        var w = await BuildAsync();
        foreach (var who in new[] { w.DivAdmin, w.Admin })
        {
            var created = await CreateAsync(who, w.D, w.Department);
            created.StatusCode.Should().Be(HttpStatusCode.Created);
            var answer = await ReadAsync<WorkspaceResponseDto>(created);
            (answer.ParentWorkspaceId, answer.ParentWorkspaceTitle).Should().Be((w.D, w.DTitle));
            (await StoredAsync(answer.Id)).ParentWorkspaceId.Should().Be(w.D);
        }
        foreach (var who in new[] { w.PmoHead, w.DivMember })
            await RefusedAsync(await CreateAsync(who, w.D, w.Department), HttpStatusCode.Forbidden, ProjectAccessDeniedException.SubWorkspaceAdminsOnly);
        // Workspaces.Create is still needed: a division admin whose role does not hold it.
        var plain = await SignInAsync("sw1.plain." + Guid.NewGuid().ToString("N")[..6], AppRoles.TeamMember);
        await InDbAsync(async db =>
        {
            db.WorkspaceAdmins.Add(new WorkspaceAdmin { WorkspaceId = w.D, AdminUserId = plain.UserId, AdminUserName = "plain" });
            await db.SaveChangesAsync();
        });
        (await CreateAsync(plain, w.D, w.Department)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_refused_sub_workspace_is_not_created()
    {
        var w = await BuildAsync();
        var title = "SW-1 refused " + Guid.NewGuid().ToString("N");
        await RefusedAsync(await CreateAsync(w.DivAdmin, w.D, w.Department, isPrivate: true, title: title), HttpStatusCode.BadRequest, WorkspaceHierarchyRules.PrivateSubWorkspaceMessage);
        await RefusedAsync(await CreateAsync(w.DivAdmin, w.D, null, title: title), HttpStatusCode.BadRequest, WorkspaceHierarchyRules.SubWorkspaceUnitRequiredMessage);
        await RefusedAsync(await CreateAsync(w.DivAdmin, w.D, w.Elsewhere, title: title), HttpStatusCode.BadRequest, WorkspaceHierarchyRules.UnitOutsideParentMessage);
        await RefusedAsync(await CreateAsync(w.DeptAdmin, w.S, w.Department, title: title), HttpStatusCode.Conflict,
            $"\"{w.STitle}\" is itself a sub-workspace and cannot have sub-workspaces. Choose a top-level workspace.");
        await RefusedAsync(await CreateAsync(w.PrivAdmin, w.P, w.Department, title: title), HttpStatusCode.Conflict,
            $"\"{(await StoredAsync(w.P)).Title}\" is private and cannot have sub-workspaces.");
        await InDbAsync(async db => (await db.Workspaces.IgnoreQueryFilters().AnyAsync(x => x.Title == title)).Should().BeFalse());
    }

    // ── PUT /{id}, delete, restore of a linked workspace ─────────────────────

    [Fact]
    public async Task The_workspace_edit_ignores_a_parent_sent_with_it()
    {
        var w = await BuildAsync();
        (await EditAsync(w.Admin, w.T, parent: w.D)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await StoredAsync(w.T)).ParentWorkspaceId.Should().BeNull();
        (await EditAsync(w.Admin, w.S)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await StoredAsync(w.S)).ParentWorkspaceId.Should().Be(w.D, "an edit without the field keeps the link");
    }

    [Fact]
    public async Task A_linked_workspace_cannot_be_made_private()
    {
        var w = await BuildAsync();
        await RefusedAsync(await EditAsync(w.DeptAdmin, w.S, isPrivate: true), HttpStatusCode.Conflict, WorkspaceHierarchyRules.LinkedCannotBePrivateMessage);
        await RefusedAsync(await EditAsync(w.DivAdmin, w.D, isPrivate: true), HttpStatusCode.Conflict,
            "This workspace has 1 sub-workspace and cannot be made private. Ask an Admin to move them first.");
        (await StoredAsync(w.S)).IsPrivate.Should().BeFalse();
        (await StoredAsync(w.D)).IsPrivate.Should().BeFalse();
        (await EditAsync(w.DeptAdmin, w.T, isPrivate: true)).StatusCode.Should().Be(HttpStatusCode.OK, "no link");
    }

    [Fact]
    public async Task A_division_with_active_sub_workspaces_is_neither_deleted_nor_deactivated()
    {
        var w = await BuildAsync();
        const string one = "This workspace has 1 active sub-workspace. Deactivate or move it first.";
        await RefusedAsync(await SendAsync(HttpMethod.Delete, $"/api/workspaces/{w.D}", w.DivAdmin), HttpStatusCode.Conflict, one);
        await RefusedAsync(await EditAsync(w.DivAdmin, w.D, isActive: false), HttpStatusCode.Conflict, one);
        await ChangeAsync(w.T, x => x.ParentWorkspaceId = w.D);
        await RefusedAsync(await SendAsync(HttpMethod.Delete, $"/api/workspaces/{w.D}", w.Admin), HttpStatusCode.Conflict,
            "This workspace has 2 active sub-workspaces. Deactivate or move them first.");
        (await StoredAsync(w.D)).IsActive.Should().BeTrue();

        foreach (var id in new[] { w.S, w.T })
            (await SendAsync(HttpMethod.Delete, $"/api/workspaces/{id}", w.Admin)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await SendAsync(HttpMethod.Delete, $"/api/workspaces/{w.D}", w.DivAdmin)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await StoredAsync(w.S)).ParentWorkspaceId.Should().Be(w.D, "a deactivated sub-workspace keeps its parent");

        // Now the sub-workspaces come back only after the division, through restore and through the edit alike.
        await RefusedAsync(await SendAsync(HttpMethod.Patch, $"/api/workspaces/{w.S}/restore", w.Admin), HttpStatusCode.Conflict, WorkspaceHierarchyRules.ReactivateParentFirstMessage);
        await RefusedAsync(await EditAsync(w.DeptAdmin, w.S, isActive: true), HttpStatusCode.Conflict, WorkspaceHierarchyRules.ReactivateParentFirstMessage);
        (await StoredAsync(w.S)).IsActive.Should().BeFalse();
        (await SendAsync(HttpMethod.Patch, $"/api/workspaces/{w.D}/restore", w.DivAdmin)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await SendAsync(HttpMethod.Patch, $"/api/workspaces/{w.S}/restore", w.DeptAdmin)).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await EditAsync(w.DeptAdmin, w.T, isActive: true)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await StoredAsync(w.T)).IsActive.Should().BeTrue();
    }

    [Fact]
    public async Task A_new_org_unit_that_breaks_the_link_is_refused()
    {
        var w = await BuildAsync();
        await RefusedAsync(await EditAsync(w.DeptAdmin, w.S, unit: w.Elsewhere), HttpStatusCode.BadRequest, WorkspaceHierarchyRules.UnitOutsideParentMessage);
        await RefusedAsync(await EditAsync(w.DeptAdmin, w.S, noUnit: true), HttpStatusCode.BadRequest, WorkspaceHierarchyRules.LinkedUnitRequiredMessage);
        await RefusedAsync(await EditAsync(w.DivAdmin, w.D, unit: w.Elsewhere), HttpStatusCode.BadRequest, WorkspaceHierarchyRules.UnitOutsideSubWorkspacesMessage);
        (await StoredAsync(w.S)).OrgUnitId.Should().Be(w.Department);
        (await StoredAsync(w.D)).OrgUnitId.Should().Be(w.Division);
        (await EditAsync(w.DeptAdmin, w.S, unit: w.Team)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await EditAsync(w.DeptAdmin, w.T, unit: w.Elsewhere)).StatusCode.Should().Be(HttpStatusCode.OK, "no link");
    }

    [Fact]
    public async Task An_org_chart_change_keeps_the_link_and_is_only_reported()
    {
        var w = await BuildAsync();
        (await GetAsync(w.Admin, w.S)).OrgUnitOutsideParent.Should().BeFalse();
        await InDbAsync(async db =>
        {
            (await db.OrgUnits.SingleAsync(u => u.Id == w.Department)).ParentId = w.Elsewhere;
            await db.SaveChangesAsync();
        });

        var seen = await GetAsync(w.Admin, w.S);
        (seen.ParentWorkspaceId, seen.OrgUnitOutsideParent).Should().Be((w.D, true));
        (await ReadAsync<List<WorkspaceListDto>>(await SendAsync(HttpMethod.Get, $"/api/workspaces/{w.D}/sub-workspaces", w.Admin)))
            .Should().ContainSingle().Which.OrgUnitOutsideParent.Should().BeTrue();
        // Nothing is refused because of it: an edit that leaves the unit alone, and the division's too.
        (await EditAsync(w.DeptAdmin, w.S)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await EditAsync(w.DivAdmin, w.D)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await PutParentAsync(w.Admin, w.S, w.D)).StatusCode.Should().Be(HttpStatusCode.OK, "the parent it already has");
    }

    // ── Who the link gives access to (SW-2; what it gives: SubWorkspaceAccessIntegrationTests) ──

    [Fact]
    public async Task The_link_changes_only_what_the_divisions_own_people_see_and_may_do()
    {
        var w = await BuildAsync();
        await ChangeAsync(w.S, x => x.ParentWorkspaceId = null);
        async Task<List<string>> Everything()
        {
            var lines = new List<string>();
            foreach (var (name, who) in w.Everyone)
            {
                var list = await ReadAsync<List<WorkspaceListDto>>(await SendAsync(HttpMethod.Get, "/api/workspaces", who));
                foreach (var x in list.Where(x => x.Id == w.D || x.Id == w.S || x.Id == w.T).OrderBy(x => x.Id))
                    lines.Add($"{name} list {x.Id} {x.CanManageSettings}");
                foreach (var id in new[] { w.D, w.S, w.T })
                {
                    var one = await GetAsync(who, id);
                    lines.Add($"{name} {id} {one?.CanManageSettings} {one?.CanCreateProjects} {one?.CanCreateActionItems}");
                    foreach (var part in new[] { "members", "project-managers", "calendar", "strategies" })
                        lines.Add($"{name} {id}/{part} {(int)(await SendAsync(HttpMethod.Get, $"/api/workspaces/{id}/{part}", who)).StatusCode}");
                }
                var projects = await SendAsync(HttpMethod.Get, $"/api/projects?workspaceId={w.S}", who);
                lines.Add($"{name} projects " + await projects.Content.ReadAsStringAsync());
            }
            return lines;
        }
        await InDbAsync(async db =>
        {
            db.Projects.Add(NewProject(w.S, "SW-1 department project", w.DeptAdmin.UserId));
            await db.SaveChangesAsync();
        });
        var before = await Everything();
        await ChangeAsync(w.S, x => x.ParentWorkspaceId = w.D);
        var after = await Everything();
        static bool OfDivision(string line) => line.StartsWith("division", StringComparison.Ordinal);
        after.Where(l => !OfDivision(l)).Should().Equal(before.Where(l => !OfDivision(l)), "nothing goes upward or sideways");
        before.Where(OfDivision).Should().NotContain(l => l.Contains("SW-1 department project"));
        after.Should().Contain(l => l.StartsWith("division admin projects ") && l.Contains("SW-1 department project"))
            .And.Contain(l => l.StartsWith("division member projects ") && l.Contains("SW-1 department project"));
        before.Should().Contain(l => l.Contains("SW-1 department project"), "otherwise the comparison shows nothing about projects");
    }
}
