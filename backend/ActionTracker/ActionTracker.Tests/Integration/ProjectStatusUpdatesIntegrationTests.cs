using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using ActionTracker.Application.Features.ProjectPeople;
using ActionTracker.Application.Features.ProjectStatusUpdates;
using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using ActionTracker.Infrastructure.Services;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// WO-2026-12 F-2 over HTTP, in a private workspace with project-role people (P-2 world) —
/// the four acceptance points: another user never sees a draft; a submitted update cannot be
/// changed by Admin (409); a project-only viewer reads the updates and a non-member gets 404;
/// the second request within 24 hours records and sends nothing. Also the policies (401 / 403),
/// the notifications (request: in-app + e-mail to the PMs; submit: in-app only to the sponsors
/// and the requesters), the fields on the project responses, the 400s and Swagger.
/// </summary>
public class ProjectStatusUpdatesIntegrationTests
    : ProjectPeopleIntegrationTestBase, IClassFixture<ActionTrackerWebApplicationFactory>
{
    public ProjectStatusUpdatesIntegrationTests(ActionTrackerWebApplicationFactory factory) : base(factory) { }

    private static string Url(Guid projectId, string rest = "") => $"/api/projects/{projectId}/status-updates{rest}";

    private static object Body(bool submit = false, string done = "Done this week") => new
    {
        reportDate = DateTime.UtcNow.Date, done, next = "Next week", headlineIssue = "On track", submit,
    };

    private static async Task<JsonNode> DataAsync(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        response.IsSuccessStatusCode.Should().BeTrue(text);
        return JsonNode.Parse(text)!["data"]!;
    }

    /// <summary>The P-2 world with its project Active (requests are for watched projects) and created 20 days ago.</summary>
    private async Task<World> ActiveWorldAsync(bool isPrivate = true)
    {
        var w = await BuildWorldAsync(isPrivate: isPrivate);
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var p = await db.Projects.IgnoreQueryFilters().FirstAsync(x => x.Id == w.ProjectId);
        p.Status = ProjectStatus.Active;
        p.CreatedAt = DateTime.UtcNow.AddDays(-20);
        await db.SaveChangesAsync();
        return w;
    }

    private async Task<T> InDbAsync<T>(Func<AppDbContext, Task<T>> read)
    {
        using var scope = Factory.Services.CreateScope();
        return await read(scope.ServiceProvider.GetRequiredService<AppDbContext>());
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

    // ── Acceptance 1: another user never sees a draft ─────────────────────────

    [Fact]
    public async Task Another_user_never_sees_a_draft()
    {
        var w = await ActiveWorldAsync();
        var created = await SendAsync(HttpMethod.Post, Url(w.ProjectId), w.Lead, Body());
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        var draft = await DataAsync(created);
        draft["status"]!.GetValue<string>().Should().Be("draft");
        draft["isDraft"]!.GetValue<bool>().Should().BeTrue();
        draft["canEdit"]!.GetValue<bool>().Should().BeTrue();
        draft["submittedAt"].Should().BeNull("null properties are left out");
        var draftId = draft["id"]!.GetValue<Guid>();

        var mine = await DataAsync(await SendAsync(HttpMethod.Get, Url(w.ProjectId), w.Lead));
        mine["items"]!.AsArray().Should().ContainSingle();
        mine["draftCount"]!.GetValue<int>().Should().Be(1);

        foreach (var other in new[] { w.AdditionalPm, w.WsAdmin, w.Sponsor, w.Viewer, w.Team })
        {
            var list = await DataAsync(await SendAsync(HttpMethod.Get, Url(w.ProjectId), other));
            list["items"]!.AsArray().Should().BeEmpty();
            list["draftCount"]!.GetValue<int>().Should().Be(0);
            (await DataAsync(await SendAsync(HttpMethod.Get, Url(w.ProjectId, "/latest"), other)))["latest"].Should().BeNull();
        }
        foreach (var manager in new[] { w.AdditionalPm, w.WsAdmin })
        {
            (await StatusAsync(HttpMethod.Put, Url(w.ProjectId, $"/{draftId}"), manager, Body())).Should().Be(HttpStatusCode.NotFound);
            (await StatusAsync(HttpMethod.Post, Url(w.ProjectId, $"/{draftId}/submit"), manager)).Should().Be(HttpStatusCode.NotFound);
            (await StatusAsync(HttpMethod.Delete, Url(w.ProjectId, $"/{draftId}"), manager)).Should().Be(HttpStatusCode.NotFound);
        }

        // A second draft of the same author: 409 with the reason.
        var second = await SendAsync(HttpMethod.Post, Url(w.ProjectId), w.Lead, Body());
        second.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await MessageAsync(second)).Should().Be(ProjectStatusUpdateConflictException.OneDraft);
    }

    // ── Acceptance 2: a submitted update cannot be changed by Admin ───────────

    [Fact]
    public async Task A_submitted_update_cannot_be_changed_or_deleted_by_Admin()
    {
        var w = await ActiveWorldAsync();
        await AddRoleAsync(w.WsAdmin, AppRoles.Admin);   // an Admin who sees the private workspace
        var submitted = await DataAsync(await SendAsync(HttpMethod.Post, Url(w.ProjectId), w.Lead, Body(submit: true)));
        var id = submitted["id"]!.GetValue<Guid>();
        submitted["status"]!.GetValue<string>().Should().Be("submitted");

        foreach (var who in new[] { w.WsAdmin, w.Lead, w.AdditionalPm })
        {
            var put = await SendAsync(HttpMethod.Put, Url(w.ProjectId, $"/{id}"), who, Body(done: "rewritten"));
            put.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await MessageAsync(put)).Should().Be(ProjectStatusUpdateLockedException.SubmittedMessage);
            (await StatusAsync(HttpMethod.Post, Url(w.ProjectId, $"/{id}/submit"), who)).Should().Be(HttpStatusCode.Conflict);
            (await StatusAsync(HttpMethod.Delete, Url(w.ProjectId, $"/{id}"), who)).Should().Be(HttpStatusCode.Conflict);
        }

        var row = await InDbAsync(db => db.ProjectStatusUpdates.IgnoreQueryFilters().AsNoTracking().FirstAsync(u => u.Id == id));
        row.Done.Should().Be("Done this week");
        row.IsDeleted.Should().BeFalse();
        row.UpdatedAt.Should().BeNull();
    }

    // ── Acceptance 3: a project-only viewer reads; a non-member gets 404 ──────

    [Fact]
    public async Task A_project_only_viewer_reads_the_updates_and_a_non_member_gets_404()
    {
        var w = await ActiveWorldAsync();
        var submitted = await DataAsync(await SendAsync(HttpMethod.Post, Url(w.ProjectId), w.Lead, Body(submit: true)));
        var id = submitted["id"]!.GetValue<Guid>();
        var draft = await DataAsync(await SendAsync(HttpMethod.Post, Url(w.ProjectId), w.Lead, Body()));
        var draftId = draft["id"]!.GetValue<Guid>();

        var list = await DataAsync(await SendAsync(HttpMethod.Get, Url(w.ProjectId), w.Viewer));
        list["items"]!.AsArray().Select(i => i!["id"]!.GetValue<Guid>()).Should().Equal(id);
        list["canWrite"]!.GetValue<bool>().Should().BeFalse();
        list["canRequestStatusUpdate"]!.GetValue<bool>().Should().BeTrue();
        (await DataAsync(await SendAsync(HttpMethod.Get, Url(w.ProjectId, "/latest"), w.Viewer)))["latest"]!["id"]!.GetValue<Guid>().Should().Be(id);

        // Outside the private workspace — also with the Admin role — nothing is revealed.
        var admin = await SignInAsync($"f2.admin.{Guid.NewGuid():N}"[..20], AppRoles.Admin);
        foreach (var outsider in new[] { w.Outsider, admin })
        {
            (await StatusAsync(HttpMethod.Get, Url(w.ProjectId), outsider)).Should().Be(HttpStatusCode.NotFound);
            (await StatusAsync(HttpMethod.Get, Url(w.ProjectId, "/latest"), outsider)).Should().Be(HttpStatusCode.NotFound);
            (await StatusAsync(HttpMethod.Post, Url(w.ProjectId), outsider, Body())).Should().Be(HttpStatusCode.NotFound);
            (await StatusAsync(HttpMethod.Put, Url(w.ProjectId, $"/{draftId}"), outsider, Body())).Should().Be(HttpStatusCode.NotFound);
            (await StatusAsync(HttpMethod.Post, Url(w.ProjectId, $"/{id}/submit"), outsider)).Should().Be(HttpStatusCode.NotFound);
            (await StatusAsync(HttpMethod.Delete, Url(w.ProjectId, $"/{id}"), outsider)).Should().Be(HttpStatusCode.NotFound);
            (await StatusAsync(HttpMethod.Post, Url(w.ProjectId, "/request"), outsider)).Should().Be(HttpStatusCode.NotFound);
        }
        // The sibling project of the same private workspace is not the viewer's either.
        (await StatusAsync(HttpMethod.Get, Url(w.SiblingId), w.Viewer)).Should().Be(HttpStatusCode.NotFound);
        (await StatusAsync(HttpMethod.Post, Url(w.SiblingId, "/request"), w.Viewer)).Should().Be(HttpStatusCode.NotFound);
        (await InDbAsync(db => db.ProjectStatusUpdateRequests.IgnoreQueryFilters().CountAsync(r => r.ProjectId == w.SiblingId))).Should().Be(0);
    }

    // ── Acceptance 4: the second request in 24 hours sends nothing ────────────

    [Fact]
    public async Task The_second_request_within_24_hours_records_and_sends_nothing()
    {
        var w = await ActiveWorldAsync();
        var leadEmail = (await InDbAsync(db => db.Users.FirstAsync(u => u.Id == w.Lead.UserId))).Email!;
        var addPmEmail = (await InDbAsync(db => db.Users.FirstAsync(u => u.Id == w.AdditionalPm.UserId))).Email!;

        var first = await SendAsync(HttpMethod.Post, Url(w.ProjectId, "/request"), w.Sponsor);
        var state = await DataAsync(first);
        state["lastRequest"]!["requestedByUserId"]!.GetValue<string>().Should().Be(w.Sponsor.UserId);
        state["nextRequestAllowedAt"].Should().NotBeNull();

        bool ForProject(RecordingEmailSender.SentEmail e) =>
            e.TemplateKey == WorkflowNotificationHelper.ProjectStatusUpdateRequestedTemplateKey && e.RelatedEntityId == w.ProjectId;
        var emails = await Factory.Emails.WaitForAsync(ForProject, count: 2);
        emails.SelectMany(e => e.Recipients).Should().BeEquivalentTo(new[] { leadEmail, addPmEmail });
        (await WaitForNotifiedAsync(w.ProjectId, "StatusUpdateRequested", 2))
            .Should().BeEquivalentTo(new[] { w.Lead.UserId, w.AdditionalPm.UserId }, "never the requester");

        foreach (var again in new[] { w.Viewer, w.Sponsor, w.Lead })
        {
            var second = await SendAsync(HttpMethod.Post, Url(w.ProjectId, "/request"), again);
            second.StatusCode.Should().Be(HttpStatusCode.Conflict);
            (await MessageAsync(second)).Should().StartWith("A status update was already requested for this project at ");
        }

        await Task.Delay(500);
        Factory.Emails.Sent.Count(ForProject).Should().Be(2, "the second request sends nothing");
        (await NotifiedAsync(w.ProjectId, "StatusUpdateRequested")).Should().HaveCount(2);
        (await InDbAsync(db => db.ProjectStatusUpdateRequests.IgnoreQueryFilters().CountAsync(r => r.ProjectId == w.ProjectId))).Should().Be(1);
    }

    [Fact]
    public async Task Requests_follow_Q8_and_the_project_status()
    {
        var w = await ActiveWorldAsync();
        var team = await SendAsync(HttpMethod.Post, Url(w.ProjectId, "/request"), w.Team);
        team.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await MessageAsync(team)).Should().Be(ProjectAccessDeniedException.StatusUpdateRequestOnly);

        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            (await db.Projects.IgnoreQueryFilters().FirstAsync(x => x.Id == w.ProjectId)).Status = ProjectStatus.Completed;
            await db.SaveChangesAsync();
        }
        var completed = await SendAsync(HttpMethod.Post, Url(w.ProjectId, "/request"), w.Sponsor);
        completed.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await MessageAsync(completed)).Should().Be(ProjectStatusUpdateConflictException.NotWatched("completed"));
        (await InDbAsync(db => db.ProjectStatusUpdateRequests.IgnoreQueryFilters().CountAsync(r => r.ProjectId == w.ProjectId))).Should().Be(0);
    }

    // ── Submit notifications: in-app only, sponsors + requesters, never the author ──

    [Fact]
    public async Task Submitting_tells_the_sponsors_and_the_requesters_in_app_only()
    {
        var w = await ActiveWorldAsync();
        (await SendAsync(HttpMethod.Post, Url(w.ProjectId, "/request"), w.Viewer)).StatusCode.Should().Be(HttpStatusCode.OK);
        await WaitForNotifiedAsync(w.ProjectId, "StatusUpdateRequested", 2);
        // The request's two e-mails (lead and additional PM) are sent after the response, each on its
        // own; under load the second can arrive after the in-app notifications. Wait for both, so the
        // count taken here is the one submit must leave unchanged.
        var emailsBefore = (await Factory.Emails.WaitForAsync(e => e.RelatedEntityId == w.ProjectId
            && e.TemplateKey == WorkflowNotificationHelper.ProjectStatusUpdateRequestedTemplateKey, count: 2)).Count;
        emailsBefore.Should().Be(2);
        Factory.Emails.Sent.Count(e => e.RelatedEntityId == w.ProjectId).Should().Be(emailsBefore);

        var draft = await DataAsync(await SendAsync(HttpMethod.Post, Url(w.ProjectId), w.Lead, Body()));
        await Task.Delay(300);
        (await NotifiedAsync(w.ProjectId, "StatusUpdateSubmitted")).Should().BeEmpty("a draft tells nobody");

        var submit = await SendAsync(HttpMethod.Post, Url(w.ProjectId, $"/{draft["id"]!.GetValue<Guid>()}/submit"), w.Lead);
        submit.StatusCode.Should().Be(HttpStatusCode.OK);
        (await WaitForNotifiedAsync(w.ProjectId, "StatusUpdateSubmitted", 2))
            .Should().BeEquivalentTo(new[] { w.Sponsor.UserId, w.Viewer.UserId }, "the sponsor and the requester, never the author");

        await Task.Delay(300);
        Factory.Emails.Sent.Count(e => e.RelatedEntityId == w.ProjectId).Should().Be(emailsBefore, "submit sends no e-mail");
        (await NotifiedAsync(w.ProjectId, "StatusUpdateSubmitted")).Should().HaveCount(2);

        // Saved and submitted in one request, by the additional PM, straight after the response:
        // the notification runs in the system context, so the private project is found (it was not
        // while the background read the half-ended request's user). No request since: the sponsor only.
        var direct = await SendAsync(HttpMethod.Post, Url(w.ProjectId), w.AdditionalPm, Body(submit: true));
        direct.StatusCode.Should().Be(HttpStatusCode.Created);
        (await WaitForNotifiedAsync(w.ProjectId, "StatusUpdateSubmitted", 3))
            .Should().BeEquivalentTo(new[] { w.Sponsor.UserId, w.Viewer.UserId, w.Sponsor.UserId });
    }

    // ── Policies, rules, responses ────────────────────────────────────────────

    [Fact]
    public async Task Files_go_on_the_authors_draft_and_are_read_only_once_submitted()
    {
        var w = await ActiveWorldAsync();
        var draftId = (await DataAsync(await SendAsync(HttpMethod.Post, Url(w.ProjectId), w.Lead, Body())))["id"]!.GetValue<Guid>();

        var uploaded = await UploadAsync(w.Lead, "ProjectStatusUpdate", draftId);
        uploaded.StatusCode.Should().Be(HttpStatusCode.Created, await uploaded.Content.ReadAsStringAsync());
        var fileId = (await DataAsync(uploaded))["id"]!.GetValue<Guid>();

        // Someone else's draft is hidden, its files too — managers included.
        foreach (var other in new[] { w.AdditionalPm, w.WsAdmin, w.Viewer })
        {
            (await StatusAsync(HttpMethod.Get, Files("ProjectStatusUpdate", draftId), other)).Should().Be(HttpStatusCode.NotFound);
            (await StatusAsync(HttpMethod.Get, $"/api/documents/{fileId}/download", other)).Should().Be(HttpStatusCode.NotFound);
        }
        (await UploadAsync(w.AdditionalPm, "ProjectStatusUpdate", draftId)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await StatusAsync(HttpMethod.Delete, $"/api/documents/{fileId}", w.AdditionalPm)).Should().Be(HttpStatusCode.NotFound);

        var submitted = await DataAsync(await SendAsync(HttpMethod.Post, Url(w.ProjectId, $"/{draftId}/submit"), w.Lead));
        submitted["documentCount"]!.GetValue<int>().Should().Be(1);

        // Submitted: whoever sees the project reads the file; nobody adds or removes one.
        foreach (var reader in new[] { w.Lead, w.AdditionalPm, w.Sponsor, w.Viewer, w.Team })
        {
            var files = (await DataAsync(await SendAsync(HttpMethod.Get, Files("ProjectStatusUpdate", draftId), reader))).AsArray();
            files.Should().ContainSingle();
            files[0]!["canDelete"]!.GetValue<bool>().Should().BeFalse();
            (await StatusAsync(HttpMethod.Get, $"/api/documents/{fileId}/download", reader)).Should().Be(HttpStatusCode.OK);
        }
        var locked = await UploadAsync(w.Lead, "ProjectStatusUpdate", draftId);
        locked.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await MessageAsync(locked)).Should().NotBeNullOrWhiteSpace();
        (await StatusAsync(HttpMethod.Delete, $"/api/documents/{fileId}", w.Lead)).Should().Be(HttpStatusCode.Conflict);
        (await StatusAsync(HttpMethod.Delete, $"/api/documents/{fileId}", w.Team)).Should().Be(HttpStatusCode.Forbidden, "no Projects.Edit");
        (await StatusAsync(HttpMethod.Get, Files("ProjectStatusUpdate", draftId), w.Outsider)).Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Policies_answer_401_and_403()
    {
        var w = await ActiveWorldAsync();
        (await StatusAsync(HttpMethod.Get, Url(w.ProjectId), null!)).Should().Be(HttpStatusCode.Unauthorized);
        (await StatusAsync(HttpMethod.Post, Url(w.ProjectId, "/request"), null!)).Should().Be(HttpStatusCode.Unauthorized);

        // The legacy Viewer role has no Projects.View: 403 on every route, even as a project viewer.
        var legacy = await SignInAsync($"f2.legacy.{Guid.NewGuid():N}"[..21], AppRoles.Viewer);
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.ProjectMembers.Add(Member(w.ProjectId, legacy.UserId, ProjectMemberRole.Viewer));
            await db.SaveChangesAsync();
        }
        (await StatusAsync(HttpMethod.Get, Url(w.ProjectId), legacy)).Should().Be(HttpStatusCode.Forbidden);
        (await StatusAsync(HttpMethod.Get, Url(w.ProjectId, "/latest"), legacy)).Should().Be(HttpStatusCode.Forbidden);
        (await StatusAsync(HttpMethod.Post, Url(w.ProjectId, "/request"), legacy)).Should().Be(HttpStatusCode.Forbidden);

        // Team Member holds Projects.View but not Projects.Edit: the write routes are 403 by policy.
        (await StatusAsync(HttpMethod.Post, Url(w.ProjectId), w.Team, Body())).Should().Be(HttpStatusCode.Forbidden);
        (await StatusAsync(HttpMethod.Put, Url(w.ProjectId, $"/{Guid.NewGuid()}"), w.Team, Body())).Should().Be(HttpStatusCode.Forbidden);
        (await StatusAsync(HttpMethod.Delete, Url(w.ProjectId, $"/{Guid.NewGuid()}"), w.Team)).Should().Be(HttpStatusCode.Forbidden);

        // A project manager whose role lacks Projects.Edit (Team Member): the policy refuses before the guard.
        var pmWithoutEdit = await SignInAsync($"f2.pmnoedit.{Guid.NewGuid():N}"[..23], AppRoles.TeamMember);
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.ProjectMembers.Add(Member(w.ProjectId, pmWithoutEdit.UserId, ProjectMemberRole.ProjectManager));
            await db.SaveChangesAsync();
        }
        (await StatusAsync(HttpMethod.Post, Url(w.ProjectId), pmWithoutEdit, Body())).Should().Be(HttpStatusCode.Forbidden);
        (await DataAsync(await SendAsync(HttpMethod.Get, Url(w.ProjectId), pmWithoutEdit)))["canWrite"]!.GetValue<bool>()
            .Should().BeTrue("the manage right is there; only the permission is missing");

        // A Project Manager who is only a sponsor holds Projects.Edit but may not write: 403 with the reason.
        await AddRoleAsync(w.Sponsor, AppRoles.ProjectManager);
        var sponsorWrite = await SendAsync(HttpMethod.Post, Url(w.ProjectId), w.Sponsor, Body());
        sponsorWrite.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await MessageAsync(sponsorWrite)).Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public async Task Field_rules_answer_400_and_unknown_records_404()
    {
        var w = await ActiveWorldAsync();
        var empty = await SendAsync(HttpMethod.Post, Url(w.ProjectId), w.Lead, new { reportDate = DateTime.UtcNow.Date, done = "  " });
        empty.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var future = await SendAsync(HttpMethod.Post, Url(w.ProjectId), w.Lead, new { reportDate = DateTime.UtcNow.Date.AddDays(3), done = "x" });
        future.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MessageAsync(future)).Should().StartWith("The report date cannot be after today");

        var tooLong = await SendAsync(HttpMethod.Post, Url(w.ProjectId), w.Lead, new { reportDate = DateTime.UtcNow.Date, headlineIssue = new string('h', 201) });
        tooLong.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        (await StatusAsync(HttpMethod.Get, Url(Guid.NewGuid()), w.Lead)).Should().Be(HttpStatusCode.NotFound);
        (await StatusAsync(HttpMethod.Put, Url(w.ProjectId, $"/{Guid.NewGuid()}"), w.Lead, Body())).Should().Be(HttpStatusCode.NotFound);
        (await InDbAsync(db => db.ProjectStatusUpdates.IgnoreQueryFilters().CountAsync(u => u.ProjectId == w.ProjectId))).Should().Be(0);
    }

    [Fact]
    public async Task Project_responses_carry_the_stale_state_and_the_request_right()
    {
        var w = await ActiveWorldAsync();
        var before = await DataAsync(await SendAsync(HttpMethod.Get, $"/api/projects/{w.ProjectId}", w.Viewer));
        before["isStale"]!.GetValue<bool>().Should().BeTrue("created 20 days ago, no actual start, no update");
        before["lastStatusUpdateAt"].Should().BeNull();
        before["daysSinceStatusUpdate"].Should().BeNull();
        before["canRequestStatusUpdate"]!.GetValue<bool>().Should().BeTrue();

        // The actual start counts before the creation (owner's change 1).
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            (await db.Projects.IgnoreQueryFilters().FirstAsync(x => x.Id == w.ProjectId)).ActualStartDate = DateTime.UtcNow.Date.AddDays(-14);
            await db.SaveChangesAsync();
        }
        (await DataAsync(await SendAsync(HttpMethod.Get, $"/api/projects/{w.ProjectId}", w.Viewer)))["isStale"]!.GetValue<bool>().Should().BeFalse();

        await SendAsync(HttpMethod.Post, Url(w.ProjectId), w.Lead, Body(submit: true));
        var after = await DataAsync(await SendAsync(HttpMethod.Get, $"/api/projects/{w.ProjectId}", w.Team));
        after["isStale"]!.GetValue<bool>().Should().BeFalse();
        after["daysSinceStatusUpdate"]!.GetValue<int>().Should().Be(0);
        after["lastStatusUpdateAt"].Should().NotBeNull();
        after["canRequestStatusUpdate"]!.GetValue<bool>().Should().BeFalse("a team member may not ask");

        // The lists carry the same fields.
        var mine = await DataAsync(await SendAsync(HttpMethod.Get, "/api/projects?mine=true&pageSize=100", w.Viewer));
        var row = mine["items"]!.AsArray().Single(p => p!["id"]!.GetValue<Guid>() == w.ProjectId)!;
        row["lastStatusUpdateAt"].Should().NotBeNull();
        row["isStale"]!.GetValue<bool>().Should().BeFalse();
    }

    [Fact]
    public async Task Swagger_lists_the_status_update_routes()
    {
        var json = await Client.GetStringAsync("/swagger/v1/swagger.json");
        using var doc = JsonDocument.Parse(json);
        var paths = doc.RootElement.GetProperty("paths").EnumerateObject().ToDictionary(p => p.Name.ToLowerInvariant(), p => p.Value);

        var root = "/api/projects/{projectid}/status-updates";
        paths.Should().ContainKey(root);
        paths[root].TryGetProperty("get", out _).Should().BeTrue();
        paths[root].TryGetProperty("post", out _).Should().BeTrue();
        paths.Should().ContainKey(root + "/latest");
        paths.Should().ContainKey(root + "/request");
        paths.Should().ContainKey(root + "/{updateid}");
        paths[root + "/{updateid}"].TryGetProperty("put", out _).Should().BeTrue();
        paths[root + "/{updateid}"].TryGetProperty("delete", out _).Should().BeTrue();
        paths.Should().ContainKey(root + "/{updateid}/submit");
    }
}
