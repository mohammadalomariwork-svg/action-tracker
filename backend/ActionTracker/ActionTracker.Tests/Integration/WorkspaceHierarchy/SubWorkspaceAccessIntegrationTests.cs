using System.Net;
using System.Net.Http.Headers;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using ActionTracker.Application.Features.Workspaces.DTOs;
using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.ActionConstraints;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using Xunit.Abstractions;

namespace ActionTracker.Tests.Integration.WorkspaceHierarchy;

/// <summary>
/// WO-2026-16 SW-2 through the real pipeline: access from a division D to its sub-workspaces S and Sib. An admin of D is
/// an admin of both, a member of D reads both; nothing goes upward (the department's people and D) or sideways (S and
/// Sib); neither appears on a list of people of the sub-workspace. Everyone but the Admin and the PMO Head holds the
/// Workspace Admin, Project Manager and Team Member roles, so no refusal here is a missing permission.
/// </summary>
public class SubWorkspaceAccessIntegrationTests : ProjectPeopleIntegrationTestBase, IClassFixture<ActionTrackerWebApplicationFactory>
{
    private readonly ITestOutputHelper _out;

    public SubWorkspaceAccessIntegrationTests(ActionTrackerWebApplicationFactory factory, ITestOutputHelper output) : base(factory) => _out = output;

    private sealed class Sw
    {
        public string N = "";
        public Guid Unit, D, S, Sib;
        public string DTitle = "";
        public Session Admin = null!, PmoHead = null!, DivAdmin = null!, DivMember = null!, DeptAdmin = null!, DeptMember = null!, Both = null!, SibAdmin = null!, Outsider = null!;
        public readonly Dictionary<Guid, Space> In = new();
    }

    /// <summary>The records of one workspace.</summary>
    private sealed class Space
    {
        public Guid Project, Draft, DeletedProject, Milestone, SpareMilestone, Risk, DeletedRisk, Decision, SpareDecision, DeletedDecision, Dependency;
        public Guid Item, Standalone, DeletedItem, Escalated, Sub, SpareSub, Request, Meeting, CompletedMeeting, MeetingAction, SkippedAction, Classification, Document;
    }

    private async Task<Sw> BuildAsync(bool linked = true)
    {
        var n = Guid.NewGuid().ToString("N")[..8];
        async Task<Session> Person(string name)
        {
            var s = await SignInAsync($"sw2.{name}.{n}", AppRoles.WorkspaceAdmin);
            await AddRoleAsync(s, AppRoles.ProjectManager);
            await AddRoleAsync(s, AppRoles.TeamMember);
            return s;
        }
        var w = new Sw
        {
            N = n, Admin = await SignInAsync($"sw2.admin.{n}", AppRoles.Admin), PmoHead = await SignInAsync($"sw2.pmo.{n}", AppRoles.PmoHead),
            DivAdmin = await Person("divadmin"), DivMember = await Person("divmember"), DeptAdmin = await Person("deptadmin"),
            DeptMember = await Person("deptmember"), Both = await Person("both"), SibAdmin = await Person("sibadmin"), Outsider = await Person("outsider"),
        };
        w.D = await AddWorkspaceAsync("SW-2 D", [w.DivAdmin.UserId, w.Both.UserId], [w.DivMember.UserId]);
        w.S = await AddWorkspaceAsync("SW-2 S", [w.DeptAdmin.UserId], [w.DeptMember.UserId, w.Both.UserId]);
        w.Sib = await AddWorkspaceAsync("SW-2 Sib", [w.SibAdmin.UserId], []);
        await InDbAsync(async db =>
        {
            var unit = new OrgUnit { Id = w.Unit = Guid.NewGuid(), Name = $"SW-2 {n}", Level = 2, CreatedAt = DateTime.UtcNow };
            db.OrgUnits.Add(unit);
            foreach (var (ws, owner, member) in new[] { (w.D, w.DivAdmin, w.DivAdmin), (w.S, w.DeptAdmin, w.DeptMember), (w.Sib, w.SibAdmin, w.SibAdmin) })
            {
                (await db.Workspaces.SingleAsync(x => x.Id == ws)).OrgUnitId = unit.Id;
                w.In[ws] = SeedSpace(db, ws, owner.UserId, member.UserId, n);
            }
            await db.SaveChangesAsync();
            db.ProjectDependencies.Add(new ProjectDependency
            {
                Id = w.In[w.S].Dependency = Guid.NewGuid(), PredecessorProjectId = w.In[w.Sib].Project, SuccessorProjectId = w.In[w.S].Project,
                CreatedByUserId = w.DeptAdmin.UserId,
            });
            await db.SaveChangesAsync();
            w.DTitle = (await db.Workspaces.SingleAsync(x => x.Id == w.D)).Title;
        });
        if (linked) await LinkAsync(w, w.D);
        return w;
    }

    private static Space SeedSpace(AppDbContext db, Guid ws, string owner, string member, string n)
    {
        var s = new Space();
        Project P(string name, ProjectStatus status, bool deleted = false)
        {
            var p = NewProject(ws, $"SW-2 {name} {n}", owner);
            p.Status = status;
            p.IsDeleted = deleted;
            p.Sponsors.Add(new ProjectSponsor { ProjectId = p.Id, UserId = owner });
            db.Projects.Add(p);
            return p;
        }
        s.Project = P("active", ProjectStatus.Active).Id;
        s.Draft = P("draft", ProjectStatus.Draft).Id;
        s.DeletedProject = P("deleted", ProjectStatus.Draft, deleted: true).Id;
        var (m1, m2) = (NewMilestone(s.Project, "M"), NewMilestone(s.Project, "Spare"));
        db.Milestones.AddRange(m1, m2);
        (s.Milestone, s.SpareMilestone) = (m1.Id, m2.Id);
        var (r1, r2) = (NewRisk(s.Project, "R"), NewRisk(s.Project, "Deleted"));
        r2.IsDeleted = true;
        db.ProjectRisks.AddRange(r1, r2);
        (s.Risk, s.DeletedRisk) = (r1.Id, r2.Id);
        Guid Decision(int i, bool deleted = false)
        {
            var d = new ProjectDecision
            {
                Id = Guid.NewGuid(), ProjectId = s.Project, DecisionCode = $"DEC-00{i}", Title = "D" + i, DecisionOwnerUserId = owner, RaisedByUserId = owner,
                RaisedAt = DateTime.UtcNow, IsDeleted = deleted,
            };
            db.ProjectDecisions.Add(d);
            return d.Id;
        }
        (s.Decision, s.SpareDecision, s.DeletedDecision) = (Decision(1), Decision(2), Decision(3, deleted: true));
        ActionItem I(string title, Guid? project, bool deleted = false, bool escalated = false)
        {
            var i = NewItem(ws, project, project is null ? null : s.Milestone, $"SW-2 {title} {n}", member);
            (i.IsDeleted, i.IsEscalated, i.CreatedByUserId) = (deleted, escalated, owner);
            db.ActionItems.Add(i);
            return i;
        }
        s.Item = I("item", s.Project).Id;
        s.Standalone = I("standalone", null).Id;
        s.DeletedItem = I("deleted", null, deleted: true).Id;
        s.Escalated = I("escalated", s.Project, escalated: true).Id;
        var (s1, s2) = (NewSub(s.Item, "Sub", member), NewSub(s.Item, "Spare", member));
        db.ActionItemSubItems.AddRange(s1, s2);
        (s.Sub, s.SpareSub) = (s1.Id, s2.Id);
        db.ActionItemWorkflowRequests.Add(new ActionItemWorkflowRequest
        {
            Id = s.Request = Guid.NewGuid(), ActionItemId = s.Item, RequestType = WorkflowRequestType.DateChangeRequest, RequestedByUserId = member,
            RequestedByDisplayName = "m", RequestedNewDueDate = End.AddDays(-1), CurrentDueDate = End, Reason = "r",
        });
        Guid Meeting(ProjectMeetingStatus status, out ProjectMeeting meeting)
        {
            meeting = new ProjectMeeting
            {
                Id = Guid.NewGuid(), ProjectId = s.Project, Title = "Minutes", Status = status, FileSha256 = new string('0', 64), PromptVersion = "t",
                UploadedByUserId = owner, ReadyAt = DateTime.UtcNow, MeetingDate = new DateOnly(2026, 12, 1),
            };
            db.ProjectMeetings.Add(meeting);
            return meeting.Id;
        }
        s.Meeting = Meeting(ProjectMeetingStatus.ReadyForReview, out var ready);
        s.CompletedMeeting = Meeting(ProjectMeetingStatus.Completed, out _);
        foreach (var state in new[] { ProjectMeetingActionState.Proposed, ProjectMeetingActionState.Skipped })
        {
            var a = new ProjectMeetingAction { Id = Guid.NewGuid(), MeetingId = ready.Id, Title = "Proposed", State = state, AssigneeIdsJson = $"[\"{owner}\"]", PlannedEnd = DateOnly.FromDateTime(End) };
            db.ProjectMeetingActions.Add(a);
            if (state == ProjectMeetingActionState.Proposed) s.MeetingAction = a.Id; else s.SkippedAction = a.Id;
        }
        var c = new WorkspaceProjectClassification { Id = s.Classification = Guid.NewGuid(), WorkspaceId = ws, Name = "Capital " + n, SortOrder = 1, IsActive = true };
        c.NormalizedName = c.Name.ToUpperInvariant();
        db.WorkspaceProjectClassifications.Add(c);
        db.WorkspaceProjectManagers.Add(new WorkspaceProjectManager { WorkspaceId = ws, UserId = owner, UserName = "o" });
        s.Document = AddDoc(db, "ActionItem", s.Item, owner);
        return s;
    }

    // ── Plumbing ─────────────────────────────────────────────────────────────

    private async Task InDbAsync(Func<AppDbContext, Task> work)
    {
        using var scope = Factory.Services.CreateScope();
        await work(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private Task LinkAsync(Sw w, Guid? parent) => InDbAsync(async db =>
    {
        foreach (var x in await db.Workspaces.IgnoreQueryFilters().Where(x => x.Id == w.S || x.Id == w.Sib).ToListAsync()) x.ParentWorkspaceId = parent;
        await db.SaveChangesAsync();
    });

    private Task<HttpResponseMessage> Get(string url, Session who) => SendAsync(HttpMethod.Get, url, who);

    private async Task<WorkspaceResponseDto> WorkspaceAsync(Session who, Guid id) => await ReadAsync<WorkspaceResponseDto>(await Get($"/api/workspaces/{id}", who));

    private async Task<List<WorkspaceListDto>> WorkspacesAsync(Session who) => await ReadAsync<List<WorkspaceListDto>>(await Get("/api/workspaces", who));

    private static readonly string[] PerRequest = { "traceId", "detail", "stackTrace", "computedAt" };

    /// <summary>Status and body without what differs from call to call; <paramref name="ids"/> written alike.</summary>
    private static async Task<string> ShapeAsync(HttpResponseMessage response, params Guid[] ids)
    {
        static void Clean(JsonNode? node)
        {
            if (node is JsonArray a) foreach (var x in a) Clean(x);
            if (node is not JsonObject o) return;
            foreach (var key in PerRequest) o.Remove(key);
            foreach (var (_, child) in o) Clean(child);
        }
        var text = await response.Content.ReadAsStringAsync();
        if (text.StartsWith('{') || text.StartsWith('['))
        {
            var node = JsonNode.Parse(text);
            Clean(node);
            text = node!.ToJsonString();
        }
        foreach (var id in ids) text = text.Replace(id.ToString(), "<id>", StringComparison.OrdinalIgnoreCase);
        return $"{(int)response.StatusCode} {text}";
    }

    private List<(string Method, string Template)> Routes() =>
        Factory.Services.GetRequiredService<IActionDescriptorCollectionProvider>().ActionDescriptors.Items.OfType<ControllerActionDescriptor>()
            .Where(a => a.AttributeRouteInfo?.Template is not null)
            .SelectMany(a => (a.ActionConstraints?.OfType<HttpMethodActionConstraint>().SelectMany(c => c.HttpMethods) ?? ["GET"])
                .Select(m => (m, Regex.Replace(a.AttributeRouteInfo!.Template!.ToLowerInvariant(), @":[a-z]+\}", "}"))))
            .Distinct().ToList();

    // ── Who gets in, and what the responses say ──────────────────────────────

    [Fact]
    public async Task The_workspace_responses_say_how_each_person_got_in_and_what_they_may_do()
    {
        var w = await BuildAsync();
        // via, settings, projects, items — on D, S, Sib; none = not in the list, and 404 by id (SW-2b).
        const string own = "direct TTT", ownRead = "direct FTT", adminDown = "parent TTT", readDown = "parent FFF", none = "404";
        foreach (var (name, who, d, s, sib) in new[]
                 {
                     ("division admin", w.DivAdmin, own, adminDown, adminDown), ("division member", w.DivMember, ownRead, readDown, readDown),
                     ("department admin", w.DeptAdmin, none, own, none), ("department member", w.DeptMember, none, ownRead, none),
                     // Decided: a direct member of the department who is an admin of the division has the admin's rights there; they got in directly.
                     ("member of S and admin of D", w.Both, own, own, adminDown), ("outsider", w.Outsider, none, none, none),
                     ("Admin role", w.Admin, " TTT", " TTT", " TTT"), ("PMO Head", w.PmoHead, " FTT", " FTT", " FTT"),
                 })
        {
            static string Say(string? via, bool settings, bool projects, bool items) => $"{via} {(settings ? 'T' : 'F')}{(projects ? 'T' : 'F')}{(items ? 'T' : 'F')}";
            var list = await WorkspacesAsync(who);
            foreach (var (id, expected) in new[] { (w.D, d), (w.S, s), (w.Sib, sib) })
            {
                if (expected == none)
                {
                    (await Get($"/api/workspaces/{id}", who)).StatusCode.Should().Be(HttpStatusCode.NotFound, $"{name}, by id");
                    list.Should().NotContain(x => x.Id == id, $"{name}, in the list");
                    continue;
                }
                var one = await WorkspaceAsync(who, id);
                Say(one.AccessVia, one.CanManageSettings, one.CanCreateProjects, one.CanCreateActionItems).Should().Be(expected, $"{name}, by id");
                var row = list.Should().ContainSingle(x => x.Id == id, $"{name}, in the list").Subject;
                (row.AccessVia, row.CanManageSettings).Should().Be((one.AccessVia, one.CanManageSettings), $"{name}, in the list");
            }
            var subs = await Get($"/api/workspaces/{w.D}/sub-workspaces", who);
            if (d == none) { subs.StatusCode.Should().Be(HttpStatusCode.NotFound, name); continue; }
            (await ReadAsync<List<WorkspaceListDto>>(subs)).Select(x => (x.Id, x.AccessVia)).Should().BeEquivalentTo(
                list.Where(x => x.Id == w.S || x.Id == w.Sib).Select(x => (x.Id, x.AccessVia)), name);
            (await WorkspaceAsync(who, w.D)).SubWorkspaceCount.Should().Be(2, name);
        }
        // The division's name reaches a sub-workspace's reader only when they see the division.
        (await WorkspaceAsync(w.DivMember, w.S)).ParentWorkspaceTitle.Should().Be(w.DTitle);
        (await WorkspaceAsync(w.DeptAdmin, w.S)).ParentWorkspaceTitle.Should().BeNull();
    }

    [Fact]
    public async Task A_member_of_the_department_who_is_an_admin_of_the_division_does_what_the_flags_say()
    {
        var w = await BuildAsync();
        var s = w.In[w.S];
        var project = JsonNode.Parse(await (await Get($"/api/projects/{s.Project}", w.Both)).Content.ReadAsStringAsync())!["data"]!;
        project["canManage"]!.GetValue<bool>().Should().BeTrue();
        project["canManageItems"]!.GetValue<bool>().Should().BeTrue();
        var item = JsonNode.Parse(await (await Get($"/api/action-items/{s.Standalone}", w.Both)).Content.ReadAsStringAsync())!["data"]!;
        (item["canWork"]!.GetValue<bool>(), item["canDelete"]!.GetValue<bool>()).Should().Be((true, true));

        (await StatusAsync(HttpMethod.Put, $"/api/workspaces/{w.S}/health-thresholds", w.Both, new { amberFromWorkingDays = 2, redAboveWorkingDays = 9 })).Should().Be(HttpStatusCode.OK);
        (await StatusAsync(HttpMethod.Put, $"/api/action-items/{s.Standalone}", w.Both, new { id = s.Standalone, title = "Changed" })).Should().Be(HttpStatusCode.OK);
        (await StatusAsync(HttpMethod.Post, $"/api/projects/{s.Project}/milestones", w.Both, MilestoneBody("New"))).Should().Be(HttpStatusCode.Created);

        // Without the link only the membership is left: the same calls are refused, the flags say so.
        await LinkAsync(w, null);
        var left = await WorkspaceAsync(w.Both, w.S);
        (left.AccessVia, left.CanManageSettings, left.CanCreateActionItems).Should().Be(("direct", false, true));
        (await StatusAsync(HttpMethod.Put, $"/api/workspaces/{w.S}/health-thresholds", w.Both, new { })).Should().Be(HttpStatusCode.Forbidden);
        (await StatusAsync(HttpMethod.Put, $"/api/action-items/{s.Standalone}", w.Both, new { id = s.Standalone, title = "Again" })).Should().Be(HttpStatusCode.Forbidden);
    }

    // ── Upward and sideways ──────────────────────────────────────────────────

    /// <summary>The reads that answered anyone with the permission until SW-2b closed them.</summary>
    private static readonly string[] ClosedBySw2b =
    {
        "api/workspaces/{id}", "api/workspaces/{id}/stats", "api/workspaces/{id}/members", "api/workspaces/{id}/assignable-users", "api/workspaces/{id}/project-managers",
        "api/workspaces/{id}/strategic-project-approvers", "api/workspaces/{id}/strategies", "api/workspaces/{id}/calendar",
    };

    [Fact]
    public async Task The_link_adds_nothing_upward_or_sideways()
    {
        var w = await BuildAsync(linked: false);
        var workspaceReads = Routes().Where(r => r.Method == "GET" && Regex.IsMatch(r.Template, @"^api/workspaces/\{(id|workspaceid)\}")).Select(r => r.Template).ToList();
        workspaceReads.Should().Contain(ClosedBySw2b).And.Contain("api/workspaces/{id}/inherited-people").And.Contain("api/workspaces/{id}/sub-workspaces");
        string Url(string template, Guid ws) => "/" + Regex.Replace(template, @"\{(id|workspaceid)\}", ws.ToString());

        var closed = new[] { (w.DeptAdmin, w.D), (w.DeptAdmin, w.Sib), (w.DeptMember, w.D), (w.DeptMember, w.Sib), (w.SibAdmin, w.D), (w.SibAdmin, w.S), (w.Outsider, w.D), (w.Outsider, w.S) };
        async Task<Dictionary<string, string>> AskAsync()
        {
            var answers = new Dictionary<string, string>();
            foreach (var (who, ws) in closed)
            {
                foreach (var t in workspaceReads) answers[$"{who.UserId} {Url(t, ws)}"] = await ShapeAsync(await Get(Url(t, ws), who));
                foreach (var url in new[]
                         {
                             $"/api/projects?workspaceId={ws}", $"/api/action-items?workspaceId={ws}&pageSize=100", $"/api/projects/{w.In[ws].Project}", $"/api/projects/{w.In[ws].Project}/people",
                             $"/api/projects/{w.In[ws].Project}/dependencies", $"/api/action-items/{w.In[ws].Item}",
                         })
                    answers[$"{who.UserId} {url}"] = await ShapeAsync(await Get(url, who));
            }
            foreach (var who in new[] { w.DeptAdmin, w.DeptMember, w.SibAdmin, w.Outsider })
            {
                foreach (var url in new[] { "/api/workspaces", "/api/workspaces/summary", "/api/projects", "/api/projects?mine=true", "/api/action-items?pageSize=100", "/api/dashboards/mine", "/api/outlook-addin/targets/workspaces?for=actionItem", "/api/committee-inbox/targets/workspaces" })
                    // One flag of the department's own row follows the link: a sub-workspace takes no sub-workspaces (SW-1).
                    answers[$"{who.UserId} {url}"] = Regex.Replace(await ShapeAsync(await Get(url, who)), "\"canAddSubWorkspace\":(true|false)", "");
                foreach (var d in JsonNode.Parse(await (await Get("/api/dashboards/mine", who)).Content.ReadAsStringAsync())!["data"]!.AsArray())
                    answers[$"{who.UserId} {d!["systemKey"]}"] = await ShapeAsync(await Get($"/api/dashboards/{d["id"]}/data", who));
            }
            return answers;
        }

        var before = await AskAsync();
        await LinkAsync(w, w.D);
        var after = await AskAsync();
        foreach (var (call, answer) in before) after[call].Should().Be(answer, call);
        after.Should().HaveCount(before.Count);

        var madeUp = Guid.NewGuid();
        foreach (var (who, ws) in closed)
        foreach (var t in workspaceReads)
        {
            var answer = await ShapeAsync(await Get(Url(t, ws), who), ws, madeUp);
            answer.Should().StartWith("404", t).And.Be(await ShapeAsync(await Get(Url(t, madeUp), who), ws, madeUp), t);
        }
    }

    // ── Every write path ─────────────────────────────────────────────────────

    private sealed record Write(string Method, string Template, string Url, Func<HttpContent?> Body);

    /// <summary>Write routes that are not decided by who sees or manages the workspace.</summary>
    private static readonly Dictionary<string, string> NotByWorkspace = new()
    {
        ["POST api/workspaces"] = "no workspace yet; under a division: checked separately below",
        ["PUT api/workspaces/{id}/parent"] = "the Admin role only — WorkspaceSettingsAccessTests",
        ["DELETE api/workspaces/{id}/parent"] = "the Admin role only — WorkspaceSettingsAccessTests",
        ["POST api/action-items/process-overdue"] = "a job over all items",
        ["PUT api/action-items/{actionitemid}/updates/{updateid}"] = "the author's own draft",
        ["POST api/action-items/{actionitemid}/updates/{updateid}/submit"] = "the author's own draft",
        ["DELETE api/action-items/{actionitemid}/updates/{updateid}"] = "the author's own draft",
        ["PUT api/action-items/{actionitemid}/sub-items/{subitemid}/updates/{updateid}"] = "the author's own draft",
        ["POST api/action-items/{actionitemid}/sub-items/{subitemid}/updates/{updateid}/submit"] = "the author's own draft",
        ["DELETE api/action-items/{actionitemid}/sub-items/{subitemid}/updates/{updateid}"] = "the author's own draft",
        ["PUT api/projects/{projectid}/status-updates/{updateid}"] = "the author's own draft",
        ["POST api/projects/{projectid}/status-updates/{updateid}/submit"] = "the author's own draft",
        ["DELETE api/projects/{projectid}/status-updates/{updateid}"] = "the author's own draft",
        ["PUT api/projects/workflow/requests/{requestid}/review"] = "the approver named on the request",
        ["PUT api/comments/{id}"] = "one's own comment",
        ["DELETE api/comments/{id}"] = "one's own comment",
        ["POST api/projects/{projectid}/meetings/{meetingid}/retry"] = "the uploader's own failed import",
    };

    /// <summary>Not a right of a workspace's admin, so an inherited one does not have it either (403 for both).</summary>
    private static readonly string[] NotForWorkspaceAdmins =
    {
        "POST api/projects/workflow/submit",                                          // its PMs and the Admin role (B5; refused with 400)
        "POST api/projects/{projectid}/decisions/{decisionid}/decide",                 // the decision's owner, a sponsor, the Admin role
        "DELETE api/documents/{id}",                                                  // who uploaded it, the item's creator and assignees, the Admin role (A-4)
    };

    /// <summary>
    /// Refused to an inherited member with another status than 403, as to anyone without the right: a submit is a 400 with the
    /// reason; an import asks first whether the feature is on (here it is off — who may import is <c>canImport</c>, checked below).
    /// </summary>
    private static readonly Dictionary<string, HttpStatusCode> OtherRefusal = new()
    {
        ["POST api/projects/workflow/submit"] = HttpStatusCode.BadRequest,
        ["POST api/projects/{projectid}/meetings"] = HttpStatusCode.ServiceUnavailable,
    };

    private static List<Write> Writes(Sw w)
    {
        var (s, ws, member) = (w.In[w.S], w.S, w.DeptMember.UserId);
        var owner = w.DeptAdmin.UserId;
        var list = new List<Write>();
        void Add(string method, string template, string url, object? body = null) => list.Add(new Write(method, template, "/" + url, () =>
            body is null ? null : System.Net.Http.Json.JsonContent.Create(body, options: JsonOptions)));
        var item = new { title = "New", description = "", workspaceId = ws, assigneeIds = new[] { member }, priority = "medium", dueDate = End };
        var projectBody = new
        {
            name = "New", workspaceId = ws, projectType = "operational", priority = "medium", projectManagerUserId = owner, sponsorUserIds = new[] { owner },
            plannedStartDate = Start, plannedEndDate = End,
        };

        // Create.
        Add("POST", "api/action-items", "api/action-items", item);
        Add("POST", "api/action-items", "api/action-items", new { item.title, item.description, item.workspaceId, item.assigneeIds, item.priority, item.dueDate, startDate = Start, projectId = s.Project, milestoneId = s.Milestone });
        Add("POST", "api/projects", "api/projects", projectBody);
        // Settings.
        const string W = "api/workspaces/{id}", X = "api/workspaces/{workspaceid}";
        Add("PUT", W, $"api/workspaces/{ws}", new { id = ws, title = "Renamed", organizationUnit = "Integration", orgUnitId = w.Unit, isActive = true, admins = new[] { new { userId = owner, userName = "o" } } });
        Add("POST", W + "/members", $"api/workspaces/{ws}/members", new { userId = w.Outsider.UserId, userName = "o" });
        Add("DELETE", W + "/members/{userid}", $"api/workspaces/{ws}/members/{w.Outsider.UserId}");
        Add("POST", W + "/members/from-org-unit", $"api/workspaces/{ws}/members/from-org-unit", new { orgUnitId = w.Unit });
        Add("PUT", W + "/strategy", $"api/workspaces/{ws}/strategy", new { });
        Add("PUT", W + "/strategies", $"api/workspaces/{ws}/strategies", new { strategicPlanIds = Array.Empty<Guid>() });
        Add("PUT", W + "/calendar", $"api/workspaces/{ws}/calendar", new { });
        Add("POST", W + "/project-managers", $"api/workspaces/{ws}/project-managers", new { userId = member });
        Add("DELETE", W + "/project-managers/{userid}", $"api/workspaces/{ws}/project-managers/{member}");
        Add("POST", W + "/strategic-project-approvers", $"api/workspaces/{ws}/strategic-project-approvers", new { userId = member });
        Add("PUT", W + "/strategic-project-approvers/reorder", $"api/workspaces/{ws}/strategic-project-approvers/reorder", new { userIds = new[] { member }, orderedUserIds = new[] { member } });
        Add("DELETE", W + "/strategic-project-approvers/{userid}", $"api/workspaces/{ws}/strategic-project-approvers/{member}");
        Add("PUT", X + "/health-thresholds", $"api/workspaces/{ws}/health-thresholds", new { amberFromWorkingDays = 2, redAboveWorkingDays = 9 });
        Add("POST", X + "/office-staff", $"api/workspaces/{ws}/office-staff", new { userId = member });
        Add("DELETE", X + "/office-staff/{userid}", $"api/workspaces/{ws}/office-staff/{member}");
        Add("POST", X + "/project-classifications", $"api/workspaces/{ws}/project-classifications", new { name = "Another" });
        Add("PUT", X + "/project-classifications/reorder", $"api/workspaces/{ws}/project-classifications/reorder", new { });
        Add("PUT", X + "/project-classifications/{classificationid}", $"api/workspaces/{ws}/project-classifications/{s.Classification}", new { name = "Renamed", isActive = true });
        Add("DELETE", X + "/project-classifications/{classificationid}", $"api/workspaces/{ws}/project-classifications/{s.Classification}");
        // Action items.
        const string A = "api/action-items/{id}", AI = "api/action-items/{actionitemid}", F = "api/action-items/workflow/";
        Add("PUT", A, $"api/action-items/{s.Item}", new { id = s.Item, title = "Renamed" });
        Add("PUT", A, $"api/action-items/{s.Item}", new { id = s.Item, dueDate = End.AddDays(-2) });
        Add("PUT", A, $"api/action-items/{s.Standalone}", new { id = s.Standalone, title = "Renamed" });
        Add("PATCH", A + "/status", $"api/action-items/{s.Item}/status", new { status = "inProgress" });
        Add("PATCH", A + "/restore", $"api/action-items/{s.DeletedItem}/restore");
        Add("POST", AI + "/sub-items", $"api/action-items/{s.Item}/sub-items", new { title = "New", endDate = End.AddDays(-7), assigneeIds = new[] { member } });
        Add("PUT", AI + "/sub-items/{subitemid}", $"api/action-items/{s.Item}/sub-items/{s.Sub}", new { title = "Renamed", endDate = End, assigneeIds = new[] { member } });
        Add("PATCH", AI + "/sub-items/{subitemid}/done", $"api/action-items/{s.Item}/sub-items/{s.Sub}/done", new { isDone = true });
        Add("PUT", AI + "/sub-items/reorder", $"api/action-items/{s.Item}/sub-items/reorder", new { subItemIds = new[] { s.SpareSub, s.Sub }, orderedIds = new[] { s.SpareSub, s.Sub } });
        Add("DELETE", AI + "/sub-items/{subitemid}", $"api/action-items/{s.Item}/sub-items/{s.SpareSub}");
        Add("POST", AI + "/updates", $"api/action-items/{s.Item}/updates", new { content = "u" });
        Add("POST", AI + "/sub-items/{subitemid}/updates", $"api/action-items/{s.Item}/sub-items/{s.Sub}/updates", new { content = "u" });
        Add("PUT", F + "requests/{requestid}/review", $"api/action-items/workflow/requests/{s.Request}/review", new { requestId = s.Request, isApproved = false, reviewComment = "no" });
        Add("POST", F + "date-change-request", $"{F}date-change-request", new { actionItemId = s.Standalone, newDueDate = End.AddDays(-1), reason = "r" });
        Add("POST", F + "status-change-request", $"{F}status-change-request", new { actionItemId = s.Standalone, newStatus = "done", reason = "r" });
        Add("POST", F + "escalate", $"{F}escalate", new { actionItemId = s.Item, reason = "r" });
        Add("POST", F + "give-direction", $"{F}give-direction", new { actionItemId = s.Escalated, directionText = "Do it" });
        // Files and comments.
        MultipartFormDataContent File(string type, Guid id)
        {
            var file = new ByteArrayContent("%PDF-1.4"u8.ToArray()) { Headers = { ContentType = new MediaTypeHeaderValue("application/pdf") } };
            return new MultipartFormDataContent { { new StringContent(type), "entityType" }, { new StringContent(id.ToString()), "entityId" }, { new StringContent("n"), "name" }, { file, "file", "n.pdf" } };
        }
        foreach (var (type, id) in new[] { ("ActionItem", s.Item), ("Milestone", s.Milestone), ("ProjectRisk", s.Risk), ("ProjectDecision", s.Decision) })
            list.Add(new Write("POST", "api/documents", "/api/documents", () => File(type, id)));
        Add("DELETE", "api/documents/{id}", $"api/documents/{s.Document}");
        Add("POST", "api/comments", $"api/comments?entityType=Milestone&entityId={s.Milestone}", new { content = "c" });
        Add("POST", "api/comments", $"api/comments?entityType=ProjectRisk&entityId={s.Risk}", new { content = "c" });
        // Projects.
        const string P = "api/projects/{projectid}";
        var p = $"api/projects/{s.Project}";
        Add("PUT", "api/projects/{id}", p, new { name = "Renamed", projectType = "operational", status = "active", priority = "medium", projectManagerUserId = owner, sponsorUserIds = new[] { owner }, plannedStartDate = Start, plannedEndDate = End });
        Add("PATCH", "api/projects/{id}/restore", $"api/projects/{s.DeletedProject}/restore");
        Add("POST", "api/projects/workflow/submit", "api/projects/workflow/submit", new { projectId = s.Draft, reason = "r" });
        Add("POST", P + "/people", p + "/people", new { userId = w.Outsider.UserId, role = "viewer" });
        Add("DELETE", P + "/people/{role}/{userid}", $"{p}/people/viewer/{w.Outsider.UserId}");
        Add("POST", P + "/milestones", p + "/milestones", MilestoneBody("New"));
        Add("PUT", P + "/milestones/{milestoneid}", $"{p}/milestones/{s.Milestone}", MilestoneBody("Renamed"));
        Add("DELETE", P + "/milestones/{milestoneid}", $"{p}/milestones/{s.SpareMilestone}");
        var risk = new { projectId = s.Project, title = "R", description = "d", category = "General", probabilityScore = 2, impactScore = 2, status = "Open", dueDate = End };
        Add("POST", P + "/risks", p + "/risks", risk);
        Add("PUT", P + "/risks/{riskid}", $"{p}/risks/{s.Risk}", risk);
        Add("DELETE", P + "/risks/{riskid}", $"{p}/risks/{s.Risk}");
        Add("PATCH", P + "/risks/{riskid}/restore", $"{p}/risks/{s.DeletedRisk}/restore");
        var decision = new { title = "D", decisionOwnerUserId = member };
        Add("POST", P + "/decisions", p + "/decisions", decision);
        Add("PUT", P + "/decisions/{decisionid}", $"{p}/decisions/{s.Decision}", decision);
        Add("POST", P + "/decisions/{decisionid}/decide", $"{p}/decisions/{s.Decision}/decide", new { decisionText = "Yes" });
        Add("POST", P + "/decisions/{decisionid}/withdraw", $"{p}/decisions/{s.Decision}/withdraw");
        Add("DELETE", P + "/decisions/{decisionid}", $"{p}/decisions/{s.SpareDecision}");
        Add("PATCH", P + "/decisions/{decisionid}/restore", $"{p}/decisions/{s.DeletedDecision}/restore");
        Add("DELETE", P + "/dependencies/{dependencyid}", $"{p}/dependencies/{s.Dependency}");
        Add("POST", P + "/dependencies", p + "/dependencies", new { predecessorProjectId = w.In[w.Sib].Project });
        Add("POST", P + "/status-updates", p + "/status-updates", new { reportDate = DateTime.UtcNow.Date.AddDays(-1), done = "x" });
        Add("POST", P + "/status-updates/request", p + "/status-updates/request");
        var (m, M) = ($"{p}/meetings/{s.Meeting}", P + "/meetings/{meetingid}");
        list.Add(new Write("POST", P + "/meetings", "/" + p + "/meetings", () => File("x", s.Project)));
        Add("PUT", M, m, new { title = "Renamed" });
        Add("PUT", M + "/actions/{actionid}", $"{m}/actions/{s.MeetingAction}", new { title = "A", assigneeIds = new[] { member }, plannedEnd = "2030-06-28", priority = "medium" });
        Add("PATCH", M + "/actions/{actionid}/unskip", $"{m}/actions/{s.SkippedAction}/unskip");
        Add("PATCH", M + "/actions/{actionid}/skip", $"{m}/actions/{s.SkippedAction}/skip");
        Add("POST", M + "/convert", $"{m}/convert", new { actionIds = new[] { s.MeetingAction } });
        Add("POST", M + "/complete", $"{m}/complete");
        Add("POST", M + "/reopen", $"{p}/meetings/{s.CompletedMeeting}/reopen");
        Add("DELETE", M, $"{p}/meetings/{s.CompletedMeeting}");
        // What ends a record, last.
        Add("DELETE", A, $"api/action-items/{s.Standalone}");
        Add("DELETE", "api/projects/{id}", $"api/projects/{s.Draft}");
        Add("DELETE", W, $"api/workspaces/{ws}");
        Add("PATCH", W + "/restore", $"api/workspaces/{ws}/restore");
        return list;
    }

    private async Task<HttpResponseMessage> CallAsync(Write write, Session who)
    {
        var request = new HttpRequestMessage(new HttpMethod(write.Method), write.Url) { Content = write.Body() };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", who.Token);
        return await Client.SendAsync(request);
    }

    /// <summary>
    /// Every write route under a workspace: the inherited member is refused with the reason and nothing changes; the inherited
    /// admin is let in like the workspace's own admin. A new write route fails here until it is in the list or named as not decided by the workspace.
    /// </summary>
    [Fact]
    public async Task An_inherited_member_writes_nothing_and_an_inherited_admin_is_let_in_everywhere()
    {
        var w = await BuildAsync();
        var writes = Writes(w);
        var known = writes.Select(x => $"{x.Method} {x.Template}").Concat(NotByWorkspace.Keys).Distinct().ToList();
        var routes = Routes().Where(r => r.Method != "GET" && Regex.IsMatch(r.Template, "^api/(workspaces|projects|action-items|documents|comments)(/|$)")).Select(r => $"{r.Method} {r.Template}").ToList();
        routes.Except(known).Should().BeEmpty("a new write route must say here what an inherited member and an inherited admin get");
        known.Except(routes).Should().BeEmpty("every line is a route that exists");

        async Task<string> RecordsAsync()
        {
            var all = new List<string>();
            var s = w.In[w.S];
            foreach (var url in new[]
                     {
                         $"/api/workspaces/{w.S}", $"/api/workspaces/{w.S}/members", $"/api/workspaces/{w.S}/project-managers", $"/api/workspaces/{w.S}/project-classifications", $"/api/projects?workspaceId={w.S}",
                         $"/api/action-items?workspaceId={w.S}&pageSize=100&sortBy=createdAt", $"/api/projects/{s.Project}", $"/api/projects/{s.Project}/people", $"/api/projects/{s.Project}/milestones", $"/api/projects/{s.Project}/risks",
                         $"/api/projects/{s.Project}/decisions", $"/api/projects/{s.Project}/dependencies", $"/api/projects/{s.Project}/status-updates", $"/api/projects/{s.Project}/meetings",
                         $"/api/action-items/{s.Item}/sub-items", $"/api/action-items/{s.Item}/updates", $"/api/documents?entityType=ActionItem&entityId={s.Item}",
                     })
            {
                var answer = await Get(url, w.Admin);
                answer.StatusCode.Should().Be(HttpStatusCode.OK, url);
                all.Add(await ShapeAsync(answer));
            }
            return string.Join("\n", all);
        }

        var before = await RecordsAsync();
        var wrong = new List<string>();
        foreach (var x in writes)
        {
            var refused = await CallAsync(x, w.DivMember);
            var reason = await ReasonAsync(refused);
            _out.WriteLine($"member {x.Method} {x.Url} → {(int)refused.StatusCode} {reason}");
            if (refused.StatusCode != OtherRefusal.GetValueOrDefault($"{x.Method} {x.Template}", HttpStatusCode.Forbidden) || string.IsNullOrEmpty(reason)) wrong.Add($"member {x.Method} {x.Url} → {(int)refused.StatusCode} {reason}");
        }
        wrong.Should().BeEmpty();
        (await RecordsAsync()).Should().Be(before, "nothing was changed by the refused calls");

        foreach (var (who, may) in new[] { (w.DivMember, false), (w.DivAdmin, true) })
            JsonNode.Parse(await (await Get($"/api/projects/{w.In[w.S].Project}/meetings", who)).Content.ReadAsStringAsync())!["data"]!["canImport"]!.GetValue<bool>().Should().Be(may);

        foreach (var x in writes)
        {
            var answer = await CallAsync(x, w.DivAdmin);
            _out.WriteLine($"admin {x.Method} {x.Url} → {(int)answer.StatusCode} {await ReasonAsync(answer)}");
            var refused = answer.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound || (x.Template.EndsWith("workflow/submit") && answer.StatusCode == HttpStatusCode.BadRequest);
            if (refused != NotForWorkspaceAdmins.Contains($"{x.Method} {x.Template}")) wrong.Add($"admin {x.Method} {x.Url} → {(int)answer.StatusCode} {await ReasonAsync(answer)}");
        }
        wrong.Should().BeEmpty();

        // And under the division itself: its member still creates there (their own membership), but no sub-workspace.
        (await CreateItemAsync(w.DivMember, w.D, null)).StatusCode.Should().Be(HttpStatusCode.Created);
        (await StatusAsync(HttpMethod.Post, "/api/workspaces", w.DivMember, new
        {
            title = "X", organizationUnit = "x", orgUnitId = w.Unit, parentWorkspaceId = w.D, admins = new[] { new { userId = w.DivMember.UserId, userName = "x" } },
        })).Should().Be(HttpStatusCode.Forbidden);
    }

    private static async Task<string?> ReasonAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        return text.StartsWith('{') ? JsonNode.Parse(text)!["message"]?.GetValue<string>() : text;
    }

    // ── People lists, pools, pickers, notifications ──────────────────────────

    [Fact]
    public async Task The_divisions_people_are_on_no_list_of_people_of_the_sub_workspace()
    {
        var w = await BuildAsync(linked: false);
        var s = w.In[w.S];
        await AddRoleAsync(w.DivMember, AppRoles.VP);
        await AddRoleAsync(w.DeptMember, AppRoles.VP);
        await InDbAsync(async db =>
        {
            foreach (var who in new[] { w.DivMember, w.DivAdmin, w.DeptMember })
            {
                var item = NewItem(w.S, null, null, "Office " + who.UserId, w.DeptMember.UserId);
                item.CreatedByUserId = who.UserId;
                db.ActionItems.Add(item);
            }
            await db.SaveChangesAsync();
        });
        var lists = new[]
        {
            $"/api/workspaces/{w.S}/members", $"/api/workspaces/{w.S}/assignable-users", $"/api/workspaces/{w.S}/project-managers", $"/api/workspaces/{w.S}/strategic-project-approvers",
            $"/api/workspaces/{w.S}/office-staff", $"/api/projects/{s.Project}/people", $"/api/projects/{s.Project}/assignable-users", $"/api/projects/{s.Project}/decisions/owner-candidates",
            $"/api/projects/{s.Project}/meetings/{s.Meeting}/review", $"/api/workspaces/by-admin/{w.DivAdmin.UserId}",
            $"/api/action-items?createdByOfficeOf={w.S}&pageSize=100",   // office creators: VP holders who belong to the office themselves
        };
        async Task<List<string>> AskAsync()
        {
            var answers = new List<string>();
            foreach (var url in lists)
            {
                var response = await Get(url, w.DeptAdmin);
                response.StatusCode.Should().Be(HttpStatusCode.OK, url);
                answers.Add(url + " " + await ShapeAsync(response));
            }
            return answers;
        }
        var before = await AskAsync();
        await LinkAsync(w, w.D);
        (await AskAsync()).Should().Equal(before);
        foreach (var answer in before.Where(a => !a.Contains("by-admin")))
            answer.Should().NotContain(w.DivAdmin.UserId).And.NotContain(w.DivMember.UserId);
        before[^1].Should().Contain("Office " + w.DeptMember.UserId, "the department's own VP counts, so the comparison shows something");
        var detail = await WorkspaceAsync(w.DivAdmin, w.S);
        detail.Admins.Select(a => a.UserId).Should().Equal(w.DeptAdmin.UserId);

        // The server refuses them where it checks the pool, whoever asks.
        foreach (var who in new[] { w.DeptAdmin, w.DivAdmin })
        foreach (var person in new[] { w.DivAdmin.UserId, w.DivMember.UserId })
        {
            (await StatusAsync(HttpMethod.Post, $"/api/action-items/{s.Item}/sub-items", who, new { title = "x", endDate = End, assigneeIds = new[] { person } })).Should().Be(HttpStatusCode.BadRequest);
            (await StatusAsync(HttpMethod.Post, $"/api/projects/{s.Project}/decisions", who, new { title = "x", decisionOwnerUserId = person })).Should().Be(HttpStatusCode.BadRequest);
            ((int)await StatusAsync(HttpMethod.Post, $"/api/workspaces/{w.S}/office-staff", who, new { userId = person })).Should().BeInRange(400, 409);
            var target = await SendAsync(HttpMethod.Post, "/api/outlook-addin/targets/assignees", who, new { workspaceId = w.S, emails = new[] { $"a5.sw2.divadmin.{w.N}@integration.test" } });
            target.StatusCode.Should().Be(HttpStatusCode.OK);
            (await target.Content.ReadAsStringAsync()).Should().Contain("\"assignable\":false").And.NotContain(w.DivAdmin.UserId);
        }
        // Where to create follows the rights: the inherited admin is offered S, the inherited member is not.
        (await (await Get("/api/outlook-addin/targets/workspaces?for=actionItem", w.DivAdmin)).Content.ReadAsStringAsync()).Should().Contain(w.S.ToString());
        (await (await Get("/api/outlook-addin/targets/workspaces?for=actionItem", w.DivMember)).Content.ReadAsStringAsync()).Should().NotContain(w.S.ToString()).And.Contain(w.D.ToString());
        // The committee inbox makes its caller an assignee, so an inherited admin is not offered S there.
        (await (await Get("/api/committee-inbox/targets/workspaces", w.DivAdmin)).Content.ReadAsStringAsync()).Should().NotContain(w.S.ToString()).And.Contain(w.D.ToString());
    }

    [Fact]
    public async Task A_request_on_a_department_item_is_told_to_the_departments_own_admins_only()
    {
        var w = await BuildAsync();
        await InDbAsync(async db =>
        {
            db.ActionItemWorkflowRequests.RemoveRange(await db.ActionItemWorkflowRequests.Where(r => r.ActionItemId == w.In[w.S].Item).ToListAsync());
            await db.SaveChangesAsync();
        });
        (await StatusAsync(HttpMethod.Post, "/api/action-items/workflow/date-change-request", w.DeptMember,
            new { actionItemId = w.In[w.S].Item, newDueDate = End.AddDays(-1), reason = "r" })).Should().Be(HttpStatusCode.OK);

        List<string> told = new();
        for (var i = 0; i < 100 && told.Count == 0; i++)
        {
            await Task.Delay(50);
            await InDbAsync(async db => told = await db.AppNotifications.Where(x => x.RelatedEntityId == w.In[w.S].Item).Select(x => x.UserId).ToListAsync());
        }
        told.Distinct().Should().Equal(w.DeptAdmin.UserId);
        Factory.Emails.Sent.Where(e => e.RelatedEntityId == w.In[w.S].Item).SelectMany(e => e.Recipients)
            .Should().NotContain(r => r.Contains("sw2.divadmin") || r.Contains("sw2.divmember"));
        // They can still decide it: an inherited admin manages the project.
        (await (await Get("/api/action-items/workflow/pending-reviews", w.DivAdmin)).Content.ReadAsStringAsync()).Should().Contain(w.In[w.S].Item.ToString());
        (await (await Get("/api/action-items/workflow/pending-reviews", w.DivMember)).Content.ReadAsStringAsync()).Should().NotContain(w.In[w.S].Item.ToString());
    }

    // ── Lists equal figures ──────────────────────────────────────────────────

    [Fact]
    public async Task What_an_inherited_reader_counts_is_what_they_can_list()
    {
        var w = await BuildAsync();
        async Task<JsonNode> Data(string url, Session who)
        {
            var response = await Get(url, who);
            response.StatusCode.Should().Be(HttpStatusCode.OK, url);
            return JsonNode.Parse(await response.Content.ReadAsStringAsync())!["data"]!;
        }
        static List<Guid> Ids(JsonNode list) => (list as JsonArray ?? list["items"]!.AsArray()).Select(x => x!["id"]!.GetValue<Guid>()).ToList();

        foreach (var who in new[] { w.DivAdmin, w.DivMember })
        {
            foreach (var ws in new[] { w.D, w.S, w.Sib })
            {
                var s = w.In[ws];
                var projects = Ids(await Data($"/api/projects?workspaceId={ws}&pageSize=100", who));
                projects.Should().BeEquivalentTo(new[] { s.Project, s.Draft });
                var items = Ids(await Data($"/api/action-items?workspaceId={ws}&pageSize=100", who));
                items.Should().BeEquivalentTo(new[] { s.Item, s.Standalone, s.Escalated });

                foreach (var d in (await Data("/api/dashboards/mine", who)).AsArray().Where(d => d!["systemKey"]?.GetValue<string>() is "actions" or "projects"))
                {
                    var widgets = (await Data($"/api/dashboards/{d!["id"]}/data?workspaceId={ws}", who))["widgets"]!.AsArray();
                    var key = d["systemKey"]!.GetValue<string>() == "actions" ? "actions.stats" : "projects.stats";
                    var figure = widgets.Single(x => x!["widgetKey"]!.GetValue<string>() == key)!;
                    figure["data"]!["total"]!.GetValue<int>().Should().Be(key == "actions.stats" ? items.Count : projects.Count, $"{key} in {ws}");
                    if (key == "actions.stats")
                        Ids(await Data($"/api/dashboards/{d["id"]}/widgets/{figure["widgetId"] ?? figure["id"]}/items?workspaceId={ws}&pageSize=100", who)).Should().BeEquivalentTo(items);
                }
            }
            // Everything at once, and the opposite side: My Projects follows a project role, which the division gives nobody.
            Ids(await Data("/api/action-items?pageSize=100", who)).Should().HaveCount(9);
            Ids(await Data("/api/projects?pageSize=100", who)).Should().HaveCount(6);
            Ids(await Data("/api/projects?mine=true&pageSize=100", who)).Should().BeEquivalentTo(who == w.DivAdmin ? new[] { w.In[w.D].Project, w.In[w.D].Draft } : Array.Empty<Guid>());
        }
        foreach (var who in new[] { w.DeptAdmin, w.DeptMember })
        {
            Ids(await Data("/api/action-items?pageSize=100", who)).Should().HaveCount(3);
            Ids(await Data("/api/projects?pageSize=100", who)).Should().HaveCount(2);
        }
    }

    // ── The next request, private workspaces ─────────────────────────────────

    [Fact]
    public async Task Leaving_the_division_or_moving_the_workspace_ends_the_access_on_the_next_request()
    {
        var w = await BuildAsync();
        async Task SeesAsync(Session who, bool yes, string why)
        {
            (await WorkspacesAsync(who)).Any(x => x.Id == w.S).Should().Be(yes, why);
            (await StatusAsync(HttpMethod.Get, $"/api/workspaces/{w.S}/tags", who)).Should().Be(yes ? HttpStatusCode.OK : HttpStatusCode.NotFound, why);
        }
        await SeesAsync(w.DivMember, true, "a member of the division");
        (await StatusAsync(HttpMethod.Delete, $"/api/workspaces/{w.D}/members/{w.DivMember.UserId}", w.DivAdmin)).Should().Be(HttpStatusCode.NoContent);
        await SeesAsync(w.DivMember, false, "removed from the division");
        (await StatusAsync(HttpMethod.Post, $"/api/workspaces/{w.D}/members", w.DivAdmin, new { userId = w.DivMember.UserId, userName = "m" })).Should().Be(HttpStatusCode.Created);
        await SeesAsync(w.DivMember, true, "added again");

        (await StatusAsync(HttpMethod.Delete, $"/api/workspaces/{w.S}/parent", w.Admin)).Should().Be(HttpStatusCode.NoContent);
        await SeesAsync(w.DivMember, false, "the workspace left the division");
        await SeesAsync(w.DivAdmin, false, "the workspace left the division");
        (await StatusAsync(HttpMethod.Put, $"/api/workspaces/{w.S}/health-thresholds", w.DivAdmin, new { })).Should().Be(HttpStatusCode.NotFound);
        (await StatusAsync(HttpMethod.Put, $"/api/workspaces/{w.S}/parent", w.Admin, new { parentWorkspaceId = w.D })).Should().Be(HttpStatusCode.OK);
        await SeesAsync(w.DivAdmin, true, "back under the division");

        // An admin of the division replaced on its edit loses the rights too.
        (await StatusAsync(HttpMethod.Put, $"/api/workspaces/{w.D}", w.Admin, new
        {
            id = w.D, title = w.DTitle, organizationUnit = "Integration", orgUnitId = w.Unit, isActive = true, admins = new[] { new { userId = w.Both.UserId, userName = "b" } },
        })).Should().Be(HttpStatusCode.OK);
        await SeesAsync(w.DivAdmin, false, "no longer an admin of the division");
        (await StatusAsync(HttpMethod.Put, $"/api/workspaces/{w.S}/health-thresholds", w.DivAdmin, new { })).Should().Be(HttpStatusCode.NotFound);
    }

    [Theory]
    [InlineData(true)]    // the sub-workspace is private
    [InlineData(false)]   // the division is
    public async Task A_link_with_a_private_side_gives_nothing(bool sub)
    {
        // SW-1 refuses such a link; this one is written past the rules.
        var w = await BuildAsync();
        var hidden = sub ? w.S : w.D;
        await InDbAsync(async db =>
        {
            (await db.Workspaces.IgnoreQueryFilters().SingleAsync(x => x.Id == hidden)).IsPrivate = true;
            await db.SaveChangesAsync();
        });
        foreach (var who in new[] { w.DivAdmin, w.DivMember })
        {
            (await WorkspacesAsync(who)).Should().NotContain(x => x.Id == w.S);
            (await StatusAsync(HttpMethod.Put, $"/api/workspaces/{w.S}/health-thresholds", who, new { })).Should().Be(HttpStatusCode.NotFound);
            (await StatusAsync(HttpMethod.Get, $"/api/workspaces/{w.S}/inherited-people", who)).Should().Be(HttpStatusCode.NotFound);
        }
        (await PeopleAsync(w.S, w.DeptAdmin)).Should().BeEmpty();
        var both = await WorkspaceAsync(w.Both, w.S);
        (both.AccessVia, both.CanManageSettings).Should().Be(("direct", false));
    }

    // ── GET /{id}/inherited-people ───────────────────────────────────────────

    private async Task<List<InheritedPersonDto>> PeopleAsync(Guid ws, Session who)
    {
        var response = await Get($"/api/workspaces/{ws}/inherited-people", who);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await ReadAsync<List<InheritedPersonDto>>(response);
    }

    [Fact]
    public async Task The_people_from_the_division_are_named_apart_from_the_workspaces_own()
    {
        var w = await BuildAsync();
        var gone = await SignInAsync($"sw2.gone.{w.N}", AppRoles.TeamMember);
        await InDbAsync(async db =>
        {
            db.WorkspaceMembers.Add(new WorkspaceMember { WorkspaceId = w.D, UserId = gone.UserId, UserName = "gone" });
            db.WorkspaceMembers.Add(new WorkspaceMember { WorkspaceId = w.D, UserId = w.DivAdmin.UserId, UserName = "also a member" });
            (await db.Users.SingleAsync(u => u.Id == gone.UserId)).IsActive = false;
            (await db.Users.SingleAsync(u => u.Id == w.DivMember.UserId)).OrgUnitId = w.Unit;
            await db.SaveChangesAsync();
        });
        foreach (var who in new[] { w.Admin, w.PmoHead, w.DivAdmin, w.DivMember, w.DeptAdmin, w.DeptMember, w.Both })
        {
            var people = await PeopleAsync(w.S, who);
            people.Select(p => (p.UserId, p.Role)).Should().BeEquivalentTo(new[] { (w.DivAdmin.UserId, "admin"), (w.Both.UserId, "admin"), (w.DivMember.UserId, "member") },
                "active people, each once; an admin who is also a member is an admin");
            people.Select(p => p.Role).Should().BeInAscendingOrder(StringComparer.Ordinal);
            var member = people.Single(p => p.UserId == w.DivMember.UserId);
            (member.Email, member.OrgUnitName).Should().Be(($"a5.sw2.divmember.{w.N}@integration.test", $"SW-2 {w.N}"));
            member.UserName.Should().NotBeNullOrWhiteSpace();
        }
        // The department's people do not see the division, and it is not named to them here either.
        (await (await Get($"/api/workspaces/{w.S}/inherited-people", w.DeptAdmin)).Content.ReadAsStringAsync()).Should().NotContain(w.D.ToString()).And.NotContain(w.DTitle);
        (await PeopleAsync(w.D, w.DivAdmin)).Should().BeEmpty("a division has no parent");

        var madeUp = Guid.NewGuid();
        foreach (var (who, ws) in new[] { (w.Outsider, w.S), (w.SibAdmin, w.S), (w.DeptAdmin, w.D), (w.DeptAdmin, w.Sib) })
        {
            var hidden = await ShapeAsync(await Get($"/api/workspaces/{ws}/inherited-people", who), ws, madeUp);
            hidden.Should().StartWith("404").And.Be(await ShapeAsync(await Get($"/api/workspaces/{madeUp}/inherited-people", who), ws, madeUp));
        }
        (await SendAsync(HttpMethod.Get, $"/api/workspaces/{w.S}/inherited-people", null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        var plain = await SignInAsync($"sw2.plain.{w.N}", AppRoles.TeamMember);
        (await StatusAsync(HttpMethod.Get, $"/api/workspaces/{w.S}/inherited-people", plain)).Should().Be(HttpStatusCode.Forbidden, "Workspaces.View");
    }
}
