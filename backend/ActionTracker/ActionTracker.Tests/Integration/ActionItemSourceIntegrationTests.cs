using System.Net;
using System.Text.Json;
using ActionTracker.Application.Features.ActionItems;
using ActionTracker.Application.Features.ActionItems.DTOs;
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
/// WO-2026-12 F-5 through the real pipeline: the VP role and its default grants as the host seeds
/// them, an action item's source on create / PUT (rules, rights, Done 422, closed project 409), the
/// <c>source</c> and <c>createdByOfficeOf</c> list filters on the action-item list, My Actions and a
/// widget's drill-down list, and a private workspace.
/// </summary>
public class ActionItemSourceIntegrationTests : DashboardsIntegrationTestBase, IClassFixture<ActionTrackerWebApplicationFactory>
{
    public ActionItemSourceIntegrationTests(ActionTrackerWebApplicationFactory factory) : base(factory) { }

    private static DateTime Today => ActionItemActualDates.Today("Asia/Dubai", DateTime.UtcNow);
    private static string Day(DateTime d) => d.ToString("yyyy-MM-dd");

    private static async Task<JsonElement> DataAsync(HttpResponseMessage response)
    {
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("data").Clone();
    }

    private Task<HttpResponseMessage> CreateAsync(Session as_, Guid workspaceId, object? extra = null, string title = "F-5 item")
    {
        var body = new Dictionary<string, object?>
        {
            ["title"] = title, ["description"] = "", ["workspaceId"] = workspaceId,
            ["assigneeIds"] = new[] { as_.UserId }, ["priority"] = "medium", ["dueDate"] = Friday,
        };
        if (extra is not null)
            foreach (var p in extra.GetType().GetProperties()) body[p.Name] = p.GetValue(extra);
        return SendAsync(HttpMethod.Post, "/api/action-items", as_, body);
    }

    private async Task<Guid> CreatedIdAsync(Session as_, Guid workspaceId, object? extra = null, string title = "F-5 item")
    {
        var response = await CreateAsync(as_, workspaceId, extra, title);
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await ReadAsync<ActionItemResponseDto>(response)).Id;
    }

    private async Task<JsonElement> GetAsync(Guid id, Session as_)
    {
        var response = await SendAsync(HttpMethod.Get, $"/api/action-items/{id}", as_);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await DataAsync(response);
    }

    private static string? Prop(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind != JsonValueKind.Null ? v.ToString() : null;

    private async Task<List<string>> TitlesAsync(string url, Session as_)
    {
        var response = await SendAsync(HttpMethod.Get, url, as_);
        response.StatusCode.Should().Be(HttpStatusCode.OK, url);
        var data = await DataAsync(response);
        return data.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("title").GetString()!).OrderBy(t => t).ToList();
    }

    private async Task GrantVpAsync(string userId)
    {
        using var scope = Factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var user = await users.FindByIdAsync(userId);
        (await users.AddToRoleAsync(user!, AppRoles.VP)).Succeeded.Should().BeTrue();
    }

    private async Task<Guid> AddProjectItemAsync(Session owner, Guid workspaceId, ProjectStatus status)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var project = new Project
        {
            Id = Guid.NewGuid(), ProjectCode = "PRJ-F5-" + Unique()[..4], Name = "F-5 project", WorkspaceId = workspaceId,
            ProjectType = ProjectType.Operational, Status = status, Priority = ActionPriority.Medium,
            ProjectManagerUserId = owner.UserId, PlannedStartDate = Today.AddDays(-30), PlannedEndDate = Today.AddDays(60),
            Currency = "AED", CreatedBy = owner.UserId, CreatedAt = DateTime.UtcNow,
        };
        var item = new ActionItem
        {
            Id = Guid.NewGuid(), ActionId = "ACT-F5-" + Unique()[..4], Title = "F-5 project item", Description = "",
            WorkspaceId = workspaceId, ProjectId = project.Id, IsStandalone = false, Status = ActionStatus.InProgress,
            Priority = ActionPriority.Medium, DueDate = Today.AddDays(5), CreatedByUserId = owner.UserId, CreatedAt = DateTime.UtcNow,
        };
        db.Projects.Add(project);
        db.ActionItems.Add(item);
        await db.SaveChangesAsync();
        return item.Id;
    }

    // ── The VP role ──────────────────────────────────────────────────────────

    [Fact]
    public async Task The_host_seeds_the_VP_role_with_its_eleven_default_grants()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await db.Roles.CountAsync(r => r.NormalizedName == "VP")).Should().Be(1);

        var grants = await db.RolePermissions.AsNoTracking()
            .Where(rp => rp.RoleName == AppRoles.VP && rp.IsActive && !rp.IsDeleted)
            .Select(rp => rp.AreaName + "." + rp.ActionName)
            .ToListAsync();
        grants.Should().BeEquivalentTo(
            "Dashboard.View", "Workspaces.View", "Projects.View", "Milestones.View", "ActionItems.View",
            "StrategicObjectives.View", "KPIs.View", "StrategicPlans.View", "KpiActuals.View", "ActionItems.Create",
            // WO-2026-13 O-1: every role holding ActionItems.Create also gets OutlookAddin.Use.
            "OutlookAddin.Use");
    }

    [Fact]
    public async Task A_VP_reads_and_creates_but_cannot_edit_without_more_grants()
    {
        var vp = await SignInAsync("f5vp-rights", AppRoles.VP);
        var ws = await AddWorkspaceAsync("F-5 VP rights", [], [vp.UserId]);

        var id = await CreatedIdAsync(vp, ws, new { source = "meeting", sourceReference = "MoM 03-Nov" });
        (await StatusAsync(HttpMethod.Get, $"/api/action-items/{id}", vp)).Should().Be(HttpStatusCode.OK);
        (await StatusAsync(HttpMethod.Get, "/api/dashboards/mine", vp)).Should().Be(HttpStatusCode.OK);
        (await StatusAsync(HttpMethod.Put, $"/api/action-items/{id}", vp, new { id, source = "email" })).Should().Be(HttpStatusCode.Forbidden,
            "the VP role has no ActionItems.Edit by default");
        (await StatusAsync(HttpMethod.Post, "/api/projects", vp, new { name = "x" })).Should().Be(HttpStatusCode.Forbidden);
    }

    // ── Source on create ─────────────────────────────────────────────────────

    [Fact]
    public async Task An_item_created_without_a_source_reads_Manual()
    {
        var me = await SignInAsync("f5-manual", AppRoles.TeamMember);
        var ws = await AddWorkspaceAsync("F-5 manual", [me.UserId], []);
        var id = await CreatedIdAsync(me, ws);

        var data = await GetAsync(id, me);
        Prop(data, "source").Should().Be("manual");
        data.GetProperty("sourceCode").GetInt32().Should().Be(0);
        Prop(data, "sourceLabel").Should().Be("Manual");
        Prop(data, "sourceReference").Should().BeNull();
        Prop(data, "sourceDate").Should().BeNull();
    }

    [Fact]
    public async Task An_item_keeps_the_source_reference_and_date_it_was_created_with()
    {
        var me = await SignInAsync("f5-create", AppRoles.TeamMember);
        var ws = await AddWorkspaceAsync("F-5 create", [me.UserId], []);
        var id = await CreatedIdAsync(me, ws, new { source = "email", sourceReference = "  Mail from the VP  ", sourceDate = Day(Today.AddDays(-3)) });

        var data = await GetAsync(id, me);
        Prop(data, "source").Should().Be("email");
        data.GetProperty("sourceCode").GetInt32().Should().Be(2);
        Prop(data, "sourceLabel").Should().Be("E-mail");
        Prop(data, "sourceReference").Should().Be("Mail from the VP");
        Prop(data, "sourceDate").Should().StartWith(Day(Today.AddDays(-3)));

        var today = await CreatedIdAsync(me, ws, new { source = "projectMilestone", sourceDate = Day(Today) });
        Prop(await GetAsync(today, me), "sourceLabel").Should().Be("Project milestone");
    }

    [Fact]
    public async Task Create_refuses_a_long_reference_a_future_date_and_an_unknown_source()
    {
        var me = await SignInAsync("f5-refuse", AppRoles.TeamMember);
        var ws = await AddWorkspaceAsync("F-5 refuse", [me.UserId], []);

        var tooLong = await CreateAsync(me, ws, new { sourceReference = new string('x', 201) });
        tooLong.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await tooLong.Content.ReadAsStringAsync()).Should().Contain(ActionItemSourceRules.ReferenceTooLong);
        (await CreateAsync(me, ws, new { sourceReference = new string('x', 200) })).StatusCode.Should().Be(HttpStatusCode.Created);

        var future = await CreateAsync(me, ws, new { source = "meeting", sourceDate = Day(Today.AddDays(1)) });
        future.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MessageAsync(future)).Should().Be(ActionItemSourceRules.FutureDateMessage(Today));

        (await CreateAsync(me, ws, new { source = 9 })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await CreateAsync(me, ws, new { source = "minutes" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    // ── Source on PUT ────────────────────────────────────────────────────────

    [Fact]
    public async Task Put_changes_keeps_and_removes_the_source_fields()
    {
        var me = await SignInAsync("f5-put", AppRoles.TeamMember);
        var ws = await AddWorkspaceAsync("F-5 put", [me.UserId], []);
        var id = await CreatedIdAsync(me, ws, new { source = "meeting", sourceReference = "MoM 03-Nov", sourceDate = Day(Today.AddDays(-5)) });

        (await StatusAsync(HttpMethod.Put, $"/api/action-items/{id}", me, new { id, title = "Renamed" })).Should().Be(HttpStatusCode.OK);
        var kept = await GetAsync(id, me);
        Prop(kept, "source").Should().Be("meeting");
        Prop(kept, "sourceReference").Should().Be("MoM 03-Nov");
        Prop(kept, "sourceDate").Should().StartWith(Day(Today.AddDays(-5)));

        // Only the source sent: the reference and the date stay.
        (await StatusAsync(HttpMethod.Put, $"/api/action-items/{id}", me, new { id, source = "email" })).Should().Be(HttpStatusCode.OK);
        var sourceOnly = await GetAsync(id, me);
        Prop(sourceOnly, "source").Should().Be("email");
        Prop(sourceOnly, "sourceReference").Should().Be("MoM 03-Nov");
        Prop(sourceOnly, "sourceDate").Should().StartWith(Day(Today.AddDays(-5)));

        (await StatusAsync(HttpMethod.Put, $"/api/action-items/{id}", me,
            new { id, source = "email", sourceReference = "Mail 04-Nov", sourceDate = Day(Today.AddDays(-4)) })).Should().Be(HttpStatusCode.OK);
        var changed = await GetAsync(id, me);
        Prop(changed, "source").Should().Be("email");
        Prop(changed, "sourceReference").Should().Be("Mail 04-Nov");
        Prop(changed, "sourceDate").Should().StartWith(Day(Today.AddDays(-4)));

        (await StatusAsync(HttpMethod.Put, $"/api/action-items/{id}", me, new { id, sourceReference = "   ", clearSourceDate = true }))
            .Should().Be(HttpStatusCode.OK);
        var cleared = await GetAsync(id, me);
        Prop(cleared, "source").Should().Be("email");
        Prop(cleared, "sourceReference").Should().BeNull();
        Prop(cleared, "sourceDate").Should().BeNull();

        var both = await SendAsync(HttpMethod.Put, $"/api/action-items/{id}", me, new { id, sourceDate = Day(Today), clearSourceDate = true });
        both.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await both.Content.ReadAsStringAsync()).Should().Contain(ActionItemSourceRules.DateAndClear);

        var future = await SendAsync(HttpMethod.Put, $"/api/action-items/{id}", me, new { id, sourceDate = Day(Today.AddDays(2)) });
        future.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MessageAsync(future)).Should().Be(ActionItemSourceRules.FutureDateMessage(Today));
    }

    [Fact]
    public async Task Put_follows_the_item_rights_the_Done_lock_and_the_closed_project_rule()
    {
        var owner = await SignInAsync("f5-owner", AppRoles.TeamMember);
        var bystander = await SignInAsync("f5-bystander", AppRoles.TeamMember);
        var viewer = await SignInAsync("f5-viewer", AppRoles.Viewer);
        var ws = await AddWorkspaceAsync("F-5 rights", [owner.UserId], [bystander.UserId, viewer.UserId]);
        var id = await CreatedIdAsync(owner, ws);

        (await StatusAsync(HttpMethod.Put, $"/api/action-items/{id}", viewer, new { id, source = "meeting" })).Should().Be(HttpStatusCode.Forbidden,
            "no ActionItems.Edit");
        (await StatusAsync(HttpMethod.Put, $"/api/action-items/{id}", bystander, new { id, source = "meeting" })).Should().Be(HttpStatusCode.Forbidden,
            "a member who is neither creator nor assignee cannot work on the item (P-2b)");

        await SetStatusAsync(id, ActionStatus.Done);
        (await StatusAsync(HttpMethod.Put, $"/api/action-items/{id}", owner, new { id, source = "meeting" })).Should().Be(HttpStatusCode.UnprocessableEntity,
            "a Done item refuses the source like any field");
        (await StatusAsync(HttpMethod.Put, $"/api/action-items/{id}", owner, new { id, sourceReference = "x", actualEndDate = Day(Today) }))
            .Should().Be(HttpStatusCode.UnprocessableEntity, "the actual-dates-only exception does not cover the source");
        (await StatusAsync(HttpMethod.Put, $"/api/action-items/{id}", owner, new { id, actualEndDate = Day(Today) })).Should().Be(HttpStatusCode.OK);

        var closed = await AddProjectItemAsync(owner, ws, ProjectStatus.Completed);
        (await StatusAsync(HttpMethod.Put, $"/api/action-items/{closed}", owner, new { id = closed, source = "meeting" }))
            .Should().Be(HttpStatusCode.Conflict, "a closed project refuses the source like any field");
        (await StatusAsync(HttpMethod.Put, $"/api/action-items/{closed}", owner, new { id = closed, source = "manual" }))
            .Should().Be(HttpStatusCode.OK, "sending the stored value is no change");

        var open = await AddProjectItemAsync(owner, ws, ProjectStatus.Active);
        (await StatusAsync(HttpMethod.Put, $"/api/action-items/{open}", owner, new { id = open, source = "projectMilestone" }))
            .Should().Be(HttpStatusCode.OK, "outside the planned-date freeze");
    }

    // ── The list filters ─────────────────────────────────────────────────────

    [Fact]
    public async Task The_source_filter_narrows_the_lists()
    {
        var me = await SignInAsync("f5-filter", AppRoles.TeamMember);
        var ws = await AddWorkspaceAsync("F-5 filter", [me.UserId], []);
        await CreatedIdAsync(me, ws, new { source = "meeting" }, "meeting item");
        await CreatedIdAsync(me, ws, new { source = "email" }, "email item");
        await CreatedIdAsync(me, ws, null, "manual item");

        (await TitlesAsync($"/api/action-items?workspaceId={ws}&source=meeting", me)).Should().Equal("meeting item");
        (await TitlesAsync($"/api/action-items?workspaceId={ws}&source=manual", me)).Should().Equal("manual item");
        (await TitlesAsync($"/api/action-items/my-actions?source=email", me)).Should().Equal("email item");
        (await TitlesAsync($"/api/action-items?workspaceId={ws}", me)).Should().HaveCount(3);
    }

    [Fact]
    public async Task Office_actions_are_the_VP_items_in_the_office_scope_and_only_what_the_caller_can_list()
    {
        var vp = await SignInAsync("f5-office-vp", AppRoles.TeamMember);
        await GrantVpAsync(vp.UserId);
        var staff = await SignInAsync("f5-office-staff", AppRoles.TeamMember);
        var reader = await SignInAsync("f5-office-reader", AppRoles.TeamMember);
        var admin = await SignInAsync("f5-office-admin", AppRoles.Admin);

        Guid root = Guid.NewGuid(), child = Guid.NewGuid();
        Guid office = Guid.NewGuid(), sub = Guid.NewGuid(), privateSub = Guid.NewGuid(), elsewhere = Guid.NewGuid();
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.OrgUnits.AddRange(
                new OrgUnit { Id = root, Name = "F-5 office unit " + Unique(), Level = 2 },
                new OrgUnit { Id = child, Name = "F-5 department " + Unique(), Level = 3, ParentId = root });
            Workspace Ws(Guid id, string title, Guid? unit, bool isPrivate, params string[] members)
            {
                var w = new Workspace { Id = id, Title = title + " " + Unique(), OrganizationUnit = "Integration", OrgUnitId = unit, IsPrivate = isPrivate, CreatedAt = DateTime.UtcNow };
                foreach (var m in members) w.Members.Add(new WorkspaceMember { WorkspaceId = id, UserId = m, UserName = m });
                return w;
            }
            db.Workspaces.AddRange(
                Ws(office, "F-5 office", root, false, vp.UserId, staff.UserId, reader.UserId),
                Ws(sub, "F-5 department", child, false, vp.UserId, reader.UserId),
                Ws(privateSub, "F-5 private department", child, true, vp.UserId),
                Ws(elsewhere, "F-5 elsewhere", null, false, vp.UserId, reader.UserId));
            await db.SaveChangesAsync();
        }

        await CreatedIdAsync(vp, office, null, "vp office");
        await CreatedIdAsync(vp, sub, new { source = "meeting" }, "vp department");
        await CreatedIdAsync(vp, privateSub, null, "vp private department");
        await CreatedIdAsync(vp, elsewhere, null, "vp elsewhere");
        await CreatedIdAsync(staff, office, null, "staff office");

        var url = $"/api/action-items?createdByOfficeOf={office}&pageSize=100";
        (await TitlesAsync(url, reader)).Should().Equal("vp department", "vp office");
        (await TitlesAsync(url, vp)).Should().Equal("vp department", "vp office", "vp private department");
        (await TitlesAsync(url, admin)).Should().Equal(new[] { "vp department", "vp office" },
            "the Admin role does not see the private workspace — the filter never adds a hidden item");
        (await TitlesAsync(url + "&source=meeting", reader)).Should().Equal("vp department");

        foreach (var who in new[] { reader, vp, admin, staff })
        {
            var all = await TitlesAsync("/api/action-items?pageSize=100", who);
            (await TitlesAsync(url, who)).Should().BeSubsetOf(all);
        }

        var outsider = await SignInAsync("f5-office-outsider", AppRoles.TeamMember);
        (await TitlesAsync(url, outsider)).Should().BeEmpty("the office workspace is not one of the outsider's");
        (await TitlesAsync($"/api/action-items?createdByOfficeOf={Guid.NewGuid()}", reader)).Should().BeEmpty();
        (await TitlesAsync($"/api/action-items?createdByOfficeOf={privateSub}", reader)).Should().BeEmpty("hidden: answered like an unknown id");

        // Removing the VP role takes effect on the next request.
        using (var scope = Factory.Services.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            (await users.RemoveFromRoleAsync((await users.FindByIdAsync(vp.UserId))!, AppRoles.VP)).Succeeded.Should().BeTrue();
        }
        (await TitlesAsync(url, reader)).Should().BeEmpty();
        await GrantVpAsync(vp.UserId);

        // A widget's drill-down list takes the same filter, inside the widget's scope.
        var dash = await SeedDashboardAsync("F-5 drill " + Unique(),
            assignments: [(DashboardTargetType.User, reader.UserId)], widgets: ["actions.summary"]);
        Guid widget;
        using (var scope = Factory.Services.CreateScope())
            widget = await scope.ServiceProvider.GetRequiredService<AppDbContext>().DashboardWidgets
                .Where(w => w.DashboardId == dash).Select(w => w.Id).SingleAsync();
        var items = $"/api/dashboards/{dash}/widgets/{widget}/items?createdByOfficeOf={office}&pageSize=100";
        (await TitlesAsync(items, reader)).Should().Equal("vp department", "vp office");
        var counts = await SendAsync(HttpMethod.Get, $"/api/dashboards/{dash}/widgets/{widget}/items/status-counts?createdByOfficeOf={office}", reader);
        counts.StatusCode.Should().Be(HttpStatusCode.OK);
        (await DataAsync(counts)).EnumerateArray().Sum(c => c.GetProperty("count").GetInt32()).Should().Be(2);
    }
}
