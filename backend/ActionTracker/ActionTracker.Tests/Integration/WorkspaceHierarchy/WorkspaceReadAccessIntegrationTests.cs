using System.Net;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ActionTracker.API.Filters;
using ActionTracker.Application.Features.ProjectPeople;
using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc.ActionConstraints;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using Xunit.Abstractions;

namespace ActionTracker.Tests.Integration.WorkspaceHierarchy;

/// <summary>
/// WO-2026-16 SW-2b — a workspace's own reads answer the people who have it in their workspace list; everyone else
/// gets the answer of an id that does not exist. What somebody outside the list needs for a record they work on comes
/// through the project or the action item. And only the Admin and PMO Head roles create a top-level workspace.
/// </summary>
public class WorkspaceReadAccessIntegrationTests : ProjectPeopleIntegrationTestBase, IClassFixture<ActionTrackerWebApplicationFactory>
{
    private readonly ITestOutputHelper _out;

    public WorkspaceReadAccessIntegrationTests(ActionTrackerWebApplicationFactory factory, ITestOutputHelper output) : base(factory) => _out = output;

    /// <summary>The eight reads that answered anyone with the permission before SW-2b.</summary>
    private static readonly string[] Eight =
        { "", "/stats", "/members", "/assignable-users", "/project-managers", "/strategic-project-approvers", "/strategies", "/calendar" };

    /// <summary>What the Project Managers list opens for people outside the workspace list — the declared exceptions, no more.</summary>
    private static readonly string[] ForTheProjectManagersList =
    {
        "api/projects/strategic-objectives-for-workspace/{workspaceid}", "api/workspaces/{id}/calendar", "api/workspaces/{id}/project-managers",
        "api/workspaces/{workspaceid}/project-classifications",
    };

    private sealed class Rw
    {
        public Guid Unit, Division, Department, Private, Project, PrivateProject, Milestone, Risk, Item, Standalone, PrivateItem, Decision, Update, Doc;
        public readonly Dictionary<string, Session> People = new();
        [System.Runtime.CompilerServices.IndexerName("Of")] public Session this[string name] => People[name];
    }

    private static readonly string[] HasItInTheList = { "admin", "pmoHead", "pmoAnalyst", "divAdmin", "divMember", "deptAdmin", "deptMember" };
    private static readonly string[] Outside = { "lead", "addPm", "sponsor", "viewer", "team", "assignee", "creator", "outsider" };

    /// <summary>A division with a department; the department's project people, item people and PM-list person are in neither.</summary>
    private async Task<Rw> BuildAsync()
    {
        var n = Guid.NewGuid().ToString("N")[..8];
        var w = new Rw();
        foreach (var name in HasItInTheList.Append("pmList").Concat(Outside))
        {
            // Everybody holds every permission the routes ask for, so that a refusal is the rule's and not a policy's.
            var s = w.People[name] = await SignInAsync($"sw2b.{name}.{n}", AppRoles.WorkspaceAdmin);
            await AddRoleAsync(s, AppRoles.ProjectManager);
            await AddRoleAsync(s, AppRoles.TeamMember);
            if (name is "admin") await AddRoleAsync(s, AppRoles.Admin);
            if (name is "pmoHead") await AddRoleAsync(s, AppRoles.PmoHead);
            if (name is "pmoAnalyst") await AddRoleAsync(s, AppRoles.PmoAnalyst);
        }
        w.Division = await AddWorkspaceAsync("SW-2b division", [w["divAdmin"].UserId], [w["divMember"].UserId]);
        w.Department = await AddWorkspaceAsync("SW-2b department", [w["deptAdmin"].UserId], [w["deptMember"].UserId]);
        w.Private = await AddWorkspaceAsync("SW-2b private", [w["deptAdmin"].UserId], [], isPrivate: true);

        await InDbAsync(async db =>
        {
            db.OrgUnits.Add(new OrgUnit { Id = w.Unit = Guid.NewGuid(), Name = $"SW-2b {n}", Level = 2, CreatedAt = DateTime.UtcNow });
            foreach (var x in await db.Workspaces.IgnoreQueryFilters().Where(x => x.Id == w.Division || x.Id == w.Department).ToListAsync())
            {
                x.OrgUnitId = w.Unit;
                if (x.Id == w.Department) x.ParentWorkspaceId = w.Division;
            }
            foreach (var ws in new[] { w.Department, w.Private })
                db.WorkspaceProjectManagers.Add(new WorkspaceProjectManager { WorkspaceId = ws, UserId = w["pmList"].UserId, UserName = "pmList" });
            db.WorkspaceStrategicProjectApprovers.Add(new WorkspaceStrategicProjectApprover { WorkspaceId = w.Department, UserId = w["deptAdmin"].UserId, UserName = "a", Order = 1 });

            Project P(Guid ws)
            {
                var p = NewProject(ws, $"SW-2b {n}", w["lead"].UserId);
                p.Status = ProjectStatus.Active;
                p.Sponsors.Add(new ProjectSponsor { ProjectId = p.Id, UserId = w["sponsor"].UserId });
                p.People.Add(Member(p.Id, w["addPm"].UserId, ProjectMemberRole.ProjectManager));
                p.People.Add(Member(p.Id, w["viewer"].UserId, ProjectMemberRole.Viewer));
                p.People.Add(Member(p.Id, w["team"].UserId, ProjectMemberRole.TeamMember));
                db.Projects.Add(p);
                return p;
            }
            w.Project = P(w.Department).Id;
            w.PrivateProject = P(w.Private).Id;
            var m = NewMilestone(w.Project, "M");
            var r = NewRisk(w.Project, "R");
            db.Milestones.Add(m);
            db.ProjectRisks.Add(r);
            (w.Milestone, w.Risk) = (m.Id, r.Id);
            var item = NewItem(w.Department, w.Project, m.Id, "Item " + n, w["team"].UserId);
            var standalone = NewItem(w.Department, null, null, "Standalone " + n, w["assignee"].UserId);
            standalone.CreatedByUserId = w["creator"].UserId;
            var privateItem = NewItem(w.Private, w.PrivateProject, null, "Private " + n, w["team"].UserId);
            db.ActionItems.AddRange(item, standalone, privateItem);
            (w.Item, w.Standalone, w.PrivateItem) = (item.Id, standalone.Id, privateItem.Id);
            db.ProjectDecisions.Add(new ProjectDecision
            {
                Id = w.Decision = Guid.NewGuid(), ProjectId = w.Project, DecisionCode = "DEC-001", Title = "D", DecisionOwnerUserId = w["lead"].UserId,
                RaisedByUserId = w["lead"].UserId, RaisedAt = DateTime.UtcNow,
            });
            db.ProjectStatusUpdates.Add(new ProjectStatusUpdate
            {
                Id = w.Update = Guid.NewGuid(), ProjectId = w.Project, Done = "x", ReportDate = DateTime.UtcNow.Date, Status = ProjectStatusUpdateStatus.Submitted,
                SubmittedAt = DateTime.UtcNow, AuthorUserId = w["lead"].UserId,
            });
            w.Doc = AddDoc(db, "ActionItem", w.Item, w["lead"].UserId);
            await db.SaveChangesAsync();
        });
        return w;
    }

    private async Task InDbAsync(Func<AppDbContext, Task> work)
    {
        using var scope = Factory.Services.CreateScope();
        await work(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private Task<HttpResponseMessage> Get(string url, Session who) => SendAsync(HttpMethod.Get, url, who);

    /// <summary>Everything of the answer — status, content type, body — with the asked id written alike.</summary>
    private static async Task<string> WholeAsync(HttpResponseMessage r, Guid id) =>
        $"{(int)r.StatusCode} {r.Content.Headers.ContentType} {(await r.Content.ReadAsStringAsync()).Replace(id.ToString(), "<id>", StringComparison.OrdinalIgnoreCase)}";

    private async Task<JsonNode> DataAsync(string url, Session who)
    {
        var r = await Get(url, who);
        r.StatusCode.Should().Be(HttpStatusCode.OK, url);
        return JsonNode.Parse(await r.Content.ReadAsStringAsync())!["data"]!;
    }

    private const string NotFoundAnswer = "404 application/json; charset=utf-8 {\"success\":false,\"message\":\"Workspace <id> not found.\"}";

    private sealed record Route(string Method, string Template, ControllerActionDescriptor Action);

    private List<Route> Routes(Func<string, bool> template) =>
        Factory.Services.GetRequiredService<IActionDescriptorCollectionProvider>().ActionDescriptors.Items.OfType<ControllerActionDescriptor>()
            .Where(a => a.AttributeRouteInfo?.Template is not null)
            .SelectMany(a => (a.ActionConstraints?.OfType<HttpMethodActionConstraint>().SelectMany(c => c.HttpMethods) ?? ["GET"])
                .Select(m => new Route(m, Regex.Replace(a.AttributeRouteInfo!.Template!.ToLowerInvariant(), @":[a-z]+\}", "}"), a)))
            .Where(r => template(r.Template)).OrderBy(r => r.Template, StringComparer.Ordinal).ThenBy(r => r.Method).ToList();

    private List<Route> WorkspaceRoutes() => Routes(t => t.Contains("{workspaceid}") || t.StartsWith("api/workspaces/{id}"));

    private static string Fill(string template, Guid workspace) =>
        "/" + Regex.Replace(Regex.Replace(template, @"\{(id|workspaceid)\}", workspace.ToString()), @"\{[^}]+\}", Guid.NewGuid().ToString());

    // ── The eight reads, per person ──────────────────────────────────────────

    [Fact]
    public async Task The_eight_reads_answer_only_people_with_the_workspace_in_their_list()
    {
        var w = await BuildAsync();
        var madeUp = Guid.NewGuid();
        foreach (var (name, who) in w.People)
        foreach (var part in Eight)
        {
            var url = (Guid id) => $"/api/workspaces/{id}{part}";
            (await WholeAsync(await Get(url(madeUp), who), madeUp)).Should().Be(NotFoundAnswer, $"{name} {part}, an id that does not exist");

            var answer = await WholeAsync(await Get(url(w.Department), who), w.Department);
            _out.WriteLine($"{name,-11} {part,-30} {answer[..3]}");
            if (HasItInTheList.Contains(name) || (name == "pmList" && (part is "/project-managers" or "/calendar")))
                answer.Should().StartWith("200", $"{name} {part}");
            else
                answer.Should().Be(NotFoundAnswer, $"{name} {part}: byte for byte the answer to a made-up id");

            // A private workspace: its own people, whatever the role or the project.
            var hidden = await WholeAsync(await Get(url(w.Private), who), w.Private);
            if (name == "deptAdmin") hidden.Should().StartWith("200", part); else hidden.Should().Be(NotFoundAnswer, $"{name} {part}, private");
        }
    }

    // ── Every route with a workspace id, found by reflection ─────────────────

    [Fact]
    public async Task Every_read_with_a_workspace_id_is_closed_unless_the_route_declares_the_exception()
    {
        var w = await BuildAsync();
        var reads = WorkspaceRoutes().Where(r => r.Method == "GET").ToList();
        reads.Count.Should().BeGreaterThan(14);
        reads.Where(r => r.Action.EndpointMetadata.OfType<ProjectManagersListMayReadAttribute>().Any()).Select(r => r.Template)
            .Should().Equal(ForTheProjectManagersList, "a new exception is the owner's decision");

        foreach (var r in reads)
        {
            foreach (var name in new[] { "outsider", "lead", "sponsor" })
                (await WholeAsync(await Get(Fill(r.Template, w.Department), w[name]), w.Department)).Should().Be(NotFoundAnswer, $"{name} {r.Template}");
            var listed = await WholeAsync(await Get(Fill(r.Template, w.Department), w["pmList"]), w.Department);
            if (ForTheProjectManagersList.Contains(r.Template)) listed.Should().StartWith("200", r.Template);
            else listed.Should().Be(NotFoundAnswer, r.Template);
            (await Get(Fill(r.Template, w.Department), w["deptMember"])).StatusCode.Should().Be(HttpStatusCode.OK, "the control run: " + r.Template);
        }
    }

    [Fact]
    public async Task An_id_that_does_not_exist_is_the_same_404_on_every_read_and_write_for_everyone()
    {
        var w = await BuildAsync();
        var madeUp = Guid.NewGuid();
        foreach (var r in WorkspaceRoutes())
        foreach (var name in new[] { "admin", "outsider" })
            // An empty body: the answer does not depend on it.
            (await WholeAsync(await SendAsync(new HttpMethod(r.Method), Fill(r.Template, madeUp), w[name], r.Method is "GET" or "DELETE" ? null : new { }), madeUp))
                .Should().Be(NotFoundAnswer, $"{name} {r.Method} {r.Template}");
    }

    // ── The flag the screens follow ──────────────────────────────────────────

    [Fact]
    public async Task InWorkspaceList_is_false_exactly_for_those_the_workspace_routes_do_not_answer()
    {
        var w = await BuildAsync();
        foreach (var (name, who) in w.People)
        {
            var open = (await Get($"/api/workspaces/{w.Department}", who)).StatusCode == HttpStatusCode.OK;
            (await DataAsync("/api/workspaces", who)).AsArray().Any(x => x!["id"]!.GetValue<Guid>() == w.Department).Should().Be(open, name);
            foreach (var url in new[] { $"/api/projects/{w.Project}", $"/api/action-items/{w.Item}", $"/api/action-items/{w.Standalone}" })
            {
                var data = (await DataAsync(url, who)).AsObject();
                if (open) data.ContainsKey("inWorkspaceList").Should().BeFalse($"{name} {url}: left out, so their answers stay as they were");
                else data["inWorkspaceList"]!.GetValue<bool>().Should().BeFalse($"{name} {url}");
            }
        }
        // In the lists too, and in a private workspace reached through the project.
        (await DataAsync("/api/projects?mine=true", w["lead"]))["items"]!.AsArray().Should().HaveCount(2)
            .And.OnlyContain(p => p!["inWorkspaceList"]!.GetValue<bool>() == false);
        (await DataAsync($"/api/action-items/{w.PrivateItem}", w["team"]))["inWorkspaceList"]!.GetValue<bool>().Should().BeFalse();
        (await DataAsync($"/api/projects/{w.PrivateProject}", w["deptAdmin"])).AsObject().ContainsKey("inWorkspaceList").Should().BeFalse();
    }

    // ── The three routes through the record ──────────────────────────────────

    [Fact]
    public async Task The_project_managers_of_a_project_are_for_whoever_may_change_them()
    {
        var w = await BuildAsync();
        var expected = (await DataAsync($"/api/workspaces/{w.Department}/project-managers", w["deptAdmin"])).ToJsonString();
        var url = $"/api/projects/{w.Project}/project-managers";
        foreach (var name in new[] { "admin", "pmoHead", "deptAdmin", "divAdmin", "lead", "addPm" })
            (await DataAsync(url, w[name])).ToJsonString().Should().Be(expected, name);
        foreach (var name in new[] { "sponsor", "viewer", "team", "assignee", "outsider", "pmList", "deptMember", "divMember", "pmoAnalyst" })
            (await Get(url, w[name])).StatusCode.Should().Be(HttpStatusCode.Forbidden, name);

        // A private workspace: its own admin; the project's PMs do not change the managers there (D4); hidden = made up for the rest.
        var hidden = $"/api/projects/{w.PrivateProject}/project-managers";
        (await Get(hidden, w["deptAdmin"])).StatusCode.Should().Be(HttpStatusCode.OK);
        foreach (var name in new[] { "lead", "addPm", "sponsor", "team" }) (await Get(hidden, w[name])).StatusCode.Should().Be(HttpStatusCode.Forbidden, name);
        var madeUp = Guid.NewGuid();
        foreach (var name in new[] { "outsider", "admin", "pmList" })
            (await WholeAsync(await Get(hidden, w[name]), w.PrivateProject)).Should().StartWith("404")
                .And.Be(await WholeAsync(await Get($"/api/projects/{madeUp}/project-managers", w[name]), madeUp), name);
        (await SendAsync(HttpMethod.Get, url, null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        // Projects.Edit is needed on top, as for the save.
        var plain = await SignInAsync("sw2b.plain." + Guid.NewGuid().ToString("N")[..6], AppRoles.TeamMember);
        await InDbAsync(async db =>
        {
            db.ProjectMembers.Add(Member(w.Project, plain.UserId, ProjectMemberRole.ProjectManager));
            await db.SaveChangesAsync();
        });
        (await Get(url, plain)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task The_calendar_of_an_item_is_the_workspaces_for_whoever_can_open_the_item()
    {
        var w = await BuildAsync();
        const string window = "?from=2030-06-01&to=2030-06-30";
        var expected = (await DataAsync($"/api/workspaces/{w.Department}/calendar{window}", w["deptAdmin"])).ToJsonString();
        foreach (var (name, who) in w.People)
        foreach (var item in new[] { w.Item, w.Standalone })
        {
            (await Get($"/api/action-items/{item}", who)).StatusCode.Should().Be(HttpStatusCode.OK, name);
            (await DataAsync($"/api/action-items/{item}/calendar{window}", who)).ToJsonString().Should().Be(expected, name);
        }
        (await Get($"/api/action-items/{w.Item}/calendar?from=2030-06-30&to=2030-06-01", w["team"])).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var madeUp = Guid.NewGuid();
        foreach (var name in new[] { "lead", "team", "viewer", "deptAdmin" })
            (await Get($"/api/action-items/{w.PrivateItem}/calendar", w[name])).StatusCode.Should().Be(HttpStatusCode.OK, name);
        foreach (var part in new[] { "calendar", "assignable-users" })
        foreach (var name in new[] { "outsider", "admin", "pmList" })
            (await WholeAsync(await Get($"/api/action-items/{w.PrivateItem}/{part}", w[name]), w.PrivateItem)).Should().StartWith("404")
                .And.Be(await WholeAsync(await Get($"/api/action-items/{madeUp}/{part}", w[name]), madeUp), $"{name} {part}");
        (await SendAsync(HttpMethod.Get, $"/api/action-items/{w.Item}/calendar", null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task The_assignees_of_an_item_are_for_whoever_may_work_on_it()
    {
        var w = await BuildAsync();
        static List<string> Ids(JsonNode list) => list.AsArray().Select(x => x!["userId"]!.GetValue<string>()).ToList();
        var pool = Ids(await DataAsync($"/api/workspaces/{w.Department}/assignable-users", w["deptAdmin"]));
        foreach (var (name, who) in w.People)
        foreach (var item in new[] { w.Item, w.Standalone })
        {
            var canWork = (await DataAsync($"/api/action-items/{item}", who))["canWork"]!.GetValue<bool>();
            var answer = await Get($"/api/action-items/{item}/assignable-users", who);
            answer.StatusCode.Should().Be(canWork ? HttpStatusCode.OK : HttpStatusCode.Forbidden, $"{name}: the flag of the item is the rule");
            if (!canWork) continue;
            var ids = Ids(JsonNode.Parse(await answer.Content.ReadAsStringAsync())!["data"]!);
            // A project item: what its project's own route answers them; a standalone one: the workspace's people.
            ids.Should().BeEquivalentTo(item == w.Item ? Ids(await DataAsync($"/api/projects/{w.Project}/assignable-users", who)) : pool, name);
        }
        // Through a project role in a private workspace: the project's own people, never the workspace's (D4).
        Ids(await DataAsync($"/api/action-items/{w.PrivateItem}/assignable-users", w["team"]))
            .Should().BeEquivalentTo(new[] { w["lead"].UserId, w["addPm"].UserId, w["team"].UserId });
    }

    [Fact]
    public async Task Without_Projects_View_the_item_routes_show_nothing_the_project_routes_would_refuse()
    {
        var w = await BuildAsync();
        var bare = await SignInAsync("sw2b.bare." + Guid.NewGuid().ToString("N")[..6], AppRoles.StrategyEditor);
        await InDbAsync(async db =>
        {
            foreach (var p in new[] { w.Project, w.PrivateProject }) db.ProjectMembers.Add(Member(p, bare.UserId, ProjectMemberRole.TeamMember));
            foreach (var i in new[] { w.Item, w.PrivateItem }) db.ActionItemAssignees.Add(new ActionItemAssignee { ActionItemId = i, UserId = bare.UserId });
            await db.SaveChangesAsync();
        });
        (await Get($"/api/projects/{w.Project}/calendar", bare)).StatusCode.Should().Be(HttpStatusCode.Forbidden, "the role has no Projects.View, or this proves nothing");

        // Public workspace: its pool and calendar, as the workspace routes gave any signed-in user — not the project's team.
        (await Get($"/api/action-items/{w.Item}/calendar", bare)).StatusCode.Should().Be(HttpStatusCode.OK);
        var ids = (await DataAsync($"/api/action-items/{w.Item}/assignable-users", bare)).AsArray().Select(x => x!["userId"]!.GetValue<string>()).ToList();
        ids.Should().Contain(w["deptAdmin"].UserId).And.NotContain(w["team"].UserId);
        // Private workspace: only the project gives access, so the project's permission is needed.
        foreach (var part in new[] { "calendar", "assignable-users" })
        {
            var r = await Get($"/api/action-items/{w.PrivateItem}/{part}", bare);
            r.StatusCode.Should().Be(HttpStatusCode.Forbidden, part);
            (await MessageAsync(r)).Should().Be(ProjectAccessDeniedException.ProjectsViewNeeded);
        }
    }

    // ── by-admin ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task The_workspaces_of_an_admin_are_those_of_the_callers_own_list()
    {
        var w = await BuildAsync();
        async Task<List<Guid>> Ask(string caller, string about) => (await DataAsync($"/api/workspaces/by-admin/{w[about].UserId}", w[caller]))
            .AsArray().Select(x => x!["id"]!.GetValue<Guid>()).ToList();
        foreach (var name in Outside.Append("pmList")) (await Ask(name, "deptAdmin")).Should().BeEmpty(name);
        foreach (var name in HasItInTheList.Where(n => n != "deptAdmin")) (await Ask(name, "deptAdmin")).Should().Equal([w.Department], name);
        (await Ask("deptAdmin", "deptAdmin")).Should().BeEquivalentTo(new[] { w.Department, w.Private });
        (await Ask("deptMember", "divAdmin")).Should().BeEmpty("the division is not in the department's list");
    }

    // ── Creating a workspace ─────────────────────────────────────────────────

    [Fact]
    public async Task Only_the_Admin_and_PMO_Head_roles_create_a_top_level_workspace()
    {
        var w = await BuildAsync();
        object Body(string title, Guid? parent = null, Guid? plan = null) => new
        {
            title, organizationUnit = "x", orgUnitId = w.Unit, parentWorkspaceId = parent, strategicPlanId = plan,
            admins = new[] { new { userId = w["outsider"].UserId, userName = "o" } },
        };
        var roles = typeof(AppRoles).GetFields().Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!)
            .Except([AppRoles.Manager, AppRoles.User]).ToList();   // both deleted at every start
        roles.Count.Should().BeGreaterThan(9);
        var before = 0;
        await InDbAsync(async db => before = await db.Workspaces.IgnoreQueryFilters().CountAsync());
        foreach (var role in roles)
        {
            var may = role is AppRoles.Admin or AppRoles.PmoHead;
            var who = await SignInAsync($"sw2b.create.{Guid.NewGuid().ToString("N")[..8]}", role);
            var alone = await SendAsync(HttpMethod.Post, "/api/workspaces", who, Body("Alone"));
            if (!may) alone.StatusCode.Should().Be(HttpStatusCode.Forbidden, role);
            await AddRoleAsync(who, AppRoles.WorkspaceAdmin);   // Workspaces.Create for everybody: now only the rule decides
            var made = await SendAsync(HttpMethod.Post, "/api/workspaces", who, Body("Top " + role));
            _out.WriteLine($"{role,-20} alone {(int)alone.StatusCode}, with Workspaces.Create {(int)made.StatusCode}");
            made.StatusCode.Should().Be(may ? HttpStatusCode.Created : HttpStatusCode.Forbidden, role);
            var flag = (await DataAsync("/api/workspaces/summary", who)).AsObject();
            if (may) flag["canCreateTopLevelWorkspace"]!.GetValue<bool>().Should().BeTrue(role);
            else
            {
                flag.ContainsKey("canCreateTopLevelWorkspace").Should().BeFalse(role);
                (await MessageAsync(made)).Should().Be(
                    "Only the Admin and PMO Head roles can create a top-level workspace. You can create a sub-workspace under a division you manage.");
                // Before anything else is looked at: a plan that does not exist changes nothing of the answer.
                (await MessageAsync(await SendAsync(HttpMethod.Post, "/api/workspaces", who, Body("Plan", plan: Guid.NewGuid()))))
                    .Should().Be(ProjectAccessDeniedException.TopLevelWorkspaceRolesOnly);
            }
        }
        await InDbAsync(async db => (await db.Workspaces.IgnoreQueryFilters().Where(x => x.Title == "Alone" || x.Title.StartsWith("Top ")).Select(x => x.Title).ToListAsync())
            .Where(t => t.StartsWith("Top ")).Should().BeEquivalentTo("Top " + AppRoles.Admin, "Top " + AppRoles.PmoHead));

        // Under a division: SW-1's rule, unchanged — who may change the division's settings.
        foreach (var name in new[] { "divAdmin", "admin" })
            (await StatusAsync(HttpMethod.Post, "/api/workspaces", w[name], Body("Sub", w.Division))).Should().Be(HttpStatusCode.Created, name);
        foreach (var name in new[] { "deptAdmin", "outsider" })   // the division is not in their list
            (await StatusAsync(HttpMethod.Post, "/api/workspaces", w[name], Body("Sub", w.Division))).Should().Be(HttpStatusCode.NotFound, name);
        foreach (var name in new[] { "divMember", "pmoHead", "pmoAnalyst" })
        {
            var refused = await SendAsync(HttpMethod.Post, "/api/workspaces", w[name], Body("Sub", w.Division));
            refused.StatusCode.Should().Be(HttpStatusCode.Forbidden, name);
            (await MessageAsync(refused)).Should().Be(ProjectAccessDeniedException.SubWorkspaceAdminsOnly, name);
        }
    }

    // ── What stays readable by id outside the workspace list (facts, not a decision) ──

    /// <summary>
    /// Everything somebody with the permission reads by id of a project or an action item in a workspace that is not private,
    /// without any link to either. SW-2b left this as it was; the list is in status.md. A route that joins or leaves it fails here.
    /// </summary>
    private static readonly string[] StillOpenById =
    {
        "api/action-items/{actionitemid}/sub-items",
        "api/action-items/{actionitemid}/updates",
        "api/action-items/{actionitemid}/updates/counts",
        "api/action-items/{id}",
        "api/action-items/{id}/calendar",
        "api/projects/{id}",
        "api/projects/{id}/date-conflicts",
        "api/projects/{id}/schedule-changes",
        "api/projects/{id}/stats",
        "api/projects/{projectid}/assignable-users",
        "api/projects/{projectid}/calendar",
        "api/projects/{projectid}/decisions",
        "api/projects/{projectid}/decisions/stats",
        "api/projects/{projectid}/decisions/{decisionid}",
        "api/projects/{projectid}/dependencies",
        "api/projects/{projectid}/meetings",
        "api/projects/{projectid}/milestones",
        "api/projects/{projectid}/milestones/{milestoneid}",
        "api/projects/{projectid}/milestones/{milestoneid}/stats",
        "api/projects/{projectid}/people",
        "api/projects/{projectid}/planning-periods",
        "api/projects/{projectid}/risks",
        "api/projects/{projectid}/risks/stats",
        "api/projects/{projectid}/risks/{riskid}",
        "api/projects/{projectid}/status-updates",
        "api/projects/{projectid}/status-updates/latest",
    };

    [Fact]
    public async Task What_an_outsider_still_reads_by_id_is_the_list_in_status_md()
    {
        var w = await BuildAsync();
        var open = new List<string>();
        foreach (var r in Routes(t => Regex.IsMatch(t, @"^api/(projects|action-items)/\{(id|projectid|actionitemid)\}")).Where(r => r.Method == "GET"))
        {
            var url = "/" + r.Template;
            foreach (var (key, id) in new[]
                     {
                         ("milestoneid", w.Milestone), ("riskid", w.Risk), ("decisionid", w.Decision), ("updateid", w.Update), ("projectid", w.Project), ("actionitemid", w.Item),
                         ("id", r.Template.StartsWith("api/projects") ? w.Project : w.Item),
                     })
                url = url.Replace("{" + key + "}", id.ToString());
            url = Regex.Replace(url, @"\{[^}]+\}", Guid.NewGuid().ToString());
            var status = (await Get(url, w["outsider"])).StatusCode;
            var policy = string.Join(", ", r.Action.EndpointMetadata.OfType<AuthorizeAttribute>().Select(a => a.Policy).Where(p => p is not null));
            _out.WriteLine($"{(int)status} {r.Template}  [{policy}]");
            if (status == HttpStatusCode.OK) open.Add(r.Template);
            // The same record of a private workspace is not found.
            if (r.Template is "api/projects/{id}") (await Get($"/api/projects/{w.PrivateProject}", w["outsider"])).StatusCode.Should().Be(HttpStatusCode.NotFound);
        }
        open.Should().BeEquivalentTo(StillOpenById);
        foreach (var url in new[]
                 {
                     $"/api/documents?entityType=ActionItem&entityId={w.Item}", $"/api/documents/{w.Doc}/download", $"/api/documents?entityType=Milestone&entityId={w.Milestone}",
                     $"/api/documents?entityType=ProjectRisk&entityId={w.Risk}", $"/api/documents?entityType=ProjectDecision&entityId={w.Decision}",
                     $"/api/documents?entityType=ProjectStatusUpdate&entityId={w.Update}", $"/api/comments?entityType=Milestone&entityId={w.Milestone}",
                 })
            (await Get(url, w["outsider"])).StatusCode.Should().Be(HttpStatusCode.OK, url);
        // The lists show an outsider none of it.
        (await DataAsync("/api/projects?pageSize=100", w["outsider"]))["items"]!.AsArray().Should().BeEmpty();
        (await DataAsync($"/api/projects?workspaceId={w.Department}", w["outsider"]))["items"]!.AsArray().Should().BeEmpty();
        (await DataAsync($"/api/action-items?workspaceId={w.Department}", w["outsider"]))["items"]!.AsArray().Should().BeEmpty();
    }
}
