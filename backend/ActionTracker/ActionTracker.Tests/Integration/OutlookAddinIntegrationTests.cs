using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using ActionTracker.API.Controllers;
using ActionTracker.Application.Common;
using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Application.Features.CreateTargets.DTOs;
using ActionTracker.Application.Features.CreateTargets.Services;
using ActionTracker.Application.Features.Documents.Services;
using ActionTracker.Application.Features.OutlookAddin;
using ActionTracker.Application.Features.OutlookAddin.DTOs;
using ActionTracker.Application.Features.OutlookAddin.Services;
using ActionTracker.Application.Permissions;
using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// WO-2026-13 O-1 through the real pipeline. Four workspaces — W1 public, W2 private, W3 public
/// but inactive, W4 public with an empty Project Managers list — and seven kinds of caller: the
/// Admin role, a workspace admin, a workspace member, a project manager on W1's PM list, a
/// project-only additional PM of a project in W2, a member of W2, and an outsider (plus a Viewer
/// and a person whose OutlookAddin.Use is revoked). For every caller, each listed target is
/// followed by the real create (POST /api/action-items, POST /api/projects) and succeeds, and each
/// unlisted one of the world is refused. Also: 401 / 403 on every route, the links privacy (a
/// private workspace's record for its members only), the assignee answer for an address outside
/// the pool, the 404 text for a hidden id, the 400s and the context.
/// </summary>
public class OutlookAddinIntegrationTests : ProjectPeopleIntegrationTestBase, IClassFixture<ActionTrackerWebApplicationFactory>
{
    public OutlookAddinIntegrationTests(ActionTrackerWebApplicationFactory factory) : base(factory) { }

    private sealed class O1World
    {
        public string N = "";
        public Guid W1, W2, W3, W4;
        public Guid P1, P1Closed, P3, PP;
        public Guid M1, MGeneral, MDeleted;
        public Guid ItemW1, ItemPrivate, ItemDeleted;
        public Session Admin = null!, WsAdmin = null!, Member = null!, LeadPm = null!, ProjectOnly = null!,
            PrivMember = null!, PrivOther = null!, Outsider = null!;

        public Guid[] Workspaces => new[] { W1, W2, W3, W4 };
        public Guid[] Projects => new[] { P1, P1Closed, P3, PP };

        public IEnumerable<(string Name, Session S)> Callers() => new[]
        {
            ("admin", Admin), ("wsAdmin", WsAdmin), ("member", Member), ("leadPm", LeadPm),
            ("projectOnly", ProjectOnly), ("privMember", PrivMember), ("outsider", Outsider),
        };

        public string Name(Guid id) =>
            id == W1 ? "W1" : id == W2 ? "W2" : id == W3 ? "W3" : id == W4 ? "W4"
            : id == P1 ? "P1" : id == P1Closed ? "P1Closed" : id == P3 ? "P3" : id == PP ? "PP" : id.ToString();
    }

    private static string Email(string name) => $"a5.{name}@integration.test";

    private async Task<O1World> BuildAsync()
    {
        var n = Guid.NewGuid().ToString("N")[..8];
        var w = new O1World
        {
            N = n,
            Admin       = await SignInAsync($"o1.admin.{n}", AppRoles.Admin),
            WsAdmin     = await SignInAsync($"o1.wsadmin.{n}", AppRoles.ProjectManager),
            Member      = await SignInAsync($"o1.member.{n}", AppRoles.TeamMember),
            LeadPm      = await SignInAsync($"o1.leadpm.{n}", AppRoles.ProjectManager),
            ProjectOnly = await SignInAsync($"o1.projectonly.{n}", AppRoles.ProjectManager),
            PrivMember  = await SignInAsync($"o1.privmember.{n}", AppRoles.ProjectManager),
            PrivOther   = await SignInAsync($"o1.privother.{n}", AppRoles.TeamMember),
            Outsider    = await SignInAsync($"o1.outsider.{n}", AppRoles.ProjectManager),
        };
        w.W1 = await AddWorkspaceAsync("O-1 W1", [w.WsAdmin.UserId], [w.Member.UserId]);
        w.W2 = await AddWorkspaceAsync("O-1 W2", [], [w.PrivMember.UserId, w.PrivOther.UserId], isPrivate: true);
        w.W3 = await AddWorkspaceAsync("O-1 W3", [w.WsAdmin.UserId], [w.Member.UserId]);
        w.W4 = await AddWorkspaceAsync("O-1 W4", [w.WsAdmin.UserId], [w.Member.UserId]);

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await db.Workspaces.FindAsync(w.W3))!.IsActive = false;
        foreach (var (ws, user) in new[] { (w.W1, w.WsAdmin), (w.W1, w.LeadPm), (w.W2, w.PrivMember), (w.W3, w.WsAdmin) })
            db.WorkspaceProjectManagers.Add(new WorkspaceProjectManager { WorkspaceId = ws, UserId = user.UserId, UserName = user.UserId });

        var p1 = NewProject(w.W1, $"O-1 P1 {n}", w.LeadPm.UserId);
        var p1Closed = NewProject(w.W1, $"O-1 P1 closed {n}", w.LeadPm.UserId);
        p1Closed.Status = ProjectStatus.Completed;
        var p3 = NewProject(w.W3, $"O-1 P3 {n}", w.WsAdmin.UserId);
        var pp = NewProject(w.W2, $"O-1 PP secret {n}", w.PrivMember.UserId);
        pp.People.Add(Member(pp.Id, w.ProjectOnly.UserId, ProjectMemberRole.ProjectManager));
        db.Projects.AddRange(p1, p1Closed, p3, pp);
        (w.P1, w.P1Closed, w.P3, w.PP) = (p1.Id, p1Closed.Id, p3.Id, pp.Id);

        var m1 = NewMilestone(p1.Id, "M1");
        m1.PlannedStartDate = Start.AddDays(7);
        var general = NewMilestone(p1.Id, "General");
        general.IsGeneral = true;
        general.Phase = null;
        general.PlannedStartDate = Start.AddDays(14);
        var deleted = NewMilestone(p1.Id, "Deleted");
        deleted.IsDeleted = true;
        db.Milestones.AddRange(m1, general, deleted);
        (w.M1, w.MGeneral, w.MDeleted) = (m1.Id, general.Id, deleted.Id);

        var itemW1 = NewItem(w.W1, null, null, $"O-1 public item {n}", w.Member.UserId);
        var itemPrivate = NewItem(w.W2, pp.Id, null, $"O-1 private item {n}", w.PrivMember.UserId);
        var itemDeleted = NewItem(w.W1, null, null, $"O-1 deleted item {n}", w.Member.UserId);
        itemDeleted.IsDeleted = true;
        db.ActionItems.AddRange(itemW1, itemPrivate, itemDeleted);
        (w.ItemW1, w.ItemPrivate, w.ItemDeleted) = (itemW1.Id, itemPrivate.Id, itemDeleted.Id);

        await db.SaveChangesAsync();
        return w;
    }

    // ── Reads ────────────────────────────────────────────────────────────────

    private async Task<List<WorkspaceTargetDto>> WorkspaceTargetsAsync(Session s, string kind)
    {
        var response = await SendAsync(HttpMethod.Get, $"/api/outlook-addin/targets/workspaces?for={kind}", s);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        return await ReadAsync<List<WorkspaceTargetDto>>(response);
    }

    private async Task<List<ProjectTargetDto>> ProjectTargetsAsync(Session s, string? search = null)
    {
        var all = new List<ProjectTargetDto>();
        for (var page = 1; ; page++)
        {
            var response = await SendAsync(HttpMethod.Get,
                $"/api/outlook-addin/targets/projects?page={page}&pageSize={CreateTargetsService.MaxPageSize}"
                + (search is null ? "" : "&search=" + Uri.EscapeDataString(search)), s);
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            var body = await ReadAsync<ProjectTargetPageDto>(response);
            all.AddRange(body.Items);
            if (body.Items.Count == 0 || all.Count >= body.TotalCount) return all;
        }
    }

    // ── Creates ──────────────────────────────────────────────────────────────

    private Task<HttpResponseMessage> CreateStandaloneAsync(Session s, Guid ws) =>
        SendAsync(HttpMethod.Post, "/api/action-items", s, new
        {
            title = "O-1 standalone", description = "", workspaceId = ws, assigneeIds = new[] { s.UserId },
            priority = "medium", dueDate = End,
        });

    private Task<HttpResponseMessage> CreateProjectItemAsync(Session s, Guid ws, Guid project) =>
        SendAsync(HttpMethod.Post, "/api/action-items", s, new
        {
            title = "O-1 project item", description = "", workspaceId = ws, projectId = project,
            assigneeIds = new[] { s.UserId }, priority = "medium", dueDate = End,
        });

    private Task<HttpResponseMessage> CreateProjectAsync(Session s, Guid ws, string lead) =>
        SendAsync(HttpMethod.Post, "/api/projects", s, new
        {
            name = "O-1 project by " + s.UserId, workspaceId = ws, projectType = "operational", priority = "medium",
            projectManagerUserId = lead, sponsorUserIds = new[] { s.UserId }, plannedStartDate = Start, plannedEndDate = End,
        });

    // ── Permission ───────────────────────────────────────────────────────────

    private List<(HttpMethod Method, string Route)> AddinRoutes()
    {
        var provider = Factory.Services.GetRequiredService<IActionDescriptorCollectionProvider>();
        return provider.ActionDescriptors.Items.OfType<ControllerActionDescriptor>()
            .Where(d => d.ControllerTypeInfo.AsType() == typeof(OutlookAddinController))
            .Select(d => (
                new HttpMethod(d.ActionConstraints!.OfType<Microsoft.AspNetCore.Mvc.ActionConstraints.HttpMethodActionConstraint>()
                    .Single().HttpMethods.Single()),
                "/" + d.AttributeRouteInfo!.Template!.Replace("{projectId:guid}", Guid.NewGuid().ToString())
                + "?for=actionItem&internetMessageId=x&workspaceId=" + Guid.NewGuid()))
            .ToList();
    }

    /// <summary>
    /// A GET as it is; a POST with the content type it consumes — O-2's convert routes an empty multipart
    /// form, O-6's links and O-6-02's assignees a JSON body.
    /// </summary>
    private async Task<HttpStatusCode> RouteStatusAsync(HttpMethod method, string route, Session? as_)
    {
        var request = new HttpRequestMessage(method, route);
        if (method == HttpMethod.Post)
            request.Content = route.Contains("/links")
                ? JsonContent.Create(new { internetMessageId = "x" })
                : route.Contains("/targets/assignees")
                    ? JsonContent.Create(new { workspaceId = Guid.NewGuid(), emails = new[] { "x@y.test" } })
                    : new MultipartFormDataContent();
        if (as_ is not null)
            request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", as_.Token);
        return (await Client.SendAsync(request)).StatusCode;
    }

    [Fact]
    public async Task Every_route_needs_a_signed_in_user_with_OutlookAddin_Use()
    {
        var routes = AddinRoutes();
        routes.Should().HaveCount(8,
            "context, three target lists, the milestones of a project target, the links and O-2's two convert routes");
        routes.Count(r => r.Method == HttpMethod.Post).Should().Be(4,
            "the two convert routes, since O-6 the links and since O-6-02 the assignees");

        var n = Guid.NewGuid().ToString("N")[..8];
        var viewer = await SignInAsync($"o1.viewer.{n}", AppRoles.Viewer);
        var revoked = await SignInAsync($"o1.revoked.{n}", AppRoles.TeamMember);
        var ws = await AddWorkspaceAsync("O-1 revoked", [], [revoked.UserId]);

        Guid overrideId;
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var row = new UserPermissionOverride
            {
                Id = Guid.NewGuid(), UserId = revoked.UserId, UserDisplayName = revoked.UserId,
                AreaId = PermissionCatalogSeeder.AreaOutlookAddin, AreaName = "OutlookAddin",
                ActionId = PermissionCatalogSeeder.ActionUse, ActionName = "Use", IsGranted = false, IsActive = true,
                CreatedBy = "integration-test",
            };
            db.UserPermissionOverrides.Add(row);
            await db.SaveChangesAsync();
            overrideId = row.Id;
        }

        foreach (var (method, route) in routes)
        {
            (await RouteStatusAsync(method, route, null)).Should().Be(HttpStatusCode.Unauthorized, route);
            (await RouteStatusAsync(method, route, viewer)).Should().Be(HttpStatusCode.Forbidden, route);
            (await RouteStatusAsync(method, route, revoked)).Should().Be(HttpStatusCode.Forbidden, route);
        }
        // Only Use is missing: the same person still creates through the web route.
        (await CreateStandaloneAsync(revoked, ws)).StatusCode.Should().Be(HttpStatusCode.Created);

        // Use given back: the add-in answers (read from the database on every request).
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.UserPermissionOverrides.Remove((await db.UserPermissionOverrides.FindAsync(overrideId))!);
            await db.SaveChangesAsync();
        }
        (await StatusAsync(HttpMethod.Get, "/api/outlook-addin/context", revoked)).Should().Be(HttpStatusCode.OK);
        (await WorkspaceTargetsAsync(revoked, "actionItem")).Select(t => t.WorkspaceId).Should().Equal(ws);
    }

    // ── Targets ↔ creates ────────────────────────────────────────────────────

    [Fact]
    public async Task Every_listed_target_accepts_the_create_and_every_unlisted_one_refuses_it()
    {
        var w = await BuildAsync();

        // 1. Every list first (the creates below add projects and items).
        var itemWs = new Dictionary<string, HashSet<Guid>>();
        var projectWs = new Dictionary<string, List<WorkspaceTargetDto>>();
        var projects = new Dictionary<string, List<ProjectTargetDto>>();
        foreach (var (name, s) in w.Callers())
        {
            itemWs[name] = (await WorkspaceTargetsAsync(s, "actionItem")).Select(t => t.WorkspaceId).Where(w.Workspaces.Contains).ToHashSet();
            projectWs[name] = (await WorkspaceTargetsAsync(s, "project")).Where(t => w.Workspaces.Contains(t.WorkspaceId)).ToList();
            projects[name] = (await ProjectTargetsAsync(s, w.N)).Where(t => w.Projects.Contains(t.ProjectId)).ToList();
        }

        string Names(IEnumerable<Guid> ids) => string.Join(",", ids.Select(w.Name).OrderBy(x => x));

        // 2. The lists are what the rules say (so the create checks below are not vacuous).
        var expectedItemWs = new Dictionary<string, Guid[]>
        {
            ["admin"] = [w.W1, w.W4], ["wsAdmin"] = [w.W1, w.W4], ["member"] = [w.W1, w.W4], ["leadPm"] = [],
            ["projectOnly"] = [], ["privMember"] = [w.W2], ["outsider"] = [],
        };
        var expectedProjectWs = new Dictionary<string, Guid[]>
        {
            // W4 has no Project Managers list; W3 is inactive; the member has no Projects.Create.
            ["admin"] = [w.W1], ["wsAdmin"] = [w.W1], ["member"] = [], ["leadPm"] = [w.W1],
            ["projectOnly"] = [], ["privMember"] = [w.W2], ["outsider"] = [],
        };
        var expectedProjects = new Dictionary<string, Guid[]>
        {
            // P1Closed is Completed; P3's workspace is inactive; PP is private.
            ["admin"] = [w.P1], ["wsAdmin"] = [w.P1], ["member"] = [], ["leadPm"] = [w.P1],
            ["projectOnly"] = [w.PP], ["privMember"] = [w.PP], ["outsider"] = [],
        };
        foreach (var (name, _) in w.Callers())
        {
            Names(itemWs[name]).Should().Be(Names(expectedItemWs[name]), $"{name}: action-item workspaces");
            Names(projectWs[name].Select(t => t.WorkspaceId)).Should().Be(Names(expectedProjectWs[name]), $"{name}: project workspaces");
            Names(projects[name].Select(t => t.ProjectId)).Should().Be(Names(expectedProjects[name]), $"{name}: project targets");
        }
        projectWs["leadPm"].Single().IsOnProjectManagersList.Should().BeTrue();
        projectWs["admin"].Single().IsOnProjectManagersList.Should().BeFalse();
        projectWs["admin"].Single().CanCreateStrategicProject.Should().BeFalse("W1 has no linked strategic plan");
        projects["projectOnly"].Single().CanOpenWorkspace.Should().BeFalse("reached only through the project role");
        projects["privMember"].Single().CanOpenWorkspace.Should().BeTrue();
        projects["admin"].Single().Status.Should().Be(ProjectStatus.Draft);

        // 3. The creates. W3 / P3 (inactive workspace) are never listed; the server's own create
        //    rule does not look at IsActive (pre-existing, reported in O-1's findings) — not run here.
        var leads = new Dictionary<Guid, string> { [w.W1] = w.LeadPm.UserId, [w.W2] = w.PrivMember.UserId, [w.W4] = w.WsAdmin.UserId };
        var runs = 0;
        foreach (var (name, s) in w.Callers())
        {
            foreach (var ws in new[] { w.W1, w.W2, w.W4 })
            {
                var item = await CreateStandaloneAsync(s, ws);
                if (itemWs[name].Contains(ws)) item.StatusCode.Should().Be(HttpStatusCode.Created, $"{name} item in {w.Name(ws)}: {await item.Content.ReadAsStringAsync()}");
                else item.IsSuccessStatusCode.Should().BeFalse($"{name} item in {w.Name(ws)} is not listed");

                var project = await CreateProjectAsync(s, ws, leads[ws]);
                if (projectWs[name].Any(t => t.WorkspaceId == ws)) project.StatusCode.Should().Be(HttpStatusCode.Created, $"{name} project in {w.Name(ws)}: {await project.Content.ReadAsStringAsync()}");
                else project.IsSuccessStatusCode.Should().BeFalse($"{name} project in {w.Name(ws)} is not listed");
                runs += 2;
            }
            foreach (var (pid, ws) in new[] { (w.P1, w.W1), (w.P1Closed, w.W1), (w.PP, w.W2) })
            {
                var item = await CreateProjectItemAsync(s, ws, pid);
                if (projects[name].Any(t => t.ProjectId == pid)) item.StatusCode.Should().Be(HttpStatusCode.Created, $"{name} item in {w.Name(pid)}: {await item.Content.ReadAsStringAsync()}");
                else item.IsSuccessStatusCode.Should().BeFalse($"{name} item in {w.Name(pid)} is not listed");
                runs++;
            }
        }
        runs.Should().Be(7 * 9);
    }

    [Fact]
    public async Task The_context_flags_follow_the_targets_and_the_upload_rules_come_from_DocumentService()
    {
        var w = await BuildAsync();

        async Task<OutlookAddinContextDto> Context(Session s)
        {
            var response = await SendAsync(HttpMethod.Get, "/api/outlook-addin/context", s);
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            return await ReadAsync<OutlookAddinContextDto>(response);
        }

        // Callers whose links are only in this world (the Admin role also sees other tests' workspaces).
        var expected = new Dictionary<string, (bool Item, bool Project, bool AddTo)>
        {
            ["wsAdmin"] = (true, true, true), ["member"] = (true, false, false), ["leadPm"] = (false, true, true),
            ["projectOnly"] = (false, false, true), ["privMember"] = (true, true, true), ["outsider"] = (false, false, false),
        };
        foreach (var (name, s) in w.Callers().Where(c => expected.ContainsKey(c.Name)))
        {
            var c = await Context(s);
            (c.CanCreateActionItem, c.CanCreateProject, c.CanAddToProject).Should().Be(expected[name], name);
            c.CanCreateActionItem.Should().Be((await WorkspaceTargetsAsync(s, "actionItem")).Count > 0, name);
            c.CanCreateProject.Should().Be((await WorkspaceTargetsAsync(s, "project")).Count > 0, name);
            c.CanAddToProject.Should().Be((await ProjectTargetsAsync(s)).Count > 0, name);
            c.User.UserId.Should().Be(s.UserId);
        }

        var ctx = await Context(w.Member);
        ctx.User.Email.Should().Be(Email($"o1.member.{w.N}"));
        ctx.User.Name.Should().Be("Integration " + AppRoles.TeamMember);
        ctx.Documents.MaxFileSizeBytes.Should().Be(DocumentService.MaxFileSizeBytes).And.Be(10 * 1024 * 1024);
        ctx.Documents.AllowedExtensions.Should().Equal(DocumentService.AllowedFileExtensions);
        ctx.Documents.AllowedExtensions.Should().Contain(".pdf").And.NotContain(".txt").And.NotContain(".eml");
        ctx.Documents.AllowedContentTypes.Should().Equal(DocumentService.AllowedFileContentTypes);
        ctx.Documents.ActionItem.AcceptsFiles.Should().BeTrue();
        ctx.Documents.ActionItem.MaxFiles.Should().Be(10);
        ctx.Documents.Project.AcceptsFiles.Should().BeFalse("project files are read-only since 2026-12-08");
        var baseUrl = Factory.Services.GetRequiredService<IOptions<AppSettings>>().Value.FrontendBaseUrl ?? "";
        ctx.WebAppBaseUrl.Should().Be(baseUrl.TrimEnd('/'));
    }

    // ── Milestones ───────────────────────────────────────────────────────────

    [Fact]
    public async Task Milestones_of_a_project_target_put_General_first_and_skip_deleted_ones()
    {
        var w = await BuildAsync();

        var response = await SendAsync(HttpMethod.Get, $"/api/outlook-addin/targets/projects/{w.P1}/milestones", w.LeadPm);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await ReadAsync<ProjectTargetMilestonesDto>(response);
        body.ProjectId.Should().Be(w.P1);
        body.PlannedStartDate.Should().Be(Start);
        body.PlannedEndDate.Should().Be(End);
        body.HasGeneralMilestone.Should().BeTrue();
        body.Milestones.Select(m => m.MilestoneId).Should().Equal(w.MGeneral, w.M1);
        body.Milestones[0].IsGeneral.Should().BeTrue();
        body.Milestones[1].IsGeneral.Should().BeFalse();
        body.Milestones[1].PlannedDueDate.Should().Be(End);

        // Not a target → 404 with one text: hidden (PP for the Admin role), closed, no right, unknown.
        var madeUp = Guid.NewGuid();
        async Task<string> NotFoundText(Session s, Guid id)
        {
            var r = await SendAsync(HttpMethod.Get, $"/api/outlook-addin/targets/projects/{id}/milestones", s);
            r.StatusCode.Should().Be(HttpStatusCode.NotFound, $"{w.Name(id)}");
            return (await MessageAsync(r))!.Replace(id.ToString(), "{id}");
        }
        var unknown = await NotFoundText(w.Admin, madeUp);
        unknown.Should().Be(CreateTargetsService.NotAProjectTarget(Guid.Empty).Replace(Guid.Empty.ToString(), "{id}"));
        (await NotFoundText(w.Admin, w.PP)).Should().Be(unknown);
        (await NotFoundText(w.Outsider, w.PP)).Should().Be(unknown);
        (await NotFoundText(w.LeadPm, w.P1Closed)).Should().Be(unknown);
        (await NotFoundText(w.Member, w.P1)).Should().Be(unknown);
        (await NotFoundText(w.WsAdmin, w.P3)).Should().Be(unknown);

        // The project-only PM reaches PP's milestones.
        (await StatusAsync(HttpMethod.Get, $"/api/outlook-addin/targets/projects/{w.PP}/milestones", w.ProjectOnly)).Should().Be(HttpStatusCode.OK);
    }

    // ── Assignees ────────────────────────────────────────────────────────────

    [Fact]
    public async Task Assignees_are_the_web_forms_pool_and_say_nothing_about_an_address_outside_it()
    {
        var w = await BuildAsync();
        var outsiderEmail = Email($"o1.outsider.{w.N}");
        var madeUpEmail = $"nobody.{w.N}@integration.test";
        var memberEmail = Email($"o1.member.{w.N}");

        // The workspace pool, as GET /api/workspaces/{id}/assignable-users gives it.
        // O-6-02: everything in the body of a POST — the e-mail's addresses never in an address.
        const string route = "/api/outlook-addin/targets/assignees";
        var raw = await SendAsync(HttpMethod.Post, route, w.WsAdmin, new
        {
            workspaceId = w.W1,
            emails = new[] { memberEmail.ToUpperInvariant(), outsiderEmail + "; " + madeUpEmail, memberEmail },
        });
        raw.StatusCode.Should().Be(HttpStatusCode.OK);
        var body = await ReadAsync<AssigneeTargetsDto>(raw);
        var web = await ReadAsync<List<AssignableUserDto>>(await SendAsync(HttpMethod.Get, $"/api/workspaces/{w.W1}/assignable-users", w.WsAdmin));
        body.Pool.Select(u => u.UserId).Should().BeEquivalentTo(web.Select(u => u.UserId));
        body.Pool.Select(u => u.UserId).Should().BeEquivalentTo(new[] { w.WsAdmin.UserId, w.Member.UserId, w.LeadPm.UserId });

        body.Addresses.Select(a => a.Email).Should().Equal(memberEmail.ToUpperInvariant(), outsiderEmail, madeUpEmail);
        body.Addresses[0].Assignable.Should().BeTrue();
        body.Addresses[0].UserId.Should().Be(w.Member.UserId);

        // An existing person outside the pool is answered exactly like a made-up address.
        using (var doc = JsonDocument.Parse(await raw.Content.ReadAsStringAsync()))
        {
            var addresses = doc.RootElement.GetProperty("data").GetProperty("addresses");
            var outsider = addresses[1].GetRawText().Replace(outsiderEmail, "{email}");
            var madeUp = addresses[2].GetRawText().Replace(madeUpEmail, "{email}");
            outsider.Should().Be(madeUp);
            outsider.Should().Be("{\"email\":\"{email}\",\"assignable\":false}");
        }

        // The project pool, as GET /api/projects/{id}/assignable-users gives it — also for the project-only PM.
        foreach (var s in new[] { w.ProjectOnly, w.PrivMember })
        {
            var project = await ReadAsync<AssigneeTargetsDto>(await SendAsync(HttpMethod.Post, route, s,
                new { projectId = w.PP, emails = new[] { Email($"o1.privother.{w.N}") } }));
            var projectWeb = await ReadAsync<List<AssignableUserDto>>(await SendAsync(HttpMethod.Get, $"/api/projects/{w.PP}/assignable-users", s));
            project.Pool.Select(u => u.UserId).Should().BeEquivalentTo(projectWeb.Select(u => u.UserId));
            project.Addresses.Single().Assignable.Should().Be(project.Pool.Any(u => u.UserId == w.PrivOther.UserId));
        }

        // Not a target → 404 with one text: hidden, not allowed, inactive, unknown.
        async Task<string> NotFoundText(Session s, string query, Guid id)
        {
            var body = new Dictionary<string, object> { [query] = id, ["emails"] = new[] { memberEmail } };
            var r = await SendAsync(HttpMethod.Post, route, s, body);
            r.StatusCode.Should().Be(HttpStatusCode.NotFound, $"{query} {w.Name(id)}");
            (await r.Content.ReadAsStringAsync()).Should().NotContain(memberEmail).And.NotContain("O-1");
            return (await MessageAsync(r))!.Replace(id.ToString(), "{id}");
        }
        var unknownWs = await NotFoundText(w.Admin, "workspaceId", Guid.NewGuid());
        (await NotFoundText(w.Admin, "workspaceId", w.W2)).Should().Be(unknownWs, "a hidden private workspace");
        (await NotFoundText(w.Outsider, "workspaceId", w.W1)).Should().Be(unknownWs, "seen but not a member");
        (await NotFoundText(w.WsAdmin, "workspaceId", w.W3)).Should().Be(unknownWs, "inactive");
        var unknownProject = await NotFoundText(w.Admin, "projectId", Guid.NewGuid());
        (await NotFoundText(w.Admin, "projectId", w.PP)).Should().Be(unknownProject);
        (await NotFoundText(w.Member, "projectId", w.P1)).Should().Be(unknownProject);

        // 400s.
        async Task<string?> BadRequest(object? body, string query = "")
        {
            var r = await SendAsync(HttpMethod.Post, route + query, w.WsAdmin, body);
            r.StatusCode.Should().Be(HttpStatusCode.BadRequest, JsonSerializer.Serialize(body) + query);
            return await MessageAsync(r);
        }
        (await BadRequest(null)).Should().Be(CreateTargetsService.OneTargetOnly);
        (await BadRequest(new { emails = new[] { "a@b.c" } })).Should().Be(CreateTargetsService.OneTargetOnly);
        (await BadRequest(new { workspaceId = w.W1, projectId = w.P1 })).Should().Be(CreateTargetsService.OneTargetOnly);
        var many = string.Join(",", Enumerable.Range(0, CreateTargetsService.MaxAddresses + 1).Select(i => $"p{i}@x.test"));
        (await BadRequest(new { workspaceId = w.W1, emails = new[] { many } })).Should().Be(CreateTargetsService.TooManyAddresses);
        var fiftyOneEntries = Enumerable.Range(0, CreateTargetsService.MaxAddresses + 1).Select(i => $"p{i}@x.test").ToArray();
        (await BadRequest(new { workspaceId = w.W1, emails = fiftyOneEntries })).Should().Be(CreateTargetsService.TooManyAddresses);
        var fifty = string.Join(";", Enumerable.Range(0, CreateTargetsService.MaxAddresses).Select(i => $"p{i}@x.test"));
        (await StatusAsync(HttpMethod.Post, route, w.WsAdmin, new { workspaceId = w.W1, emails = new[] { fifty } }))
            .Should().Be(HttpStatusCode.OK);

        // O-6-02: the address is never read — query values find nothing, and GET is gone.
        (await BadRequest(new { }, $"?workspaceId={w.W1}&emails={Uri.EscapeDataString(memberEmail)}"))
            .Should().Be(CreateTargetsService.OneTargetOnly);
        var queryIgnored = await ReadAsync<AssigneeTargetsDto>(await SendAsync(HttpMethod.Post,
            route + "?emails=" + Uri.EscapeDataString(memberEmail), w.WsAdmin, new { workspaceId = w.W1 }));
        queryIgnored.Addresses.Should().BeEmpty();
        (await SendAsync(HttpMethod.Get, $"{route}?workspaceId={w.W1}&emails={Uri.EscapeDataString(memberEmail)}", w.WsAdmin))
            .StatusCode.Should().Be(HttpStatusCode.MethodNotAllowed);
    }

    // ── Links ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Links_show_each_record_only_to_those_who_may_see_it()
    {
        var w = await BuildAsync();
        var messageId = $"<o1-{w.N}@mail.integration.test>";
        var made = Guid.NewGuid();
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var t = DateTime.UtcNow;
            EmailLink Link(string type, Guid id, int minutes) => new()
            {
                Id = Guid.NewGuid(), InternetMessageId = messageId, Subject = "Board pack", SenderEmail = "x@integration.test",
                EntityType = type, EntityId = id, CreatedByUserId = w.Member.UserId, CreatedAt = t.AddMinutes(minutes),
            };
            db.EmailLinks.AddRange(
                Link(EmailLinkEntityTypes.ActionItem, w.ItemW1, 1),
                Link(EmailLinkEntityTypes.ActionItem, w.ItemW1, 0),          // a second link to the same record
                Link(EmailLinkEntityTypes.ActionItem, w.ItemPrivate, 2),
                Link(EmailLinkEntityTypes.Project, w.PP, 3),
                Link(EmailLinkEntityTypes.Project, w.P1, 4),
                Link(EmailLinkEntityTypes.ActionItem, w.ItemDeleted, 5),
                Link(EmailLinkEntityTypes.ActionItem, made, 6));
            // Another e-mail's link is never returned.
            var other = Link(EmailLinkEntityTypes.ActionItem, w.ItemW1, 7);
            other.InternetMessageId = messageId + "x";
            db.EmailLinks.Add(other);
            await db.SaveChangesAsync();
        }

        // O-6 (owner decision 1): the message id travels in the body of a POST, never in the address.
        async Task<string> RawLinks(Session s, string id)
        {
            var r = await SendAsync(HttpMethod.Post, "/api/outlook-addin/links", s, new { internetMessageId = id });
            r.StatusCode.Should().Be(HttpStatusCode.OK);
            return await r.Content.ReadAsStringAsync();
        }
        async Task<List<EmailLinkRecordDto>> Links(Session s)
        {
            var r = await SendAsync(HttpMethod.Post, "/api/outlook-addin/links", s, new { internetMessageId = messageId });
            r.StatusCode.Should().Be(HttpStatusCode.OK);
            return await ReadAsync<List<EmailLinkRecordDto>>(r);
        }

        // Members of the private workspace (and the project-only PM of PP) see its records.
        (await Links(w.PrivMember)).Select(l => l.EntityId).Should().Equal(w.P1, w.PP, w.ItemPrivate, w.ItemW1);
        (await Links(w.ProjectOnly)).Select(l => l.EntityId).Should().Equal(w.P1, w.PP, w.ItemPrivate, w.ItemW1);
        // Everyone else: the public records only — the Admin role included; nothing deleted or made up.
        foreach (var s in new[] { w.Admin, w.WsAdmin, w.Member, w.Outsider })
        {
            var links = await Links(s);
            links.Select(l => l.EntityId).Should().Equal(w.P1, w.ItemW1);
            var json = await RawLinks(s, messageId);
            json.Should().NotContain("secret").And.NotContain("private item").And.NotContain(w.PP.ToString())
                .And.NotContain(w.ItemPrivate.ToString()).And.NotContain(w.ItemDeleted.ToString()).And.NotContain(made.ToString());
        }

        var all = await Links(w.PrivMember);
        var item = all.Single(l => l.EntityId == w.ItemW1);
        item.EntityType.Should().Be("ActionItem");
        item.Title.Should().Be($"O-1 public item {w.N}");
        item.Status.Should().Be("toDo");
        item.StatusLabel.Should().Be("To Do");
        item.Code.Should().StartWith("ACT-P2-");
        var baseUrl = (Factory.Services.GetRequiredService<IOptions<AppSettings>>().Value.FrontendBaseUrl ?? "").TrimEnd('/');
        item.Url.Should().Be($"{baseUrl}/actions/{w.ItemW1}/view");
        var project = all.Single(l => l.EntityId == w.P1);
        project.EntityType.Should().Be("Project");
        project.Status.Should().Be("draft");
        project.Url.Should().Be($"{baseUrl}/projects/{w.P1}");

        // Another e-mail → nothing of this one; an unknown e-mail → [].
        (await Links(w.Member)).Should().NotContain(l => l.LinkedAt > DateTime.UtcNow.AddMinutes(6.5));
        (await RawLinks(w.Member, $"<unknown-{w.N}@x>")).Should().Contain("\"data\":[]");

        // Without ActionItems.View / Projects.View the records are not listed (the Viewer role has neither, so its
        // Use is given by an override here).
        var n = Guid.NewGuid().ToString("N")[..8];
        var reader = await SignInAsync($"o1.reader.{n}", AppRoles.Viewer);
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.UserPermissionOverrides.Add(new UserPermissionOverride
            {
                Id = Guid.NewGuid(), UserId = reader.UserId, UserDisplayName = reader.UserId,
                AreaId = PermissionCatalogSeeder.AreaOutlookAddin, AreaName = "OutlookAddin",
                ActionId = PermissionCatalogSeeder.ActionUse, ActionName = "Use", IsGranted = true, IsActive = true,
                CreatedBy = "integration-test",
            });
            await db.SaveChangesAsync();
        }
        (await Links(reader)).Should().BeEmpty();
        var readerContext = await ReadAsync<OutlookAddinContextDto>(await SendAsync(HttpMethod.Get, "/api/outlook-addin/context", reader));
        (readerContext.CanCreateActionItem, readerContext.CanCreateProject, readerContext.CanAddToProject).Should().Be((false, false, false));

        // 400s.
        async Task<string?> BadRequest(object? body, string query = "")
        {
            var r = await SendAsync(HttpMethod.Post, "/api/outlook-addin/links" + query, w.Member, body);
            r.StatusCode.Should().Be(HttpStatusCode.BadRequest, JsonSerializer.Serialize(body) + query);
            return await MessageAsync(r);
        }
        (await BadRequest(null)).Should().Be(OutlookAddinService.MessageIdRequired);
        (await BadRequest(new { })).Should().Be(OutlookAddinService.MessageIdRequired);
        (await BadRequest(new { internetMessageId = " " })).Should().Be(OutlookAddinService.MessageIdRequired);
        (await BadRequest(new { internetMessageId = new string('a', EmailLinkEntityTypes.InternetMessageIdMaxLength + 1) }))
            .Should().Be(OutlookAddinService.MessageIdTooLong);

        // O-6: the address is never read for the message id — a query value finds nothing, and GET is gone.
        (await BadRequest(new { }, "?internetMessageId=" + Uri.EscapeDataString(messageId))).Should().Be(OutlookAddinService.MessageIdRequired);
        (await SendAsync(HttpMethod.Get, "/api/outlook-addin/links?internetMessageId=" + Uri.EscapeDataString(messageId), w.PrivMember))
            .StatusCode.Should().Be(HttpStatusCode.MethodNotAllowed);
    }

    // ── Other 400s and paging ────────────────────────────────────────────────

    [Fact]
    public async Task Unknown_kinds_long_searches_and_paging_are_answered()
    {
        var w = await BuildAsync();

        foreach (var kind in new[] { "", "task", "projects" })
        {
            var r = await SendAsync(HttpMethod.Get, "/api/outlook-addin/targets/workspaces?for=" + kind, w.Member);
            r.StatusCode.Should().Be(HttpStatusCode.BadRequest, kind);
            (await MessageAsync(r)).Should().Be(OutlookAddinController.ForMustBeKnown);
        }
        (await StatusAsync(HttpMethod.Get, "/api/outlook-addin/targets/workspaces", w.Member)).Should().Be(HttpStatusCode.BadRequest);
        (await WorkspaceTargetsAsync(w.Member, "ACTIONITEM")).Select(t => t.WorkspaceId).Should().Contain(w.W1);

        var longSearch = await SendAsync(HttpMethod.Get,
            "/api/outlook-addin/targets/projects?search=" + new string('a', CreateTargetsService.MaxSearchLength + 1), w.LeadPm);
        longSearch.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MessageAsync(longSearch)).Should().Be(CreateTargetsService.SearchTooLong);

        // Search by code or name, any case; paging keeps the total.
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            for (var i = 0; i < 3; i++)
                db.Projects.Add(NewProject(w.W1, $"O-1 extra {i} {w.N}", w.LeadPm.UserId));
            await db.SaveChangesAsync();
        }
        var byName = await ProjectTargetsAsync(w.LeadPm, $"o-1 EXTRA");
        byName.Where(p => p.Name.EndsWith(w.N)).Should().HaveCount(3);
        string code;
        using (var scope = Factory.Services.CreateScope())
            code = scope.ServiceProvider.GetRequiredService<AppDbContext>().Projects.Single(p => p.Id == w.P1).ProjectCode;
        (await ProjectTargetsAsync(w.LeadPm, code.ToLowerInvariant())).Select(p => p.ProjectId).Should().Equal(w.P1);

        var page1 = await ReadAsync<ProjectTargetPageDto>(await SendAsync(HttpMethod.Get, $"/api/outlook-addin/targets/projects?search={w.N}&pageSize=2", w.LeadPm));
        var page2 = await ReadAsync<ProjectTargetPageDto>(await SendAsync(HttpMethod.Get, $"/api/outlook-addin/targets/projects?search={w.N}&pageSize=2&page=2", w.LeadPm));
        page1.TotalCount.Should().Be(4, "P1 and the three extras");
        page1.Items.Should().HaveCount(2);
        page2.Items.Should().HaveCount(2);
        page1.Items.Concat(page2.Items).Select(p => p.ProjectId).Should().OnlyHaveUniqueItems();
        page1.Items.Concat(page2.Items).Select(p => p.Name).Should().BeInAscendingOrder(StringComparer.OrdinalIgnoreCase);
        var capped = await ReadAsync<ProjectTargetPageDto>(await SendAsync(HttpMethod.Get, "/api/outlook-addin/targets/projects?pageSize=500", w.LeadPm));
        capped.PageSize.Should().Be(CreateTargetsService.MaxPageSize);
    }
}
