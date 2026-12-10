using System.Net;
using System.Text.Json.Nodes;
using ActionTracker.Application.Features.Dashboards.DTOs;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// WO-2026-11 D-3 through the real pipeline: the standard dashboards a start seeds and what each kind of
/// person gets of them; a dashboard an Admin makes through the API reaching exactly the people it is
/// assigned to, with their own widgets and its workspace's figures; and the workspace a viewer chooses,
/// which narrows every figure and drill-down like a link and never widens anything.
/// </summary>
public class SystemDashboardsIntegrationTests : DashboardWidgetTestBase, IClassFixture<ActionTrackerWebApplicationFactory>
{
    public SystemDashboardsIntegrationTests(ActionTrackerWebApplicationFactory factory) : base(factory) { }

    private static readonly int Done = (int)ActionStatus.Done;

    private async Task<JsonNode?> DataAsync(string url, Session s)
    {
        var response = await SendAsync(HttpMethod.Get, url, s);
        var body = await response.Content.ReadAsStringAsync();
        response.StatusCode.Should().Be(HttpStatusCode.OK, $"GET {url}: {body}");
        return JsonNode.Parse(body)!["data"];
    }

    private async Task<List<DashboardViewDto>> MineAsync(Session s) =>
        await ReadAsync<List<DashboardViewDto>>(await SendAsync(HttpMethod.Get, "/api/dashboards/mine", s));

    private static List<string> Tabs(IEnumerable<DashboardViewDto> mine) =>
        mine.Where(d => d.IsSystem && d.SystemKey is "overview" or "actions" or "projects" or "strategy")
            .Where(d => d.Widgets.Count > 0).Select(d => d.Name).ToList();

    private static JsonNode? DataOf(JsonNode? batch, string key) =>
        batch!["widgets"]!.AsArray().Single(e => e!["widgetKey"]!.GetValue<string>() == key)!["data"];

    private static int Int(JsonNode? node, string property) => node![property]!.GetValue<int>();

    private static List<Guid> Options(JsonNode? batch) =>
        batch!["workspaces"]!.AsArray().Select(o => o!["id"]!.GetValue<Guid>()).ToList();

    private static Session Persona(World w, string name) => name switch
    {
        "admin" => w.Admin, "wsadmin" => w.WsAdmin, "member" => w.Member, "leadpm" => w.LeadPm, "projectonly" => w.ProjectOnly,
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    // ── The seeded dashboards ────────────────────────────────────────────────

    [Fact]
    public async Task The_start_seeds_the_standard_dashboards_and_each_kind_of_person_gets_the_tabs_they_had()
    {
        var n = Unique();
        var team   = await SignInAsync($"d3.team.{n}", AppRoles.TeamMember);
        var admin  = await SignInAsync($"d3.admin.{n}", AppRoles.Admin);
        var viewer = await SignInAsync($"d3.viewer.{n}", AppRoles.Viewer);

        var asTeam = await MineAsync(team);
        Tabs(asTeam).Should().Equal("Overview", "Action Items", "Projects");
        asTeam.Single(d => d.SystemKey == "overview").Widgets.Select(w => w.WidgetKey).Should()
            .Equal("actions.summary", "actions.my-actions", "staff.team-activity", "actions.recent");

        var asAdmin = await MineAsync(admin);
        Tabs(asAdmin).Should().Equal("Overview", "Action Items", "Projects", "Strategy");
        asAdmin.Single(d => d.SystemKey == "overview").Widgets[0].WidgetKey.Should().Be("projects.portfolio");

        (await StatusAsync(HttpMethod.Get, "/api/dashboards/mine", viewer)).Should().Be(HttpStatusCode.Forbidden, "no Dashboard.View");
    }

    [Fact]
    public async Task An_Admin_assigns_a_dashboard_to_everyone_without_an_id_and_the_response_names_it()
    {
        var n = Unique();
        var admin = await SignInAsync($"d3.every.admin.{n}", AppRoles.Admin);
        var team  = await SignInAsync($"d3.every.team.{n}", AppRoles.TeamMember);
        var board = await SeedDashboardAsync($"D3 notices {n}", widgets: ["actions.status"]);
        var url = $"/api/admin/dashboards/{board}/assignments";

        var detail = await ReadAsync<DashboardDetailDto>(await SendAsync(HttpMethod.Put, url, admin,
            new { targets = new[] { new { targetType = "everyone" } } }));
        detail.Assignments.Should().ContainSingle(a => a.TargetType == DashboardTargetType.Everyone && a.Name == "Everyone");
        (await MineAsync(team)).Should().Contain(d => d.Id == board && d.AssignedVia == DashboardTargetType.Everyone);

        // Any other target still needs its id, and the answer names the field.
        var refused = await SendAsync(HttpMethod.Put, url, admin, new { targets = new[] { new { targetType = "role" } } });
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await refused.Content.ReadAsStringAsync()).Should().Contain("'Target Id' must not be empty");
    }

    // ── A dashboard made through the API ─────────────────────────────────────

    /// <summary>The package's test: what an Admin defines appears for the people it is assigned to, and for nobody else.</summary>
    [Fact]
    public async Task A_custom_dashboard_reaches_exactly_its_role_user_and_group_with_their_widgets_and_its_workspaces_figures()
    {
        var w = await BuildWorldAsync();
        var n = w.Suffix;

        async Task<Guid> MakeAsync(string name, DashboardTargetType type, string targetId)
        {
            var created = await ReadAsync<DashboardDetailDto>(await SendAsync(HttpMethod.Post, "/api/admin/dashboards", w.Admin, new { name = $"{name} {n}" }));
            foreach (var key in new[] { "actions.stats", "strategy.stats" })
                (await StatusAsync(HttpMethod.Post, $"/api/admin/dashboards/{created.Id}/widgets", w.Admin, new { widgetKey = key })).Should().Be(HttpStatusCode.Created);
            (await StatusAsync(HttpMethod.Put, $"/api/admin/dashboards/{created.Id}/workspaces", w.Admin, new { workspaceIds = new[] { w.A } })).Should().Be(HttpStatusCode.OK);
            (await StatusAsync(HttpMethod.Put, $"/api/admin/dashboards/{created.Id}/assignments", w.Admin,
                new { targets = new[] { new { targetType = type, targetId } } })).Should().Be(HttpStatusCode.OK);
            return created.Id;
        }

        var group = await ReadAsync<UserGroupDetailDto>(await SendAsync(HttpMethod.Post, "/api/admin/user-groups", w.Admin, new { name = $"D3 group {n}" }));
        (await StatusAsync(HttpMethod.Post, $"/api/admin/user-groups/{group.Id}/members", w.Admin, new { userIds = new[] { w.LeadPm.UserId } })).Should().Be(HttpStatusCode.OK);

        var forRole  = await MakeAsync("Role board", DashboardTargetType.Role, await RoleIdAsync(AppRoles.WorkspaceAdmin));
        var forUser  = await MakeAsync("User board", DashboardTargetType.User, w.Member.UserId);
        var forGroup = await MakeAsync("Group board", DashboardTargetType.Group, group.Id.ToString());

        var expected = new (Session Who, string Name, Guid[] Boards)[]
        {
            (w.WsAdmin, "workspace admin", [forRole]), (w.RefA, "second workspace admin", [forRole]),
            (w.Member, "member", [forUser]), (w.LeadPm, "lead PM (group)", [forGroup]),
            (w.ProjectOnly, "nobody's target", []), (w.Admin, "the Admin who made them", []),
        };
        foreach (var (who, name, boards) in expected)
        {
            var mine = await MineAsync(who);
            mine.Where(d => d.Id == forRole || d.Id == forUser || d.Id == forGroup).Select(d => d.Id).Should().Equal(boards, name);
            foreach (var board in new[] { forRole, forUser, forGroup })
                (await StatusAsync(HttpMethod.Get, $"/api/dashboards/{board}/data", who))
                    .Should().Be(boards.Contains(board) ? HttpStatusCode.OK : HttpStatusCode.NotFound, $"{name}: data of a dashboard that is (not) theirs");
        }

        // Only the widgets each may see: strategy.stats needs StrategicPlans.View, which a Team Member lacks.
        (await MineAsync(w.WsAdmin)).Single(d => d.Id == forRole).Widgets.Select(x => x.WidgetKey).Should().Equal("actions.stats", "strategy.stats");
        (await MineAsync(w.Member)).Single(d => d.Id == forUser).Widgets.Select(x => x.WidgetKey).Should().Equal("actions.stats");

        // The figures follow the link to workspace A: its seven items, and none for a lead PM who sees nothing of A.
        Int(DataOf(await DataAsync($"/api/dashboards/{forRole}/data", w.WsAdmin), "actions.stats"), "total").Should().Be(7);
        Int(DataOf(await DataAsync($"/api/dashboards/{forUser}/data", w.Member), "actions.stats"), "total").Should().Be(7);
        Int(DataOf(await DataAsync($"/api/dashboards/{forGroup}/data", w.LeadPm), "actions.stats"), "total").Should().Be(0);
    }

    // ── The chosen workspace ─────────────────────────────────────────────────

    [Theory]
    [InlineData("admin", "A", "B")]
    [InlineData("wsadmin", "A")]
    [InlineData("member", "A")]
    [InlineData("leadpm", "B")]          // sees nothing of B but their own project
    [InlineData("projectonly", "P")]     // a private workspace, through a project role
    public async Task Choosing_a_workspace_shows_exactly_what_a_link_to_it_shows_and_the_offer_stays_the_same(string persona, params string[] workspaces)
    {
        var w = await BuildWorldAsync();
        var s = Persona(w, persona);
        var (board, _) = await DashboardForAsync(s.UserId, ProviderKeys);
        var open = await DataAsync($"/api/dashboards/{board}/data", s);
        var inWorld = new Dictionary<Guid, string> { [w.A] = "A", [w.B] = "B", [w.P] = "P" };
        Options(open).Where(inWorld.ContainsKey).Select(id => inWorld[id]).Should().BeEquivalentTo(workspaces, "the workspaces whose data they can see");

        foreach (var name in workspaces)
        {
            var id = inWorld.Single(x => x.Value == name).Key;
            var chosen = await DataAsync($"/api/dashboards/{board}/data?workspaceId={id}", s);
            var (linkedBoard, linkedIds) = await DashboardForAsync(s.UserId, ProviderKeys, links: [id]);
            var linked = await DataAsync($"/api/dashboards/{linkedBoard}/data", s);

            foreach (var entry in linked!["widgets"]!.AsArray())
            {
                var key = entry!["widgetKey"]!.GetValue<string>();
                JsonNode.DeepEquals(DataOf(chosen, key), entry["data"]).Should().BeTrue($"{key}: chosen {name} = linked to {name}");
            }
            Options(chosen).Should().Equal(Options(open), "the selector offers the same list whatever is chosen");
            Options(linked).Should().Equal([id], "a dashboard linked to one workspace covers that one");
            _ = linkedIds;
        }
    }

    [Theory]
    [InlineData("admin", "A")]
    [InlineData("member", "A")]
    [InlineData("leadpm", "B")]
    [InlineData("projectonly", "P")]
    public async Task Under_a_chosen_workspace_a_figure_still_equals_its_drilldown(string persona, string workspace)
    {
        var w = await BuildWorldAsync();
        var s = Persona(w, persona);
        var id = workspace switch { "A" => w.A, "B" => w.B, _ => w.P };
        // Their own item outside any project of the workspace: "my actions" counts it only when nothing narrows
        // the dashboard, so for someone who reaches the workspace through a project alone the list must leave it out too.
        await AddStandaloneItemAsync(id, s.UserId);
        var (board, ids) = await DashboardForAsync(s.UserId, ["actions.stats", "actions.by-due", "actions.my-actions"]);
        var batch = await DataAsync($"/api/dashboards/{board}/data?workspaceId={id}", s);

        async Task Check(string key, string query, int figure) =>
            Int(await DataAsync($"/api/dashboards/{board}/widgets/{ids[key]}/items?pageSize=1&workspaceId={id}&{query}", s), "totalCount")
                .Should().Be(figure, $"{key} ?{query}");

        var stats = DataOf(batch, "actions.stats")!;
        await Check("actions.stats", "", Int(stats, "total"));
        await Check("actions.stats", "openOnly=true", Int(stats, "open"));
        await Check("actions.stats", $"status={Done}", Int(stats, "completed"));
        foreach (var slice in DataOf(batch, "actions.by-due")!["byDue"]!.AsArray())
            await Check("actions.by-due", $"dueBucket={slice!["key"]!.GetValue<string>()}", Int(slice, "count"));
        var mine = DataOf(batch, "actions.my-actions")!;
        await Check("actions.my-actions", "mine=true", Int(mine, "total"));
        await Check("actions.my-actions", "mine=true&openOnly=true", Int(mine, "open"));
        Int(stats, "total").Should().BeGreaterThan(0);
    }

    private async Task AddStandaloneItemAsync(Guid workspaceId, string assigneeId)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var item = new ActionItem
        {
            Id = Guid.NewGuid(), ActionId = "ACT-D3-" + Unique(), Title = "Own item", Description = "", WorkspaceId = workspaceId,
            IsStandalone = true, Status = ActionStatus.ToDo, Priority = ActionPriority.Medium, DueDate = DateTime.UtcNow.Date.AddDays(4),
            CreatedAt = DateTime.UtcNow,
        };
        item.Assignees.Add(new ActionItemAssignee { ActionItemId = item.Id, UserId = assigneeId });
        db.ActionItems.Add(item);
        await db.SaveChangesAsync();
    }

    [Fact]
    public async Task A_workspace_the_viewer_cannot_see_is_never_offered_and_choosing_it_anyway_shows_nothing()
    {
        var w = await BuildWorldAsync();
        var keys = new[] { "actions.stats", "actions.my-actions", "projects.stats", "actions.recent", "risks.top-open" };
        var (open, openIds) = await DashboardForAsync(w.Admin.UserId, keys);
        var (toA, _) = await DashboardForAsync(w.Admin.UserId, keys, links: [w.A]);

        Options(await DataAsync($"/api/dashboards/{open}/data", w.Admin)).Should().Contain([w.A, w.B]).And.NotContain(w.P, "Vault is private");
        Options(await DataAsync($"/api/dashboards/{toA}/data", w.Admin)).Should().Equal(w.A);

        // Private; a workspace outside the dashboard's link; one that does not exist.
        foreach (var (board, id) in new[] { (open, w.P), (toA, w.B), (open, Guid.NewGuid()) })
        {
            var batch = await DataAsync($"/api/dashboards/{board}/data?workspaceId={id}", w.Admin);
            Int(DataOf(batch, "actions.stats"), "total").Should().Be(0);
            Int(DataOf(batch, "actions.my-actions"), "total").Should().Be(0);
            Int(DataOf(batch, "projects.stats"), "total").Should().Be(0);
            Int(DataOf(batch, "actions.recent"), "totalCount").Should().Be(0);
            Int(DataOf(batch, "risks.top-open"), "total").Should().Be(0);
        }
        Int(await DataAsync($"/api/dashboards/{open}/widgets/{openIds["actions.stats"]}/items?pageSize=1&workspaceId={w.P}", w.Admin), "totalCount").Should().Be(0);
        Int((await DataAsync($"/api/dashboards/{open}/widgets/{openIds["actions.stats"]}/data?workspaceId={w.P}", w.Admin))!["data"], "total").Should().Be(0);
    }

    /// <summary>
    /// WO-2026-15 DB-2: a dashboard of strategy widgets only offers the workspaces like any other — its figures follow
    /// the plans linked to the workspace chosen (before DB-2 it offered none).
    /// </summary>
    [Fact]
    public async Task A_dashboard_of_strategy_widgets_only_offers_the_workspaces_like_any_other()
    {
        var w = await BuildWorldAsync();
        var (strategy, _) = await DashboardForAsync(w.Admin.UserId, WidgetCatalog.All.Where(x => x.TakesYear).Select(x => x.Key));
        var (mixed, _) = await DashboardForAsync(w.Admin.UserId, ["strategy.stats", "projects.stats"]);

        Options(await DataAsync($"/api/dashboards/{strategy}/data", w.Admin)).Should().Contain([w.A, w.B]).And.NotContain(w.P, "Vault is private");
        Options(await DataAsync($"/api/dashboards/{mixed}/data", w.Admin)).Should().Contain([w.A, w.B]);
    }
}
