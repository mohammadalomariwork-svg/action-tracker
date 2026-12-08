using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using ActionTracker.Application.Features.ProjectDecisions;
using ActionTracker.Application.Features.ProjectPeople;
using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using ActionTracker.Infrastructure.Services;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// WO-2026-12 F-3 over HTTP, in a private workspace with project-role people (P-2 world: the lead
/// and the additional PM reach the project only through it; sponsor, viewer and team member hold
/// the Team Member role — Projects.View, no Projects.Edit). The four acceptance points: someone who
/// does not see the project cannot be chosen as owner; a team member cannot raise; a sponsor can
/// decide; the stats equal the list's rows. Also the owner's changes (working-day needed-by, the
/// open-project rule, the withdraw note), 401 / 403 / 404 on every route — a hidden project is 404
/// everywhere and in "mine" —, the notifications and e-mails, and Swagger.
/// </summary>
public class ProjectDecisionsIntegrationTests
    : ProjectPeopleIntegrationTestBase, IClassFixture<ActionTrackerWebApplicationFactory>
{
    public ProjectDecisionsIntegrationTests(ActionTrackerWebApplicationFactory factory) : base(factory) { }

    private static string Url(Guid projectId, string rest = "") => $"/api/projects/{projectId}/decisions{rest}";

    private static object Body(string owner, DateTime? neededBy = null, string title = "Choose the vendor", Guid? milestoneId = null) => new
    {
        title, description = "Two offers on the table", impactIfLate = "Go-live slips", neededByDate = neededBy,
        milestoneId, decisionOwnerUserId = owner,
    };

    private static async Task<JsonNode> DataAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        response.IsSuccessStatusCode.Should().BeTrue(text);
        return JsonNode.Parse(text)!["data"]!;
    }

    private async Task<Guid> RaiseAsync(World w, Session as_, string owner, DateTime? neededBy = null)
    {
        var response = await SendAsync(HttpMethod.Post, Url(w.ProjectId), as_, Body(owner, neededBy));
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        return (await DataAsync(response))["id"]!.GetValue<Guid>();
    }

    private async Task<T> InDbAsync<T>(Func<AppDbContext, Task<T>> read)
    {
        using var scope = Factory.Services.CreateScope();
        return await read(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    private async Task SetProjectStatusAsync(Guid projectId, ProjectStatus status)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        (await db.Projects.IgnoreQueryFilters().FirstAsync(x => x.Id == projectId)).Status = status;
        await db.SaveChangesAsync();
    }

    private Task<List<string>> NotifiedAsync(Guid projectId, string actionType) =>
        InDbAsync(db => db.AppNotifications.IgnoreQueryFilters().AsNoTracking()
            .Where(n => n.RelatedEntityId == projectId && n.ActionType == actionType)
            .Select(n => n.UserId).ToListAsync());

    private async Task<List<string>> WaitForNotifiedAsync(Guid projectId, string actionType, int count)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (true)
        {
            var found = await NotifiedAsync(projectId, actionType);
            if (found.Count >= count || DateTime.UtcNow >= deadline) return found;
            await Task.Delay(50);
        }
    }

    private Task<string> EmailOfAsync(Session s) =>
        InDbAsync(db => db.Users.AsNoTracking().Where(u => u.Id == s.UserId).Select(u => u.Email!).FirstAsync());

    // ── Files (2026-12-08) ────────────────────────────────────────────────────

    private async Task<HttpResponseMessage> UploadAsync(Session as_, string type, Guid id)
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent(type), "entityType" },
            { new StringContent(id.ToString()), "entityId" },
            { new StringContent("Evidence"), "name" },
        };
        var file = new ByteArrayContent(System.Text.Encoding.ASCII.GetBytes("%PDF-1.4 files"));
        file.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/pdf");
        form.Add(file, "file", "evidence.pdf");
        var request = new HttpRequestMessage(HttpMethod.Post, "/api/documents") { Content = form };
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", as_.Token);
        return await Client.SendAsync(request);
    }

    private static string Files(string type, Guid id) => $"/api/documents?entityType={type}&entityId={id}";

    // ── Acceptance 1: the decision owner must already see the project ─────────

    [Fact]
    public async Task Someone_who_does_not_see_the_project_cannot_be_chosen_as_decision_owner()
    {
        var w = await BuildWorldAsync();

        // The lead reaches the private project only as its lead: the project's own people (P-2, D4).
        var forLead = (await DataAsync(await SendAsync(HttpMethod.Get, Url(w.ProjectId, "/owner-candidates"), w.Lead))).AsArray()
            .Select(c => c!["userId"]!.GetValue<string>()).ToList();
        forLead.Should().BeEquivalentTo(new[] { w.Lead.UserId, w.AdditionalPm.UserId, w.Sponsor.UserId, w.Viewer.UserId, w.Team.UserId });
        // The workspace's admin sees the project at workspace level: its people too.
        var forAdmin = (await DataAsync(await SendAsync(HttpMethod.Get, Url(w.ProjectId, "/owner-candidates"), w.WsAdmin))).AsArray()
            .Select(c => c!["userId"]!.GetValue<string>()).ToList();
        forAdmin.Should().BeEquivalentTo(forLead.Append(w.WsAdmin.UserId));

        var outsider = await SendAsync(HttpMethod.Post, Url(w.ProjectId), w.Lead, Body(w.Outsider.UserId));
        outsider.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MessageAsync(outsider)).Should().Be(ProjectDecisionRules.OwnerMustBeProjectPerson);
        var wsAdminByLead = await SendAsync(HttpMethod.Post, Url(w.ProjectId), w.Lead, Body(w.WsAdmin.UserId));
        wsAdminByLead.StatusCode.Should().Be(HttpStatusCode.BadRequest, "the lead may not use the workspace's people (D4)");
        var outsiderByAdmin = await SendAsync(HttpMethod.Post, Url(w.ProjectId), w.WsAdmin, Body(w.Outsider.UserId));
        outsiderByAdmin.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MessageAsync(outsiderByAdmin)).Should().Be(ProjectDecisionRules.OwnerMustSeeProject);
        (await InDbAsync(db => db.ProjectDecisions.IgnoreQueryFilters().CountAsync(d => d.ProjectId == w.ProjectId))).Should().Be(0);

        var created = await DataAsync(await SendAsync(HttpMethod.Post, Url(w.ProjectId), w.Lead, Body(w.Viewer.UserId)));
        created["decisionCode"]!.GetValue<string>().Should().Be("DEC-001");
        created["status"]!.GetValue<string>().Should().Be("pending");
        created["decisionOwnerUserId"]!.GetValue<string>().Should().Be(w.Viewer.UserId);
        created["canManage"]!.GetValue<bool>().Should().BeTrue();
        created["canDecide"]!.GetValue<bool>().Should().BeFalse("the lead is neither owner nor sponsor nor Admin");
        created["decidedAt"].Should().BeNull("null properties are left out");
    }

    // ── Acceptance 2: a team member cannot raise ──────────────────────────────

    [Fact]
    public async Task A_team_member_cannot_raise()
    {
        var w = await BuildWorldAsync();
        (await StatusAsync(HttpMethod.Post, Url(w.ProjectId), w.Team, Body(w.Viewer.UserId))).Should().Be(HttpStatusCode.Forbidden);
        (await DataAsync(await SendAsync(HttpMethod.Get, Url(w.ProjectId), w.Team)))["canRaise"]!.GetValue<bool>().Should().BeFalse();

        // With Projects.Edit (a Project Manager role) the guard still refuses a team member, with the reason.
        await AddRoleAsync(w.Team, AppRoles.ProjectManager);
        var refused = await SendAsync(HttpMethod.Post, Url(w.ProjectId), w.Team, Body(w.Viewer.UserId));
        refused.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await MessageAsync(refused)).Should().NotBeNullOrWhiteSpace();
        (await InDbAsync(db => db.ProjectDecisions.IgnoreQueryFilters().CountAsync(d => d.ProjectId == w.ProjectId))).Should().Be(0);

        (await DataAsync(await SendAsync(HttpMethod.Get, Url(w.ProjectId), w.Lead)))["canRaise"]!.GetValue<bool>().Should().BeTrue();
    }

    // ── Acceptance 3: a sponsor can decide ────────────────────────────────────

    [Fact]
    public async Task A_sponsor_can_decide_and_the_raiser_and_the_managers_are_told()
    {
        var w = await BuildWorldAsync();
        var id = await RaiseAsync(w, w.Lead, w.Viewer.UserId);
        (await WaitForNotifiedAsync(w.ProjectId, "DecisionRaised", 1)).Should().Equal(w.Viewer.UserId);

        var notDecider = await SendAsync(HttpMethod.Post, Url(w.ProjectId, $"/{id}/decide"), w.Team, new { decisionText = "No" });
        notDecider.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await MessageAsync(notDecider)).Should().Be(ProjectAccessDeniedException.DecidersOnly);
        (await StatusAsync(HttpMethod.Post, Url(w.ProjectId, $"/{id}/decide"), w.Lead, new { decisionText = "No" }))
            .Should().Be(HttpStatusCode.Forbidden, "managing the project is not deciding");
        (await StatusAsync(HttpMethod.Post, Url(w.ProjectId, $"/{id}/decide"), w.Sponsor, new { decisionText = "  " }))
            .Should().Be(HttpStatusCode.BadRequest);

        var asSponsor = await DataAsync(await SendAsync(HttpMethod.Get, Url(w.ProjectId, $"/{id}"), w.Sponsor));
        asSponsor["canDecide"]!.GetValue<bool>().Should().BeTrue();
        asSponsor["canManage"]!.GetValue<bool>().Should().BeFalse();
        var decided = await DataAsync(await SendAsync(HttpMethod.Post, Url(w.ProjectId, $"/{id}/decide"), w.Sponsor,
            new { decisionText = "Vendor A, signed by the sponsor." }));
        decided["status"]!.GetValue<string>().Should().Be("decided");
        decided["decidedByUserId"]!.GetValue<string>().Should().Be(w.Sponsor.UserId);
        decided["decisionText"]!.GetValue<string>().Should().Be("Vendor A, signed by the sponsor.");

        (await WaitForNotifiedAsync(w.ProjectId, "DecisionDecided", 2))
            .Should().BeEquivalentTo(new[] { w.Lead.UserId, w.AdditionalPm.UserId }, "the raiser (the lead) and the managers, never the decider");
        var mails = await Factory.Emails.WaitForAsync(e => e.RelatedEntityId == w.ProjectId && e.TemplateKey == "Project.DecisionDecided", 2);
        mails.SelectMany(m => m.Recipients).Should().BeEquivalentTo(new[] { await EmailOfAsync(w.Lead), await EmailOfAsync(w.AdditionalPm) });
        mails.Should().OnlyContain(m => m.TriggeredByUserId == w.Sponsor.UserId && m.Placeholders["DecisionText"] == "Vendor A, signed by the sponsor.");

        // Decided is read-only for everyone, Admin included (409).
        await AddRoleAsync(w.Lead, AppRoles.Admin);
        foreach (var (method, rest, body) in new (HttpMethod, string, object?)[]
                 {
                     (HttpMethod.Put, $"/{id}", Body(w.Viewer.UserId)), (HttpMethod.Post, $"/{id}/withdraw", null),
                     (HttpMethod.Post, $"/{id}/decide", new { decisionText = "Again" }), (HttpMethod.Delete, $"/{id}", null),
                 })
        {
            var r = await SendAsync(method, Url(w.ProjectId, rest), w.Lead, body);
            r.StatusCode.Should().Be(HttpStatusCode.Conflict, rest);
            (await MessageAsync(r)).Should().Be(ProjectDecisionLockedException.DecidedMessage);
        }
    }

    // ── Acceptance 4: the stats equal the list's rows ─────────────────────────

    [Fact]
    public async Task The_stats_equal_the_lists_rows_for_the_same_caller()
    {
        var w = await BuildWorldAsync();
        var a = await RaiseAsync(w, w.Lead, w.Viewer.UserId, neededBy: Start);
        await RaiseAsync(w, w.AdditionalPm, w.Sponsor.UserId);
        var c = await RaiseAsync(w, w.WsAdmin, w.Team.UserId);
        var d = await RaiseAsync(w, w.Lead, w.Viewer.UserId);
        (await SendAsync(HttpMethod.Post, Url(w.ProjectId, $"/{a}/decide"), w.Viewer, new { decisionText = "Yes" })).EnsureSuccessStatusCode();
        (await SendAsync(HttpMethod.Post, Url(w.ProjectId, $"/{c}/withdraw"), w.Lead)).EnsureSuccessStatusCode();
        (await SendAsync(HttpMethod.Delete, Url(w.ProjectId, $"/{d}"), w.Lead)).StatusCode.Should().Be(HttpStatusCode.NoContent);

        foreach (var who in new[] { w.Lead, w.WsAdmin, w.Sponsor, w.Viewer, w.Team })
        {
            var stats = await DataAsync(await SendAsync(HttpMethod.Get, Url(w.ProjectId, "/stats"), who));
            var items = (await DataAsync(await SendAsync(HttpMethod.Get, Url(w.ProjectId), who)))["items"]!.AsArray();
            stats["total"]!.GetValue<int>().Should().Be(items.Count);
            stats["pending"]!.GetValue<int>().Should().Be(items.Count(i => i!["status"]!.GetValue<string>() == "pending"));
            stats["decided"]!.GetValue<int>().Should().Be(items.Count(i => i!["status"]!.GetValue<string>() == "decided"));
            stats["withdrawn"]!.GetValue<int>().Should().Be(items.Count(i => i!["status"]!.GetValue<string>() == "withdrawn"));
            stats["oldPending"]!.GetValue<int>().Should().Be(items.Count(i => i!["isOld"]!.GetValue<bool>()));
            stats["overduePending"]!.GetValue<int>().Should().Be(items.Count(i => i!["isOverdue"]!.GetValue<bool>()));
            (stats["total"]!.GetValue<int>(), stats["pending"]!.GetValue<int>()).Should().Be((3, 1));

            var pendingOnly = (await DataAsync(await SendAsync(HttpMethod.Get, Url(w.ProjectId, "?status=pending"), who)))["items"]!.AsArray();
            pendingOnly.Count.Should().Be(stats["pending"]!.GetValue<int>());
        }
        (await StatusAsync(HttpMethod.Get, Url(w.ProjectId, "?status=open"), w.Lead)).Should().Be(HttpStatusCode.BadRequest);
        (await StatusAsync(HttpMethod.Get, Url(w.ProjectId, "?deleted=true"), w.Viewer)).Should().Be(HttpStatusCode.Forbidden);
        (await DataAsync(await SendAsync(HttpMethod.Get, Url(w.ProjectId, "?deleted=true"), w.Lead)))["items"]!.AsArray()
            .Should().ContainSingle(i => i!["id"]!.GetValue<Guid>() == d && i["canRestore"]!.GetValue<bool>());
    }

    // ── A hidden project: 404 on every route, nothing in "mine" ───────────────

    [Fact]
    public async Task A_private_project_is_404_on_every_route_for_those_outside_it()
    {
        var w = await BuildWorldAsync();
        var id = await RaiseAsync(w, w.Lead, w.Viewer.UserId);
        var admin = await SignInAsync($"f3.admin.{Guid.NewGuid():N}"[..20], AppRoles.Admin);

        foreach (var who in new[] { w.Outsider, admin })
        {
            foreach (var (method, url, body) in new (HttpMethod, string, object?)[]
                     {
                         (HttpMethod.Get, Url(w.ProjectId), null), (HttpMethod.Get, Url(w.ProjectId, "/stats"), null),
                         (HttpMethod.Get, Url(w.ProjectId, "/owner-candidates"), null), (HttpMethod.Get, Url(w.ProjectId, $"/{id}"), null),
                         (HttpMethod.Post, Url(w.ProjectId), Body(w.Viewer.UserId)), (HttpMethod.Put, Url(w.ProjectId, $"/{id}"), Body(w.Viewer.UserId)),
                         (HttpMethod.Post, Url(w.ProjectId, $"/{id}/withdraw"), null),
                         (HttpMethod.Post, Url(w.ProjectId, $"/{id}/decide"), new { decisionText = "x" }),
                         (HttpMethod.Delete, Url(w.ProjectId, $"/{id}"), null), (HttpMethod.Patch, Url(w.ProjectId, $"/{id}/restore"), null),
                     })
                (await StatusAsync(method, url, who, body)).Should().Be(HttpStatusCode.NotFound, $"{method} {url}");
            (await DataAsync(await SendAsync(HttpMethod.Get, "/api/decisions/mine", who))).AsArray().Should().BeEmpty();
        }

        // The lead does not see the workspace's other project: its decisions are 404 too.
        (await StatusAsync(HttpMethod.Get, Url(w.SiblingId), w.Lead)).Should().Be(HttpStatusCode.NotFound);
        (await StatusAsync(HttpMethod.Get, Url(w.SiblingId, $"/{id}"), w.WsAdmin)).Should().Be(HttpStatusCode.NotFound, "another project's id");

        // The owner finds it in "mine" — until they lose access.
        (await DataAsync(await SendAsync(HttpMethod.Get, "/api/decisions/mine", w.Viewer))).AsArray()
            .Should().ContainSingle(d => d!["id"]!.GetValue<Guid>() == id);
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.ProjectMembers.Remove(await db.ProjectMembers.FirstAsync(m => m.ProjectId == w.ProjectId && m.UserId == w.Viewer.UserId));
            await db.SaveChangesAsync();
        }
        (await DataAsync(await SendAsync(HttpMethod.Get, "/api/decisions/mine", w.Viewer))).AsArray().Should().BeEmpty();
        (await StatusAsync(HttpMethod.Post, Url(w.ProjectId, $"/{id}/decide"), w.Viewer, new { decisionText = "x" })).Should().Be(HttpStatusCode.NotFound);
    }

    // ── Owner's changes: working day, open project, withdraw note ─────────────

    [Fact]
    public async Task Needed_by_must_be_a_working_day_when_set()
    {
        var w = await BuildWorldAsync();
        var saturday = await SendAsync(HttpMethod.Post, Url(w.ProjectId), w.Lead, Body(w.Viewer.UserId, new DateTime(2030, 6, 8)));
        saturday.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MessageAsync(saturday)).Should().StartWith("Needed by 2030-06-08 (Saturday) is not a working day in the workspace calendar \"KU Standard\".");

        var none = await DataAsync(await SendAsync(HttpMethod.Post, Url(w.ProjectId), w.Lead, Body(w.Viewer.UserId)));
        none["neededByDate"].Should().BeNull();
        var monday = await DataAsync(await SendAsync(HttpMethod.Post, Url(w.ProjectId), w.Lead, Body(w.Viewer.UserId, Start)));
        monday["neededByDate"]!.GetValue<string>().Should().StartWith("2030-06-03T00:00:00");
    }

    [Fact]
    public async Task Raise_edit_delete_and_restore_need_an_open_project_decide_and_withdraw_always_work()
    {
        var w = await BuildWorldAsync();
        var toWithdraw = await RaiseAsync(w, w.Lead, w.Viewer.UserId);
        var toDecide = await RaiseAsync(w, w.Lead, w.Viewer.UserId);
        var toKeep = await RaiseAsync(w, w.Lead, w.Viewer.UserId);
        var deleted = await RaiseAsync(w, w.Lead, w.Viewer.UserId);
        (await SendAsync(HttpMethod.Delete, Url(w.ProjectId, $"/{deleted}"), w.Lead)).EnsureSuccessStatusCode();

        await SetProjectStatusAsync(w.ProjectId, ProjectStatus.Completed);
        var reason = ProjectDecisionRules.ClosedReason(ProjectStatus.Completed)!;
        foreach (var (method, url, body) in new (HttpMethod, string, object?)[]
                 {
                     (HttpMethod.Post, Url(w.ProjectId), Body(w.Viewer.UserId)), (HttpMethod.Put, Url(w.ProjectId, $"/{toKeep}"), Body(w.Viewer.UserId)),
                     (HttpMethod.Delete, Url(w.ProjectId, $"/{toKeep}"), null), (HttpMethod.Patch, Url(w.ProjectId, $"/{deleted}/restore"), null),
                 })
        {
            var r = await SendAsync(method, url, w.Lead, body);
            r.StatusCode.Should().Be(HttpStatusCode.Conflict, $"{method} {url}");
            (await MessageAsync(r)).Should().Be(reason);
        }
        var list = await DataAsync(await SendAsync(HttpMethod.Get, Url(w.ProjectId), w.Lead));
        list["canRaise"]!.GetValue<bool>().Should().BeFalse();
        list["closedReason"]!.GetValue<string>().Should().Be(reason);

        (await SendAsync(HttpMethod.Post, Url(w.ProjectId, $"/{toWithdraw}/withdraw"), w.Lead)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await SendAsync(HttpMethod.Post, Url(w.ProjectId, $"/{toDecide}/decide"), w.Sponsor, new { decisionText = "Close it" }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        await SetProjectStatusAsync(w.ProjectId, ProjectStatus.OnHold);
        (await SendAsync(HttpMethod.Patch, Url(w.ProjectId, $"/{deleted}/restore"), w.Lead)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Raise_and_withdraw_tell_the_owner_raise_by_e_mail_too_withdraw_in_app_only()
    {
        var w = await BuildWorldAsync();
        var id = await RaiseAsync(w, w.AdditionalPm, w.Viewer.UserId, neededBy: Start);
        (await WaitForNotifiedAsync(w.ProjectId, "DecisionRaised", 1)).Should().Equal(w.Viewer.UserId);
        var raisedMail = (await Factory.Emails.WaitForAsync(e => e.RelatedEntityId == w.ProjectId && e.TemplateKey == "Project.DecisionRaised")).Single();
        raisedMail.Recipients.Should().Equal(await EmailOfAsync(w.Viewer));
        raisedMail.TriggeredByUserId.Should().Be(w.AdditionalPm.UserId);
        raisedMail.Placeholders["NeededByText"].Should().Be("Needed by 2030-06-03.");
        raisedMail.Placeholders["DecisionUrl"].Should().EndWith($"/projects/{w.ProjectId}?view=decisions");

        // The owner raised a decision for themselves: nobody is told.
        await RaiseAsync(w, w.Lead, w.Lead.UserId);
        var emailsBefore = Factory.Emails.Sent.Count(e => e.RelatedEntityId == w.ProjectId);

        (await SendAsync(HttpMethod.Post, Url(w.ProjectId, $"/{id}/withdraw"), w.Lead)).EnsureSuccessStatusCode();
        (await WaitForNotifiedAsync(w.ProjectId, "DecisionWithdrawn", 1)).Should().Equal(w.Viewer.UserId);
        await Task.Delay(400);
        (await NotifiedAsync(w.ProjectId, "DecisionRaised")).Should().Equal(w.Viewer.UserId);
        Factory.Emails.Sent.Count(e => e.RelatedEntityId == w.ProjectId).Should().Be(emailsBefore, "withdraw sends no e-mail");
        (await NotifiedAsync(w.ProjectId, "DecisionWithdrawn")).Should().HaveCount(1);
    }

    // ── Policies, mine, Swagger ───────────────────────────────────────────────

    [Fact]
    public async Task Decision_files_are_added_by_the_managers_while_pending_and_read_only_after()
    {
        var w = await BuildWorldAsync();
        var id = await RaiseAsync(w, w.Lead, w.Viewer.UserId);

        foreach (var manager in new[] { w.Lead, w.AdditionalPm, w.WsAdmin })
            (await UploadAsync(manager, "ProjectDecision", id)).StatusCode.Should().Be(HttpStatusCode.Created);
        // Sponsor, viewer (the owner) and team member hold no Projects.Edit: 403 by permission.
        foreach (var reader in new[] { w.Sponsor, w.Viewer, w.Team })
            (await UploadAsync(reader, "ProjectDecision", id)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await UploadAsync(w.Outsider, "ProjectDecision", id)).StatusCode.Should().Be(HttpStatusCode.NotFound);

        var asLead = (await DataAsync(await SendAsync(HttpMethod.Get, Files("ProjectDecision", id), w.Lead))).AsArray();
        asLead.Should().HaveCount(3);
        asLead.Should().OnlyContain(f => f!["canDelete"]!.GetValue<bool>(), "a manager deletes any file of a pending decision");
        var asOwner = (await DataAsync(await SendAsync(HttpMethod.Get, Files("ProjectDecision", id), w.Viewer))).AsArray();
        asOwner.Should().HaveCount(3).And.OnlyContain(f => !f!["canDelete"]!.GetValue<bool>());
        var first = asLead[0]!["id"]!.GetValue<Guid>();
        (await StatusAsync(HttpMethod.Delete, $"/api/documents/{first}", w.AdditionalPm)).Should().Be(HttpStatusCode.NoContent);
        (await DataAsync(await SendAsync(HttpMethod.Get, Url(w.ProjectId, $"/{id}"), w.Viewer)))["documentCount"]!.GetValue<int>().Should().Be(2);

        // Decided: read-only for everyone.
        (await StatusAsync(HttpMethod.Post, Url(w.ProjectId, $"/{id}/decide"), w.Viewer, new { decisionText = "Vendor A" })).Should().Be(HttpStatusCode.OK);
        var locked = await UploadAsync(w.Lead, "ProjectDecision", id);
        locked.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await MessageAsync(locked)).Should().NotBeNullOrWhiteSpace();
        var left = (await DataAsync(await SendAsync(HttpMethod.Get, Files("ProjectDecision", id), w.Lead))).AsArray();
        left.Should().HaveCount(2).And.OnlyContain(f => !f!["canDelete"]!.GetValue<bool>());
        (await StatusAsync(HttpMethod.Delete, $"/api/documents/{left[0]!["id"]!.GetValue<Guid>()}", w.Lead)).Should().Be(HttpStatusCode.Conflict);
        (await StatusAsync(HttpMethod.Get, $"/api/documents/{left[0]!["id"]!.GetValue<Guid>()}/download", w.Sponsor)).Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Policies_answer_401_and_403()
    {
        var w = await BuildWorldAsync();
        var id = await RaiseAsync(w, w.Lead, w.Viewer.UserId);
        foreach (var (method, url) in new[]
                 {
                     (HttpMethod.Get, Url(w.ProjectId)), (HttpMethod.Get, Url(w.ProjectId, "/stats")), (HttpMethod.Get, "/api/decisions/mine"),
                     (HttpMethod.Post, Url(w.ProjectId)), (HttpMethod.Post, Url(w.ProjectId, $"/{id}/decide")),
                 })
            (await StatusAsync(method, url, null!)).Should().Be(HttpStatusCode.Unauthorized, $"{method} {url}");

        // The legacy Viewer role has no Projects.View: 403 on the read and decide routes, even as the owner.
        var legacy = await SignInAsync($"f3.legacy.{Guid.NewGuid():N}"[..21], AppRoles.Viewer);
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.ProjectMembers.Add(Member(w.ProjectId, legacy.UserId, ProjectMemberRole.Viewer));
            await db.SaveChangesAsync();
        }
        (await StatusAsync(HttpMethod.Get, Url(w.ProjectId), legacy)).Should().Be(HttpStatusCode.Forbidden);
        (await StatusAsync(HttpMethod.Get, "/api/decisions/mine", legacy)).Should().Be(HttpStatusCode.Forbidden);
        (await StatusAsync(HttpMethod.Post, Url(w.ProjectId, $"/{id}/decide"), legacy, new { decisionText = "x" })).Should().Be(HttpStatusCode.Forbidden);

        // Projects.Edit routes refuse the Team Member role by policy; decide is Projects.View.
        foreach (var (method, url) in new[]
                 {
                     (HttpMethod.Get, Url(w.ProjectId, "/owner-candidates")), (HttpMethod.Put, Url(w.ProjectId, $"/{id}")),
                     (HttpMethod.Post, Url(w.ProjectId, $"/{id}/withdraw")), (HttpMethod.Delete, Url(w.ProjectId, $"/{id}")),
                     (HttpMethod.Patch, Url(w.ProjectId, $"/{id}/restore")),
                 })
            (await StatusAsync(method, url, w.Viewer, method == HttpMethod.Put ? Body(w.Viewer.UserId) : null))
                .Should().Be(HttpStatusCode.Forbidden, $"{method} {url}");
        (await StatusAsync(HttpMethod.Post, Url(w.ProjectId, $"/{id}/decide"), w.Viewer, new { decisionText = "Owner decides" }))
            .Should().Be(HttpStatusCode.OK, "the owner holds Projects.View only");
    }

    [Fact]
    public async Task Mine_lists_my_pending_decisions_needed_by_first()
    {
        var w = await BuildWorldAsync();
        var later = await RaiseAsync(w, w.Lead, w.Viewer.UserId, neededBy: End);
        var sooner = await RaiseAsync(w, w.Lead, w.Viewer.UserId, neededBy: Start);
        var noDate = await RaiseAsync(w, w.Lead, w.Viewer.UserId);
        var decided = await RaiseAsync(w, w.Lead, w.Viewer.UserId);
        (await SendAsync(HttpMethod.Post, Url(w.ProjectId, $"/{decided}/decide"), w.Viewer, new { decisionText = "Done" })).EnsureSuccessStatusCode();
        await RaiseAsync(w, w.Lead, w.Sponsor.UserId);

        var mine = (await DataAsync(await SendAsync(HttpMethod.Get, "/api/decisions/mine", w.Viewer))).AsArray();
        mine.Select(m => m!["id"]!.GetValue<Guid>()).Should().Equal(sooner, later, noDate);
        mine.Should().OnlyContain(m => m!["canDecide"]!.GetValue<bool>() && m["projectId"]!.GetValue<Guid>() == w.ProjectId);
    }

    [Fact]
    public async Task Swagger_lists_the_decision_routes()
    {
        var json = await Client.GetStringAsync("/swagger/v1/swagger.json");
        using var doc = JsonDocument.Parse(json);
        var paths = doc.RootElement.GetProperty("paths").EnumerateObject().ToDictionary(p => p.Name.ToLowerInvariant(), p => p.Value);

        var root = "/api/projects/{projectid}/decisions";
        paths.Should().ContainKey(root);
        paths[root].TryGetProperty("get", out _).Should().BeTrue();
        paths[root].TryGetProperty("post", out _).Should().BeTrue();
        paths.Should().ContainKey(root + "/stats");
        paths.Should().ContainKey(root + "/owner-candidates");
        paths[root + "/{decisionid}"].TryGetProperty("get", out _).Should().BeTrue();
        paths[root + "/{decisionid}"].TryGetProperty("put", out _).Should().BeTrue();
        paths[root + "/{decisionid}"].TryGetProperty("delete", out _).Should().BeTrue();
        paths.Should().ContainKey(root + "/{decisionid}/withdraw");
        paths.Should().ContainKey(root + "/{decisionid}/decide");
        paths[root + "/{decisionid}/restore"].TryGetProperty("patch", out _).Should().BeTrue();
        paths.Should().ContainKey("/api/decisions/mine");
    }
}
