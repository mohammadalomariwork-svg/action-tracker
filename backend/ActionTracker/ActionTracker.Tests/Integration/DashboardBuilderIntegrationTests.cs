using System.Net;
using System.Text.Json.Nodes;
using ActionTracker.Application.Features.Dashboards.DTOs;
using ActionTracker.Application.Permissions;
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
/// WO-2026-11 D-4 through the real pipeline: a dashboard built in one save reaches exactly its role and user, without
/// the widget hidden from the role and with figures limited to its two workspaces; the save is all or nothing and
/// refuses a stale version; Edit and Assign are split per change; a system dashboard takes only assignments; links an
/// administrator cannot see are never named and survive a save and a clone; the preview shows the caller's figures,
/// also "as" someone else.
/// </summary>
public class DashboardBuilderIntegrationTests : DashboardWidgetTestBase, IClassFixture<ActionTrackerWebApplicationFactory>
{
    public DashboardBuilderIntegrationTests(ActionTrackerWebApplicationFactory factory) : base(factory) { }

    private const string Builder = "/api/admin/dashboards";

    private static object Target(string type, string id = "") => new { targetType = type, targetId = id };

    private static object Widget(string key, int colSpan, object[]? audience = null, Guid[]? workspaces = null, Guid? id = null) => new
    {
        id, widgetKey = key, colSpan, isVisible = true, audience = audience ?? [], workspaceIds = workspaces ?? [],
    };

    private async Task<DashboardDetailDto> CreateAsync(Session who, string name)
    {
        var response = await SendAsync(HttpMethod.Post, Builder, who, new { name });
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return await ReadAsync<DashboardDetailDto>(response);
    }

    private async Task<DashboardDetailDto> GetAsync(Session who, Guid id) =>
        await ReadAsync<DashboardDetailDto>(await SendAsync(HttpMethod.Get, $"{Builder}/{id}", who));

    private async Task<string> RawAsync(Session who, Guid id) =>
        await (await SendAsync(HttpMethod.Get, $"{Builder}/{id}", who)).Content.ReadAsStringAsync();

    /// <summary>The body the builder sends: the detail as it stands, with changes applied by <paramref name="change"/>.</summary>
    private static Dictionary<string, object?> Body(DashboardDetailDto d, Action<Dictionary<string, object?>>? change = null)
    {
        var body = new Dictionary<string, object?>
        {
            ["version"] = d.Version, ["name"] = d.Name, ["description"] = d.Description, ["sortOrder"] = d.SortOrder, ["isActive"] = d.IsActive,
            ["workspaceIds"] = d.Workspaces.Select(w => w.WorkspaceId).ToList(),
            ["assignments"] = d.Assignments.Select(a => Target(Name(a.TargetType), a.TargetId)).ToList(),
            ["widgets"] = d.Widgets.Select(w => (object)new
            {
                id = w.Id, widgetKey = w.WidgetKey, title = w.Title, colSpan = w.ColSpan, settings = w.Settings, isVisible = w.IsVisible,
                workspaceIds = w.Workspaces.Select(x => x.WorkspaceId).ToList(),
                audience = w.Audience.Select(a => Target(Name(a.TargetType), a.TargetId)).ToList(),
            }).ToList(),
        };
        change?.Invoke(body);
        return body;
    }

    private static string Name(DashboardTargetType type) => type.ToString().ToLowerInvariant();

    private Task<HttpResponseMessage> SaveAsync(Session who, Guid id, object body) =>
        SendAsync(HttpMethod.Put, $"{Builder}/{id}/definition", who, body);

    private async Task<JsonNode?> DataAsync(string url, Session s)
    {
        var response = await SendAsync(HttpMethod.Get, url, s);
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, $"GET {url}: {body}");
        return JsonNode.Parse(body)!["data"];
    }

    private static int Total(JsonNode? batch, string key = "actions.stats") =>
        batch!["widgets"]!.AsArray().Single(e => e!["widgetKey"]!.GetValue<string>() == key)!["data"]!["total"]!.GetValue<int>();

    private async Task<List<DashboardViewDto>> MineAsync(Session s) =>
        await ReadAsync<List<DashboardViewDto>>(await SendAsync(HttpMethod.Get, "/api/dashboards/mine", s));

    /// <summary>A role holding View plus the given DashboardManagement actions, and the Admin role's workspace visibility is not needed.</summary>
    private async Task<string> DashboardRoleAsync(params string[] actions)
    {
        var name = "D4 role " + Unique();
        using var scope = Factory.Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>().CreateAsync(new IdentityRole(name));
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        foreach (var action in actions.Prepend("View").Distinct())
            db.RolePermissions.Add(new RolePermission
            {
                Id = Guid.NewGuid(), RoleName = name, AreaId = PermissionCatalogSeeder.AreaDashboardManagement, AreaName = "DashboardManagement",
                ActionId = action switch
                {
                    "View" => PermissionCatalogSeeder.ActionView, "Edit" => PermissionCatalogSeeder.ActionEdit,
                    "Assign" => PermissionCatalogSeeder.ActionAssign, _ => throw new ArgumentOutOfRangeException(nameof(actions)),
                },
                ActionName = action, IsActive = true, CreatedBy = "test",
            });
        await db.SaveChangesAsync();
        return name;
    }

    // ── The acceptance scenario ──────────────────────────────────────────────

    [Fact]
    public async Task A_dashboard_built_in_one_save_reaches_its_role_and_user_without_the_hidden_widget_and_limited_to_its_workspaces()
    {
        var w = await BuildWorldAsync();
        var n = w.Suffix;
        var other = await SignInAsync($"d4.admin2.{n}", AppRoles.Admin);   // the one user: sees every workspace
        var roleId = await RoleIdAsync(AppRoles.WorkspaceAdmin);
        using (var scope = Factory.Services.CreateScope())
        {
            // A third public workspace with one item: the user sees more than the two linked workspaces.
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var gamma = new Workspace { Id = Guid.NewGuid(), Title = $"Gamma {n}", OrganizationUnit = "D4", CreatedAt = DateTime.UtcNow };
            db.Workspaces.Add(gamma);
            db.ActionItems.Add(new ActionItem
            {
                Id = Guid.NewGuid(), ActionId = $"ACT-D4-{n}", Title = $"Gamma item {n}", Description = "", WorkspaceId = gamma.Id,
                IsStandalone = true, Status = ActionStatus.ToDo, Priority = ActionPriority.Medium,
                DueDate = DateTime.UtcNow.Date.AddDays(5), CreatedAt = DateTime.UtcNow, UpdatedAt = DateTime.UtcNow,
            });
            await db.SaveChangesAsync();
        }
        var created = await CreateAsync(w.Admin, $"Team board {n}");

        // Built from the palette: three widgets, one hidden from the role (its audience names only the user).
        var saved = await SaveAsync(w.Admin, created.Id, Body(created, b =>
        {
            b["isActive"] = true;
            b["workspaceIds"] = new[] { w.A, w.B };
            b["assignments"] = new[] { Target("role", roleId), Target("user", other.UserId) };
            b["widgets"] = new[]
            {
                Widget("actions.stats", 3),
                Widget("actions.by-priority", 1, audience: [Target("user", other.UserId)]),
                Widget("actions.status", 2),
            };
        }));
        saved.StatusCode.Should().Be(HttpStatusCode.OK, await saved.Content.ReadAsStringAsync());
        var board = await ReadAsync<DashboardDetailDto>(saved);
        var hidden = board.Widgets.Single(x => x.WidgetKey == "actions.by-priority").Id;

        // The role's users: the tab, without the hidden widget, figures of A (the only linked workspace they see).
        foreach (var roleUser in new[] { w.WsAdmin, w.RefA })
        {
            var mine = (await MineAsync(roleUser)).Single(d => d.Id == board.Id);
            mine.Widgets.Select(x => x.WidgetKey).Should().Equal("actions.stats", "actions.status");
            Total(await DataAsync($"/api/dashboards/{board.Id}/data", roleUser)).Should().Be(7, "workspace A's seven live items");
            (await StatusAsync(HttpMethod.Get, $"/api/dashboards/{board.Id}/widgets/{hidden}/data", roleUser)).Should().Be(HttpStatusCode.NotFound);
        }

        // The user: every widget; figures of A and B only — what the standard dashboard shows for A plus for B.
        (await MineAsync(other)).Single(d => d.Id == board.Id).Widgets.Select(x => x.WidgetKey)
            .Should().Equal("actions.stats", "actions.by-priority", "actions.status");
        var standard = (await MineAsync(other)).Single(d => d.SystemKey == "actions").Id;
        var onlyA = Total(await DataAsync($"/api/dashboards/{standard}/data?workspaceId={w.A}", other));
        var onlyB = Total(await DataAsync($"/api/dashboards/{standard}/data?workspaceId={w.B}", other));
        var everything = Total(await DataAsync($"/api/dashboards/{standard}/data", other));
        Total(await DataAsync($"/api/dashboards/{board.Id}/data", other)).Should().Be(onlyA + onlyB).And.BeLessThan(everything);

        // Nobody else: not the builder, not a member of A, not the private workspace's member.
        foreach (var outsider in new[] { w.Admin, w.Member, w.PMember })
        {
            (await MineAsync(outsider)).Should().NotContain(d => d.Id == board.Id);
            (await StatusAsync(HttpMethod.Get, $"/api/dashboards/{board.Id}/data", outsider)).Should().Be(HttpStatusCode.NotFound);
        }
    }

    // ── All or nothing, and the version ──────────────────────────────────────

    [Fact]
    public async Task A_save_that_fails_partway_leaves_the_dashboard_exactly_as_it_was()
    {
        var admin = await SignInAsync($"d4.partial.{Unique()}", AppRoles.Admin);
        var created = await CreateAsync(admin, $"Partial {Unique()}");
        var before = await RawAsync(admin, created.Id);

        var response = await SaveAsync(admin, created.Id, Body(created, b =>
        {
            b["name"] = "Renamed";
            b["assignments"] = new[] { Target("everyone") };
            b["widgets"] = new[] { Widget("actions.stats", 3), Widget("actions.status", 1), new { widgetKey = "actions.recent", colSpan = 1, settings = new { topN = 0 } } };
        }));

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MessageAsync(response)).Should().StartWith("Widget 3 (");
        (await RawAsync(admin, created.Id)).Should().Be(before, "nothing of the save landed — not the name, the assignment or the first two widgets");
    }

    [Fact]
    public async Task A_save_built_on_an_older_version_is_409_with_the_reason()
    {
        var admin = await SignInAsync($"d4.stale.{Unique()}", AppRoles.Admin);
        var created = await CreateAsync(admin, $"Stale {Unique()}");
        (await SaveAsync(admin, created.Id, Body(created, b => b["description"] = "first"))).StatusCode.Should().Be(HttpStatusCode.OK);

        var response = await SaveAsync(admin, created.Id, Body(created, b => b["description"] = "second"));
        response.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await MessageAsync(response)).Should().Contain("changed by someone else");
        (await GetAsync(admin, created.Id)).Description.Should().Be("first");
    }

    // ── Edit and Assign ──────────────────────────────────────────────────────

    [Fact]
    public async Task Each_part_of_a_save_needs_its_own_permission_and_a_view_only_holder_saves_nothing()
    {
        var n = Unique();
        var admin    = await SignInAsync($"d4.perm.admin.{n}", AppRoles.Admin);
        var reader   = await SignInAsync($"d4.perm.reader.{n}", await DashboardRoleAsync());
        var editor   = await SignInAsync($"d4.perm.editor.{n}", await DashboardRoleAsync("Edit"));
        var assigner = await SignInAsync($"d4.perm.assigner.{n}", await DashboardRoleAsync("Assign"));
        var team     = await SignInAsync($"d4.perm.team.{n}", AppRoles.TeamMember);
        var created = await CreateAsync(admin, $"Permissions {n}");

        // A holder of View only reads the list and the dashboard, and saves nothing — not even an unchanged draft.
        (await StatusAsync(HttpMethod.Get, Builder, reader)).Should().Be(HttpStatusCode.OK);
        (await StatusAsync(HttpMethod.Get, $"{Builder}/{created.Id}", reader)).Should().Be(HttpStatusCode.OK);
        var asReader = await SaveAsync(reader, created.Id, Body(created));
        asReader.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await MessageAsync(asReader)).Should().Contain("DashboardManagement.Edit or DashboardManagement.Assign");

        // Edit without Assign: the layout yes, the audience no.
        var noAssign = await SaveAsync(editor, created.Id, Body(created, b => b["assignments"] = new[] { Target("everyone") }));
        noAssign.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await MessageAsync(noAssign)).Should().Contain("DashboardManagement.Assign");
        var layout = await SaveAsync(editor, created.Id, Body(created, b => b["widgets"] = new[] { Widget("actions.stats", 3) }));
        layout.StatusCode.Should().Be(HttpStatusCode.OK, await layout.Content.ReadAsStringAsync());
        var current = await ReadAsync<DashboardDetailDto>(layout);

        // Assign without Edit: the audience yes, the layout no.
        var noEdit = await SaveAsync(assigner, created.Id, Body(current, b => b["name"] = "Mine"));
        noEdit.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await MessageAsync(noEdit)).Should().Contain("DashboardManagement.Edit");
        (await SaveAsync(assigner, created.Id, Body(current, b => b["assignments"] = new[] { Target("everyone") })))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        // Without the area: refused at the door, the preview too.
        (await StatusAsync(HttpMethod.Get, Builder, team)).Should().Be(HttpStatusCode.Forbidden);
        (await StatusAsync(HttpMethod.Put, $"{Builder}/{created.Id}/definition", team, Body(current))).Should().Be(HttpStatusCode.Forbidden);
        (await StatusAsync(HttpMethod.Post, $"{Builder}/preview", team, new { widgets = Array.Empty<object>() })).Should().Be(HttpStatusCode.Forbidden);
        (await StatusAsync(HttpMethod.Post, $"{Builder}/preview", reader, new { widgets = Array.Empty<object>() })).Should().Be(HttpStatusCode.OK);
    }

    // ── System dashboards ────────────────────────────────────────────────────

    [Fact]
    public async Task A_system_dashboard_takes_only_assignments_and_its_clone_can_be_edited()
    {
        var admin = await SignInAsync($"d4.system.{Unique()}", AppRoles.Admin);
        var id = await SeedDashboardAsync($"System {Unique()}", system: true, widgets: ["actions.stats", "actions.status"]);
        var system = await GetAsync(admin, id);

        var rename = await SaveAsync(admin, id, Body(system, b => b["name"] = "Mine"));
        rename.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await MessageAsync(rename)).Should().Contain("system dashboard").And.Contain("Only its assignments can change");
        (await SaveAsync(admin, id, Body(system, b => b["widgets"] = new[] { Widget("actions.stats", 3) }))).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await StatusAsync(HttpMethod.Delete, $"{Builder}/{id}", admin)).Should().Be(HttpStatusCode.Conflict);

        var assigned = await SaveAsync(admin, id, Body(system, b => b["assignments"] = new[] { Target("user", admin.UserId) }));
        assigned.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadAsync<DashboardDetailDto>(assigned)).Assignments.Select(a => a.TargetId).Should().Equal(admin.UserId);

        var clone = await ReadAsync<DashboardDetailDto>(await SendAsync(HttpMethod.Post, $"{Builder}/{id}/clone", admin, new { }));
        clone.IsSystem.Should().BeFalse();
        (await SaveAsync(admin, clone.Id, Body(clone, b => { b["name"] = $"Edited copy {Unique()}"; b["widgets"] = new[] { Widget("actions.status", 3) }; })))
            .StatusCode.Should().Be(HttpStatusCode.OK);
    }

    // ── Hidden workspaces ────────────────────────────────────────────────────

    [Fact]
    public async Task Workspaces_the_administrator_cannot_see_are_never_named_and_survive_a_save_a_clone_and_a_preview()
    {
        var w = await BuildWorldAsync();
        var created = await CreateAsync(w.Admin, $"Hidden {w.Suffix}");
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.DashboardWorkspaces.AddRange(
                new DashboardWorkspace { DashboardId = created.Id, WorkspaceId = w.A },
                new DashboardWorkspace { DashboardId = created.Id, WorkspaceId = w.P });   // private: the Admin is not part of it
            await db.SaveChangesAsync();
        }
        var vault = $"Vault {w.Suffix}";

        var raw = await RawAsync(w.Admin, created.Id);
        raw.Should().NotContain(vault).And.NotContain(w.P.ToString());
        var detail = await GetAsync(w.Admin, created.Id);
        detail.HiddenWorkspaceCount.Should().Be(1);

        var saved = await SaveAsync(w.Admin, created.Id, Body(detail, b =>
        {
            b["workspaceIds"] = new[] { w.B };
            b["widgets"] = new[] { Widget("actions.stats", 3) };
        }));
        var savedRaw = await saved.Content.ReadAsStringAsync();
        saved.StatusCode.Should().Be(HttpStatusCode.OK, savedRaw);
        savedRaw.Should().NotContain(vault).And.NotContain(w.P.ToString());

        var clone = await SendAsync(HttpMethod.Post, $"{Builder}/{created.Id}/clone", w.Admin, new { });
        var cloneRaw = await clone.Content.ReadAsStringAsync();
        cloneRaw.Should().NotContain(vault).And.NotContain(w.P.ToString());
        var cloneId = (await ReadAsync<DashboardDetailDto>(clone)).Id;

        var preview = await SendAsync(HttpMethod.Post, $"{Builder}/preview", w.Admin, new
        {
            dashboardId = created.Id, name = "x", isActive = true, workspaceIds = new[] { w.B }, assignments = Array.Empty<object>(),
            widgets = new[] { Widget("actions.stats", 3) },
        });
        (await preview.Content.ReadAsStringAsync()).Should().NotContain(vault).And.NotContain(w.P.ToString());

        using var check = Factory.Services.CreateScope();
        var links = check.ServiceProvider.GetRequiredService<AppDbContext>().DashboardWorkspaces.AsNoTracking();
        (await links.Where(x => x.DashboardId == created.Id).Select(x => x.WorkspaceId).ToListAsync())
            .Should().BeEquivalentTo(new[] { w.B, w.P }, "A was removed, B added, the hidden P kept");
        (await links.Where(x => x.DashboardId == cloneId).Select(x => x.WorkspaceId).ToListAsync())
            .Should().BeEquivalentTo(new[] { w.B, w.P });
    }

    // ── The preview ──────────────────────────────────────────────────────────

    [Fact]
    public async Task Preview_as_another_user_shows_their_layout_with_the_callers_figures_never_theirs()
    {
        var w = await BuildWorldAsync();
        var draft = new
        {
            name = "Preview board", isActive = true, sortOrder = 0,
            workspaceIds = Array.Empty<Guid>(),
            assignments = new[] { Target("user", w.Member.UserId) },
            widgets = new[] { Widget("actions.stats", 3), Widget("strategy.stats", 3), Widget("actions.status", 1, audience: [Target("user", w.WsAdmin.UserId)]) },
        };

        async Task<JsonNode> PreviewAsync(object body)
        {
            var response = await SendAsync(HttpMethod.Post, $"{Builder}/preview", w.Admin, body);
            var text = await response.Content.ReadAsStringAsync();
            response.StatusCode.Should().Be(HttpStatusCode.OK, text);
            return JsonNode.Parse(text)!["data"]!;
        }

        var mine = await PreviewAsync(draft);
        var asMember = await PreviewAsync(new { draft.name, draft.isActive, draft.sortOrder, draft.workspaceIds, draft.assignments, draft.widgets, @as = Target("user", w.Member.UserId) });

        // Their layout: the tab, actions.stats only (strategy needs a permission they lack; the third is for someone else).
        asMember["getsThisDashboard"]!.GetValue<bool>().Should().BeTrue();
        asMember["tabs"]!.AsArray().Should().Contain(t => t!["isThis"]!.GetValue<bool>());
        var widgets = asMember["widgets"]!.AsArray();
        widgets.Select(x => x!["shown"]!.GetValue<bool>()).Should().Equal(true, false, false);
        widgets[1]!["hiddenReason"]!.GetValue<string>().Should().Be("permission");
        widgets[2]!["hiddenReason"]!.GetValue<string>().Should().Be("audience");

        // The figure is the Admin's own — the same as without "as" — and not the member's (who sees only A).
        var callers = mine["widgets"]![0]!["data"]!.ToJsonString();
        widgets[0]!["data"]!.ToJsonString().Should().Be(callers);
        widgets[0]!["data"]!["total"]!.GetValue<int>().Should().BeGreaterThan(7, "the Admin sees every workspace; the member would see A's seven");
        asMember["workspaces"]!.AsArray().Select(o => o!["id"]!.GetValue<Guid>())
            .Should().BeEquivalentTo(mine["workspaces"]!.AsArray().Select(o => o!["id"]!.GetValue<Guid>()), "the workspace choice is the caller's own");
    }
}
