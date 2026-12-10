using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ActionTracker.Application.Features.Documents;
using ActionTracker.Application.Features.OutlookAddin;
using ActionTracker.Application.Features.OutlookAddin.DTOs;
using ActionTracker.Application.Features.OutlookAddin.Services;
using ActionTracker.API.Controllers;
using ActionTracker.Application.Permissions;
using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// WO-2026-13 O-2 through the real pipeline: <c>POST /api/outlook-addin/action-items</c> and
/// <c>/projects</c> (multipart: <c>payload</c> + files) and <c>GET /api/email-links</c>. A record created
/// here equals one created through the web route but for its source and its link (same response,
/// same e-mails, same in-app notifications); a refusal carries the web route's status and body; a
/// non-member of a private workspace is answered as for a made-up id and nothing is written; files
/// are attached or skipped with the upload route's reason and never cancel the record (AM-3: a
/// project takes none); the description is cut at its limit and the e-mail's text kept on the link;
/// the kept text is read only by someone who sees the record.
/// </summary>
public class OutlookAddinConversionIntegrationTests : ProjectPeopleIntegrationTestBase, IClassFixture<ActionTrackerWebApplicationFactory>
{
    public OutlookAddinConversionIntegrationTests(ActionTrackerWebApplicationFactory factory) : base(factory) { }

    private static readonly DateTime Saturday = new(2030, 6, 29);

    // 2026-12-01 21:30 UTC is 2026-12-02 01:30 in Asia/Dubai (the default calendar's time zone).
    private const string ReceivedAt = "2026-12-01T21:30:00Z";
    private const string ReceivedLocalDay = "2026-12-02";

    private sealed class World
    {
        public string N = "";
        public Guid W1, W2;
        public Session Admin = null!, WsAdmin = null!, Member = null!, Colleague = null!, Vp = null!,
            PrivMember = null!, Outsider = null!;
    }

    private async Task<World> BuildAsync()
    {
        var n = Guid.NewGuid().ToString("N")[..8];
        var w = new World
        {
            N = n,
            Admin      = await SignInAsync($"o2.admin.{n}", AppRoles.Admin),
            WsAdmin    = await SignInAsync($"o2.wsadmin.{n}", AppRoles.ProjectManager),
            Member     = await SignInAsync($"o2.member.{n}", AppRoles.TeamMember),
            Colleague  = await SignInAsync($"o2.colleague.{n}", AppRoles.TeamMember),
            Vp         = await SignInAsync($"o2.vp.{n}", AppRoles.VP),
            PrivMember = await SignInAsync($"o2.privmember.{n}", AppRoles.TeamMember),
            Outsider   = await SignInAsync($"o2.outsider.{n}", AppRoles.ProjectManager),
        };
        w.W1 = await AddWorkspaceAsync("O-2 W1", [w.WsAdmin.UserId], [w.Member.UserId, w.Colleague.UserId, w.Vp.UserId]);
        w.W2 = await AddWorkspaceAsync("O-2 W2", [], [w.PrivMember.UserId], isPrivate: true);

        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.WorkspaceProjectManagers.Add(new WorkspaceProjectManager { WorkspaceId = w.W1, UserId = w.WsAdmin.UserId, UserName = w.WsAdmin.UserId });
        await db.SaveChangesAsync();
        return w;
    }

    // ── Requests ─────────────────────────────────────────────────────────────

    private sealed record FilePart(string Name, string ContentType, byte[] Content);

    private static FilePart Pdf(string name, int size = 64) =>
        new(name, "application/pdf", Encoding.ASCII.GetBytes("%PDF-1.4\n").Concat(new byte[Math.Max(0, size - 9)]).ToArray());

    private static object Mail(string messageId, string? body = "Please review the attached budget.\n\nThanks") => new
    {
        internetMessageId = messageId,
        conversationId = "conv-" + messageId,
        subject = "Budget review",
        senderName = "Sender Name",
        senderEmail = "sender@example.org",
        receivedAt = ReceivedAt,
        bodyText = body,
    };

    private static string MessageId(World w, string tag) => $"<o2.{tag}.{w.N}@integration.test>";

    /// <summary>The web body with <c>email</c> beside its fields — the add-in's payload.</summary>
    private static JsonObject Payload(object body, object? email)
    {
        var node = JsonSerializer.SerializeToNode(body, JsonOptions)!.AsObject();
        if (email is not null) node["email"] = JsonSerializer.SerializeToNode(email, JsonOptions);
        return node;
    }

    private async Task<HttpResponseMessage> ConvertRawAsync(string route, Session? s, string? payload, params FilePart[] files)
    {
        var form = new MultipartFormDataContent();
        // An empty multipart body cannot be read as a form at all; a stray part keeps "no payload" testable.
        form.Add(payload is null ? new StringContent("x") : new StringContent(payload, Encoding.UTF8), payload is null ? "other" : "payload");
        foreach (var f in files)
        {
            var part = new ByteArrayContent(f.Content);
            part.Headers.ContentType = new MediaTypeHeaderValue(f.ContentType);
            form.Add(part, "files", f.Name);
        }
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/outlook-addin/{route}") { Content = form };
        if (s is not null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", s.Token);
        return await Client.SendAsync(request);
    }

    private Task<HttpResponseMessage> ConvertAsync(string route, Session s, object body, object? email, params FilePart[] files) =>
        ConvertRawAsync(route, s, Payload(body, email).ToJsonString(), files);

    private static object ItemBody(Guid ws, string assignee, string title = "O-2 item", DateTime? due = null,
        string description = "Please review the attached budget.", string[]? tags = null) => new
    {
        title, description, workspaceId = ws, assigneeIds = new[] { assignee }, priority = "high",
        startDate = Start, dueDate = due ?? End, tags,
    };

    private static object ProjectBody(Guid ws, string name, string lead, string sponsor, DateTime? end = null) => new
    {
        name, description = "From the e-mail", workspaceId = ws, projectType = "operational", priority = "medium",
        projectManagerUserId = lead, sponsorUserIds = new[] { sponsor }, plannedStartDate = Start, plannedEndDate = end ?? End,
    };

    private static async Task<JsonObject> BodyAsync(HttpResponseMessage response) =>
        JsonNode.Parse(await response.Content.ReadAsStringAsync())!.AsObject();

    /// <summary>A refusal's body without what differs per request (trace id, stack trace).</summary>
    private static async Task<string> RefusalAsync(HttpResponseMessage response, params Guid[] masked)
    {
        var body = await BodyAsync(response);
        body.Remove("traceId");
        body.Remove("stackTrace");
        body.Remove("instance");
        var text = body.ToJsonString();
        foreach (var id in masked) text = text.Replace(id.ToString(), "{id}", StringComparison.OrdinalIgnoreCase);
        return text;
    }

    private static JsonObject Without(JsonObject value, params string[] keys)
    {
        var copy = value.DeepClone().AsObject();
        foreach (var key in keys) copy.Remove(key);
        return copy;
    }

    private Task<T> InDbAsync<T>(Func<AppDbContext, Task<T>> read)
    {
        var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return read(db).ContinueWith(t => { scope.Dispose(); return t.Result; });
    }

    private Task<List<EmailLink>> LinksOfMessageAsync(string messageId) =>
        InDbAsync(db => db.EmailLinks.AsNoTracking().Where(l => l.InternetMessageId == messageId).ToListAsync());

    /// <summary>
    /// What a read returns once background notifications have settled: at least one entry, then
    /// unchanged for 750 ms (at most 10 s).
    /// </summary>
    private static async Task<List<string>> SettledAsync(Func<Task<List<string>>> read)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        var last = await read();
        var stableSince = DateTime.UtcNow;
        while (DateTime.UtcNow < deadline)
        {
            await Task.Delay(100);
            var now = await read();
            if (!now.SequenceEqual(last)) { last = now; stableSince = DateTime.UtcNow; continue; }
            if (last.Count > 0 && DateTime.UtcNow - stableSince >= TimeSpan.FromMilliseconds(750)) break;
        }
        return last;
    }

    private Task<List<string>> NotifiedAsync(Guid entityId) => SettledAsync(async () =>
        (await InDbAsync(db => db.AppNotifications.IgnoreQueryFilters().AsNoTracking()
            .Where(n => n.RelatedEntityId == entityId).Select(n => n.UserId + "|" + n.ActionType).ToListAsync()))
            .OrderBy(u => u).ToList());

    private Task<List<string>> MailedAsync(Guid entityId) => SettledAsync(() => Task.FromResult(
        Factory.Emails.Sent.Where(e => e.RelatedEntityId == entityId)
            .Select(m => m.TemplateKey + "|" + string.Join(",", m.Recipients.OrderBy(r => r))).OrderBy(x => x).ToList()));

    private async Task RevokeAsync(Session s, Guid area, string areaName, Guid action, string actionName)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.UserPermissionOverrides.Add(new UserPermissionOverride
        {
            Id = Guid.NewGuid(), UserId = s.UserId, UserDisplayName = s.UserId,
            AreaId = area, AreaName = areaName, ActionId = action, ActionName = actionName, IsGranted = false, IsActive = true,
            CreatedBy = "integration-test",
        });
        await db.SaveChangesAsync();
    }

    // ── Parity with the web create ───────────────────────────────────────────

    [Fact]
    public async Task An_action_item_from_an_email_equals_the_web_one_but_for_source_and_link()
    {
        var w = await BuildAsync();
        var messageId = MessageId(w, "item");

        var web = await SendAsync(HttpMethod.Post, "/api/action-items", w.Member, ItemBody(w.W1, w.Colleague.UserId));
        web.StatusCode.Should().Be(HttpStatusCode.Created);
        var addin = await ConvertAsync("action-items", w.Member, ItemBody(w.W1, w.Colleague.UserId), Mail(messageId));
        addin.StatusCode.Should().Be(HttpStatusCode.Created, await addin.Content.ReadAsStringAsync());

        var webItem = (await BodyAsync(web))["data"]!.AsObject();
        var result = (await BodyAsync(addin))["data"]!.AsObject();
        var item = result["actionItem"]!.AsObject();
        var itemId = Guid.Parse(item["id"]!.GetValue<string>());
        addin.Headers.Location!.ToString().Should().EndWith($"/api/action-items/{itemId}");

        string[] differ = ["id", "actionId", "createdAt", "updatedAt", "source", "sourceCode", "sourceLabel", "sourceReference", "sourceDate"];
        Without(item, differ).ToJsonString().Should().Be(Without(webItem, differ).ToJsonString(),
            "the same create DTO went through the same service: fields, people and flags alike");

        item["source"]!.GetValue<string>().Should().Be("email");
        item["sourceReference"]!.GetValue<string>().Should().Be($"Sender Name, {ReceivedLocalDay}");
        item["sourceDate"]!.GetValue<string>().Should().StartWith(ReceivedLocalDay, "the day the e-mail arrived in the workspace calendar's time zone");
        webItem["source"]!.GetValue<string>().Should().Be("manual");

        result["descriptionCut"]!.GetValue<bool>().Should().BeFalse();
        result["emailTextCut"]!.GetValue<bool>().Should().BeFalse();
        result["files"]!.AsArray().Should().BeEmpty();

        var link = (await LinksOfMessageAsync(messageId)).Should().ContainSingle().Subject;
        result["emailLinkId"]!.GetValue<string>().Should().Be(link.Id.ToString());
        link.EntityType.Should().Be(EmailLinkEntityTypes.ActionItem);
        link.EntityId.Should().Be(itemId);
        link.ConversationId.Should().Be("conv-" + messageId);
        link.Subject.Should().Be("Budget review");
        link.SenderName.Should().Be("Sender Name");
        link.SenderEmail.Should().Be("sender@example.org");
        link.ReceivedAt.Should().Be(new DateTime(2026, 12, 1, 21, 30, 0, DateTimeKind.Utc));
        link.BodyText.Should().Be("Please review the attached budget.\n\nThanks");
        link.CreatedByUserId.Should().Be(w.Member.UserId);

        // Notifications: the same e-mails and in-app notifications for both records.
        var webId = Guid.Parse(webItem["id"]!.GetValue<string>());
        var webMails = await MailedAsync(webId);
        (await MailedAsync(itemId)).Should().Equal(webMails).And.HaveCount(2, "ActionItem.Created to the creator, ActionItem.Assigned to the assignee");
        var webNotified = await NotifiedAsync(webId);
        (await NotifiedAsync(itemId)).Should().Equal(webNotified).And.ContainSingle();
    }

    [Fact]
    public async Task A_project_from_an_email_equals_the_web_one_but_for_its_link_and_takes_no_files()
    {
        var w = await BuildAsync();
        var messageId = MessageId(w, "project");

        var web = await SendAsync(HttpMethod.Post, "/api/projects", w.WsAdmin,
            ProjectBody(w.W1, $"O-2 web project {w.N}", w.WsAdmin.UserId, w.Member.UserId));
        web.StatusCode.Should().Be(HttpStatusCode.Created);
        var addin = await ConvertAsync("projects", w.WsAdmin,
            ProjectBody(w.W1, $"O-2 mail project {w.N}", w.WsAdmin.UserId, w.Member.UserId), Mail(messageId),
            Pdf("plan.pdf"), new FilePart("photo.png", "image/png", [1, 2, 3]));
        addin.StatusCode.Should().Be(HttpStatusCode.Created, await addin.Content.ReadAsStringAsync());

        var webProject = (await BodyAsync(web))["data"]!.AsObject();
        var result = (await BodyAsync(addin))["data"]!.AsObject();
        var project = result["project"]!.AsObject();
        var projectId = Guid.Parse(project["id"]!.GetValue<string>());
        addin.Headers.Location!.ToString().Should().EndWith($"/api/projects/{projectId}");

        string[] differ = ["id", "projectCode", "name", "createdAt", "updatedAt"];
        Without(project, differ).ToJsonString().Should().Be(Without(webProject, differ).ToJsonString());

        // AM-3: every file is reported skipped with the upload route's own reason; none is stored.
        var files = result["files"]!.AsArray().Select(f => f!.AsObject()).ToList();
        files.Select(f => f["fileName"]!.GetValue<string>()).Should().Equal("plan.pdf", "photo.png");
        files.Should().OnlyContain(f => f["status"]!.GetValue<string>() == "skipped"
            && f["reason"]!.GetValue<string>() == DocumentEntityTypes.ProjectFilesClosedMessage);
        (await InDbAsync(db => db.Documents.CountAsync(d => d.RelatedEntityId == projectId))).Should().Be(0);

        var link = (await LinksOfMessageAsync(messageId)).Should().ContainSingle().Subject;
        link.EntityType.Should().Be(EmailLinkEntityTypes.Project);
        link.EntityId.Should().Be(projectId);
        result["emailLinkId"]!.GetValue<string>().Should().Be(link.Id.ToString());

        // The sponsor is told of both projects alike (Project.PersonAdded, in-app and e-mail).
        var webId = Guid.Parse(webProject["id"]!.GetValue<string>());
        var webMails = await MailedAsync(webId);
        (await MailedAsync(projectId)).Should().Equal(webMails).And.NotBeEmpty();
        var webNotified = await NotifiedAsync(webId);
        (await NotifiedAsync(projectId)).Should().Equal(webNotified).And.NotBeEmpty();
    }

    [Fact]
    public async Task A_strategic_project_from_an_email_tells_the_approvers_as_the_web_one_does()
    {
        var w = await BuildAsync();
        var approver = await SignInAsync($"o2.approver.{w.N}", AppRoles.Admin);
        Guid objectiveId;
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var unit = new OrgUnit { Id = Guid.NewGuid(), Name = $"O-2 unit {w.N}", Level = 2, CreatedAt = DateTime.UtcNow };
            var plan = new StrategicPlan
            {
                Id = Guid.NewGuid(), Name = $"O-2 plan {w.N}", OrgUnitId = unit.Id, Status = StrategicPlanStatus.Approved,
                StartYear = 2030, DurationYears = 3, CreatedAt = DateTime.UtcNow,
            };
            var objective = new StrategicObjective
            {
                Id = Guid.NewGuid(), ObjectiveCode = $"SO-O2-{w.N}", Statement = "Grow", OrgUnitId = unit.Id, StrategicPlanId = plan.Id,
            };
            db.OrgUnits.Add(unit);
            db.StrategicPlans.Add(plan);
            db.StrategicObjectives.Add(objective);
            // WO-2026-15 ST-1: the workspace's plans are links (the old column is no longer read).
            db.WorkspaceStrategicPlans.Add(new WorkspaceStrategicPlan { WorkspaceId = w.W1, StrategicPlanId = plan.Id, LinkedAt = DateTime.UtcNow });
            db.WorkspaceStrategicProjectApprovers.Add(new WorkspaceStrategicProjectApprover
                { WorkspaceId = w.W1, UserId = approver.UserId, UserName = approver.UserId, Order = 1 });
            await db.SaveChangesAsync();
            objectiveId = objective.Id;
        }

        JsonObject Strategic(string name)
        {
            var body = JsonSerializer.SerializeToNode(ProjectBody(w.W1, name, w.WsAdmin.UserId, w.Member.UserId), JsonOptions)!.AsObject();
            body["projectType"] = "strategic";
            body["strategicObjectiveId"] = objectiveId.ToString();
            return body;
        }

        var web = await SendAsync(HttpMethod.Post, "/api/projects", w.WsAdmin, Strategic($"O-2 web strategic {w.N}"));
        web.StatusCode.Should().Be(HttpStatusCode.Created, await web.Content.ReadAsStringAsync());
        var addin = await ConvertAsync("projects", w.WsAdmin, Strategic($"O-2 mail strategic {w.N}"), Mail(MessageId(w, "strategic")));
        addin.StatusCode.Should().Be(HttpStatusCode.Created, await addin.Content.ReadAsStringAsync());

        var webId = Guid.Parse((await BodyAsync(web))["data"]!["id"]!.GetValue<string>());
        var projectId = Guid.Parse((await BodyAsync(addin))["data"]!["project"]!["id"]!.GetValue<string>());

        var webMails = await MailedAsync(webId);
        webMails.Should().Contain(m => m.StartsWith("Project.Created|"), "the approver chain is told of a strategic project");
        (await MailedAsync(projectId)).Should().Equal(webMails);
        var webNotified = await NotifiedAsync(webId);
        webNotified.Should().Contain($"{approver.UserId}|ProjectCreated");
        (await NotifiedAsync(projectId)).Should().Equal(webNotified);
    }

    // ── Refusals ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task A_refusal_carries_the_web_routes_status_and_body_and_writes_nothing()
    {
        var w = await BuildAsync();
        var messageId = MessageId(w, "refused");

        var cases = new (string Name, string Web, string Route, Session As, object Body)[]
        {
            ("non-working day", "/api/action-items", "action-items", w.Member, ItemBody(w.W1, w.Member.UserId, due: Saturday)),
            ("no title", "/api/action-items", "action-items", w.Member, ItemBody(w.W1, w.Member.UserId, title: "")),
            ("tag rule", "/api/action-items", "action-items", w.Member, ItemBody(w.W1, w.Member.UserId, tags: ["a,b"])),
            ("workspace not seen", "/api/action-items", "action-items", w.Outsider, ItemBody(w.W1, w.Outsider.UserId)),
            ("lead PM not on the list", "/api/projects", "projects", w.WsAdmin, ProjectBody(w.W1, $"O-2 x {w.N}", w.Member.UserId, w.Member.UserId)),
            ("project non-working day", "/api/projects", "projects", w.WsAdmin, ProjectBody(w.W1, $"O-2 y {w.N}", w.WsAdmin.UserId, w.Member.UserId, Saturday)),
            ("project workspace not seen", "/api/projects", "projects", w.Outsider, ProjectBody(w.W1, $"O-2 z {w.N}", w.Outsider.UserId, w.Outsider.UserId)),
        };

        foreach (var (name, webRoute, route, caller, body) in cases)
        {
            var web = await SendAsync(HttpMethod.Post, webRoute, caller, body);
            var addin = await ConvertAsync(route, caller, body, Mail(messageId));

            ((int)web.StatusCode).Should().BeInRange(400, 499, name);
            addin.StatusCode.Should().Be(web.StatusCode, name);
            (await RefusalAsync(addin)).Should().Be(await RefusalAsync(web), name);
        }

        (await LinksOfMessageAsync(messageId)).Should().BeEmpty("a refused record leaves no link");
    }

    [Fact]
    public async Task A_received_date_after_today_is_refused_with_the_source_rule()
    {
        var w = await BuildAsync();
        var messageId = MessageId(w, "future");
        var mail = JsonSerializer.SerializeToNode(Mail(messageId), JsonOptions)!.AsObject();
        mail["receivedAt"] = DateTime.UtcNow.AddDays(3).ToString("yyyy-MM-ddTHH:mm:ssZ");

        var response = await ConvertAsync("action-items", w.Member, ItemBody(w.W1, w.Member.UserId), mail);

        response.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await BodyAsync(response))["message"]!.GetValue<string>().Should().Contain("after today");
        (await LinksOfMessageAsync(messageId)).Should().BeEmpty();
    }

    [Fact]
    public async Task A_non_member_of_a_private_workspace_is_answered_as_for_a_made_up_one_and_nothing_is_written()
    {
        var w = await BuildAsync();
        var messageId = MessageId(w, "private");
        var madeUp = Guid.NewGuid();

        foreach (var caller in new[] { w.Admin, w.Outsider })
        {
            var hidden = await ConvertAsync("action-items", caller, ItemBody(w.W2, caller.UserId), Mail(messageId));
            var unknown = await ConvertAsync("action-items", caller, ItemBody(madeUp, caller.UserId), Mail(messageId));
            hidden.StatusCode.Should().Be(unknown.StatusCode).And.Be(HttpStatusCode.NotFound);
            (await RefusalAsync(hidden, w.W2)).Should().Be(await RefusalAsync(unknown, madeUp));

            var hiddenProject = await ConvertAsync("projects", caller, ProjectBody(w.W2, $"O-2 p {w.N}", caller.UserId, caller.UserId), Mail(messageId));
            var unknownProject = await ConvertAsync("projects", caller, ProjectBody(madeUp, $"O-2 p {w.N}", caller.UserId, caller.UserId), Mail(messageId));
            hiddenProject.StatusCode.Should().Be(unknownProject.StatusCode);
            (await RefusalAsync(hiddenProject, w.W2)).Should().Be(await RefusalAsync(unknownProject, madeUp));
        }

        (await LinksOfMessageAsync(messageId)).Should().BeEmpty();
        (await InDbAsync(db => db.ActionItems.IgnoreQueryFilters().CountAsync(a => a.WorkspaceId == w.W2))).Should().Be(0);
        (await InDbAsync(db => db.Projects.IgnoreQueryFilters().CountAsync(p => p.WorkspaceId == w.W2))).Should().Be(0);

        // Its member converts there.
        (await ConvertAsync("action-items", w.PrivMember, ItemBody(w.W2, w.PrivMember.UserId), Mail(messageId)))
            .StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Both_permissions_are_needed_and_a_bad_payload_is_refused_with_the_reason()
    {
        var w = await BuildAsync();
        var messageId = MessageId(w, "payload");

        // A Team Member has ActionItems.Create but not Projects.Create.
        (await ConvertAsync("projects", w.Member, ProjectBody(w.W1, $"O-2 tm {w.N}", w.Member.UserId, w.Member.UserId), Mail(messageId)))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // OutlookAddin.Use kept, ActionItems.Create revoked: the action-item route refuses too.
        await RevokeAsync(w.Colleague, PermissionCatalogSeeder.AreaActionItems, "ActionItems", PermissionCatalogSeeder.ActionCreate, "Create");
        (await ConvertAsync("action-items", w.Colleague, ItemBody(w.W1, w.Colleague.UserId), Mail(messageId)))
            .StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await SendAsync(HttpMethod.Get, "/api/outlook-addin/context", w.Colleague)).StatusCode.Should().Be(HttpStatusCode.OK);

        async Task<(HttpStatusCode, string?)> Refused(string? payload)
        {
            var r = await ConvertRawAsync("action-items", w.Member, payload);
            var body = await BodyAsync(r);
            return (r.StatusCode, body["message"]?.GetValue<string>());
        }

        (await Refused(null)).Should().Be((HttpStatusCode.BadRequest, OutlookAddinController.PayloadRequired));
        (await Refused("  ")).Should().Be((HttpStatusCode.BadRequest, OutlookAddinController.PayloadRequired));
        (await Refused("null")).Should().Be((HttpStatusCode.BadRequest, OutlookAddinController.PayloadRequired));

        var notJson = await ConvertRawAsync("action-items", w.Member, "{ \"title\": ");
        notJson.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await notJson.Content.ReadAsStringAsync()).Should().Contain(OutlookAddinController.PayloadNotJson);

        var wrongType = await ConvertRawAsync("action-items", w.Member, "{ \"priority\": [1] }");
        wrongType.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await BodyAsync(wrongType))["errors"]!.AsObject().Select(e => e.Key).Should().Equal("$.priority");

        var item = ItemBody(w.W1, w.Member.UserId);
        (await Refused(Payload(item, null).ToJsonString())).Should().Be((HttpStatusCode.BadRequest, EmailConversionRules.EmailRequired));
        (await Refused(Payload(item, new { subject = "x" }).ToJsonString()))
            .Should().Be((HttpStatusCode.BadRequest, OutlookAddinService.MessageIdRequired));
        (await Refused(Payload(item, new { internetMessageId = new string('m', EmailLinkEntityTypes.InternetMessageIdMaxLength + 1) }).ToJsonString()))
            .Should().Be((HttpStatusCode.BadRequest, OutlookAddinService.MessageIdTooLong));
        (await Refused(Payload(item, new { internetMessageId = messageId, senderEmail = new string('s', 321) }).ToJsonString()))
            .Should().Be((HttpStatusCode.BadRequest, EmailConversionRules.SenderEmailTooLong));

        // Not multipart: the route does not take it.
        (await SendAsync(HttpMethod.Post, "/api/outlook-addin/action-items", w.Member, Payload(item, Mail(messageId))))
            .StatusCode.Should().Be(HttpStatusCode.UnsupportedMediaType);

        (await LinksOfMessageAsync(messageId)).Should().BeEmpty();
    }

    // ── Files ────────────────────────────────────────────────────────────────

    [Fact]
    public async Task Files_are_attached_or_skipped_with_the_upload_routes_reason_and_never_cancel_the_record()
    {
        var w = await BuildAsync();
        var messageId = MessageId(w, "files");

        var files = new List<FilePart>
        {
            Pdf("big.pdf", 12 * 1024 * 1024),
            new("notes.txt", "text/plain", Encoding.UTF8.GetBytes("notes")),
            new("empty.pdf", "application/pdf", []),
            new("fake.pdf", "image/png", [1, 2, 3]),
        };
        for (var i = 1; i <= 11; i++) files.Add(Pdf($"part {i:00}.pdf"));

        var response = await ConvertAsync("action-items", w.Member, ItemBody(w.W1, w.Member.UserId), Mail(messageId), files.ToArray());
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        var result = (await BodyAsync(response))["data"]!.AsObject();
        var itemId = Guid.Parse(result["actionItem"]!["id"]!.GetValue<string>());

        var reported = result["files"]!.AsArray().Select(f => f!.AsObject()).ToList();
        reported.Select(f => f["fileName"]!.GetValue<string>()).Should().Equal(files.Select(f => f.Name));
        string Reason(int i) => reported[i]["reason"]!.GetValue<string>();
        string Status(int i) => reported[i]["status"]!.GetValue<string>();

        Status(0).Should().Be("skipped"); Reason(0).Should().Be("File size exceeds the 10 MB limit.");
        Status(1).Should().Be("skipped"); Reason(1).Should().StartWith("File type '.txt' is not allowed.");
        Status(2).Should().Be("skipped"); Reason(2).Should().Be("File is empty.");
        Status(3).Should().Be("skipped"); Reason(3).Should().Be("Content type 'image/png' is not allowed.");
        for (var i = 4; i < 14; i++)
        {
            Status(i).Should().Be("attached", reported[i]["fileName"]!.GetValue<string>());
            reported[i]["documentId"].Should().NotBeNull();
            reported[i]["reason"].Should().BeNull();
        }
        Status(14).Should().Be("skipped");
        Reason(14).Should().StartWith("Maximum of 10 files per action item reached.");
        reported[4]["size"]!.GetValue<long>().Should().Be(64);

        var stored = await InDbAsync(db => db.Documents.AsNoTracking().Where(d => d.RelatedEntityId == itemId)
            .Select(d => new { d.Name, d.FileName, d.UploadedByUserId, d.RelatedEntityType }).ToListAsync());
        stored.Should().HaveCount(10).And.OnlyContain(d => d.UploadedByUserId == w.Member.UserId && d.RelatedEntityType == "ActionItem");
        stored.Should().Contain(d => d.Name == "part 01.pdf" && d.FileName == "part 01.pdf");

        // The upload route answers the same file with the same reason.
        var form = new MultipartFormDataContent
        {
            { new StringContent("ActionItem"), "entityType" },
            { new StringContent(itemId.ToString()), "entityId" },
            { new StringContent("notes.txt"), "name" },
        };
        var txt = new ByteArrayContent(Encoding.UTF8.GetBytes("notes"));
        txt.Headers.ContentType = new MediaTypeHeaderValue("text/plain");
        form.Add(txt, "file", "notes.txt");
        var upload = new HttpRequestMessage(HttpMethod.Post, "/api/documents") { Content = form };
        upload.Headers.Authorization = new AuthenticationHeaderValue("Bearer", w.Member.Token);
        var uploaded = await Client.SendAsync(upload);
        uploaded.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MessageAsync(uploaded)).Should().Be(Reason(1));
    }

    [Fact]
    public async Task A_creator_without_ActionItems_Edit_gets_the_record_and_each_file_skipped_with_the_reason()
    {
        var w = await BuildAsync();
        var messageId = MessageId(w, "vp");

        var response = await ConvertAsync("action-items", w.Vp, ItemBody(w.W1, w.Vp.UserId), Mail(messageId), Pdf("brief.pdf"));
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        var file = (await BodyAsync(response))["data"]!["files"]!.AsArray().Single()!.AsObject();
        file["status"]!.GetValue<string>().Should().Be("skipped");
        file["reason"]!.GetValue<string>().Should().Be("You need the ActionItems.Edit permission to add or remove these files.");
        (await LinksOfMessageAsync(messageId)).Should().ContainSingle();
    }

    // ── Description and kept text ────────────────────────────────────────────

    [Fact]
    public async Task The_description_is_cut_at_its_limit_and_the_whole_text_is_kept_on_the_link()
    {
        var w = await BuildAsync();
        var messageId = MessageId(w, "long");
        var paragraph = "<p>" + new string('d', 99) + "</p>\r\n";
        var html = string.Concat(Enumerable.Repeat(paragraph, 70));            // 7,000 characters of text once cleaned
        var longBody = new string('b', EmailConversionRules.BodyTextMaxLength + 10);

        var item = ItemBody(w.W1, w.Member.UserId, description: html);
        var web = await SendAsync(HttpMethod.Post, "/api/action-items", w.Member, item);
        web.StatusCode.Should().Be(HttpStatusCode.BadRequest, "the web route refuses a description over its limit");

        var response = await ConvertAsync("action-items", w.Member, item, Mail(messageId, html));
        response.StatusCode.Should().Be(HttpStatusCode.Created, await response.Content.ReadAsStringAsync());
        var result = (await BodyAsync(response))["data"]!.AsObject();
        result["descriptionCut"]!.GetValue<bool>().Should().BeTrue();
        result["emailTextCut"]!.GetValue<bool>().Should().BeFalse();
        var description = result["actionItem"]!["description"]!.GetValue<string>();
        description.Length.Should().BeLessThanOrEqualTo(5000);
        description.Should().EndWith(EmailConversionRules.DescriptionCutMarker).And.NotContain("<p>");

        var link = (await LinksOfMessageAsync(messageId)).Single();
        link.BodyText.Should().NotContain("<").And.StartWith(new string('d', 99) + "\n");
        link.BodyText!.Replace("\n", "").Length.Should().Be(70 * 99);

        var cut = await ConvertAsync("projects", w.WsAdmin,
            ProjectBody(w.W1, $"O-2 long {w.N}", w.WsAdmin.UserId, w.Member.UserId), Mail(MessageId(w, "longer"), longBody));
        cut.StatusCode.Should().Be(HttpStatusCode.Created, await cut.Content.ReadAsStringAsync());
        (await BodyAsync(cut))["data"]!["emailTextCut"]!.GetValue<bool>().Should().BeTrue();
        var kept = (await LinksOfMessageAsync(MessageId(w, "longer"))).Single().BodyText!;
        kept.Length.Should().Be(EmailConversionRules.BodyTextMaxLength);
        kept.Should().EndWith(EmailConversionRules.BodyTextCutMarker);
    }

    [Fact]
    public async Task Each_conversion_makes_one_link_and_the_links_route_lists_them()
    {
        var w = await BuildAsync();
        var messageId = MessageId(w, "twice");

        var first = await ConvertAsync("action-items", w.Member, ItemBody(w.W1, w.Member.UserId, title: "First"), Mail(messageId));
        var second = await ConvertAsync("projects", w.WsAdmin,
            ProjectBody(w.W1, $"O-2 twice {w.N}", w.WsAdmin.UserId, w.Member.UserId), Mail(messageId));
        first.StatusCode.Should().Be(HttpStatusCode.Created);
        second.StatusCode.Should().Be(HttpStatusCode.Created);

        (await LinksOfMessageAsync(messageId)).Should().HaveCount(2);
        var listed = await SendAsync(HttpMethod.Post, "/api/outlook-addin/links", w.WsAdmin, new { internetMessageId = messageId });
        listed.StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadAsync<List<EmailLinkRecordDto>>(listed)).Select(r => r.EntityType)
            .Should().BeEquivalentTo([EmailLinkEntityTypes.ActionItem, EmailLinkEntityTypes.Project]);
    }

    // ── The kept text: GET /api/email-links ──────────────────────────────────

    private Task<HttpResponseMessage> RecordLinksAsync(Session s, string type, Guid id) =>
        SendAsync(HttpMethod.Get, $"/api/email-links?entityType={type}&entityId={id}", s);

    [Fact]
    public async Task The_kept_text_is_read_only_by_someone_who_sees_the_record()
    {
        var w = await BuildAsync();
        var publicMail = MessageId(w, "read.public");
        var privateMail = MessageId(w, "read.private");

        var item = await ConvertAsync("action-items", w.Member, ItemBody(w.W1, w.Member.UserId), Mail(publicMail));
        var itemId = Guid.Parse((await BodyAsync(item))["data"]!["actionItem"]!["id"]!.GetValue<string>());
        var project = await ConvertAsync("projects", w.WsAdmin,
            ProjectBody(w.W1, $"O-2 read {w.N}", w.WsAdmin.UserId, w.Member.UserId), Mail(publicMail));
        var projectId = Guid.Parse((await BodyAsync(project))["data"]!["project"]!["id"]!.GetValue<string>());
        var secret = await ConvertAsync("action-items", w.PrivMember, ItemBody(w.W2, w.PrivMember.UserId), Mail(privateMail, "Secret text"));
        var secretId = Guid.Parse((await BodyAsync(secret))["data"]!["actionItem"]!["id"]!.GetValue<string>());
        Guid secretProjectId;
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var hidden = NewProject(w.W2, $"O-2 secret project {w.N}", w.PrivMember.UserId);
            db.Projects.Add(hidden);
            db.EmailLinks.Add(new EmailLink
            {
                InternetMessageId = privateMail, EntityType = EmailLinkEntityTypes.Project, EntityId = hidden.Id,
                CreatedByUserId = w.PrivMember.UserId, BodyText = "Secret project text",
            });
            await db.SaveChangesAsync();
            secretProjectId = hidden.Id;
        }

        // Whoever sees the record reads its e-mail, with the text and its creator.
        foreach (var reader in new[] { w.Member, w.Colleague, w.WsAdmin, w.Admin })
        {
            var r = await RecordLinksAsync(reader, "ActionItem", itemId);
            r.StatusCode.Should().Be(HttpStatusCode.OK);
            var link = (await ReadAsync<List<EmailLinkDetailDto>>(r)).Single();
            link.BodyText.Should().Be("Please review the attached budget.\n\nThanks");
            link.CreatedByUserId.Should().Be(w.Member.UserId);
            link.CreatedByName.Should().NotBeEmpty();
            link.Subject.Should().Be("Budget review");
        }
        (await RecordLinksAsync(w.Colleague, "project", projectId)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ReadAsync<List<EmailLinkDetailDto>>(await RecordLinksAsync(w.PrivMember, "ActionItem", secretId)))
            .Single().BodyText.Should().Be("Secret text");

        // Whoever the record's own GET does not answer gets the answer of a made-up id, word for word;
        // whoever it answers reads the e-mail too. A private workspace's record: its members only.
        var madeUp = await RecordLinksAsync(w.Admin, "ActionItem", Guid.NewGuid());
        madeUp.StatusCode.Should().Be(HttpStatusCode.NotFound);
        var notFound = await madeUp.Content.ReadAsStringAsync();
        foreach (var (reader, type, id) in new[]
                 {
                     (w.Admin, "ActionItem", secretId), (w.Outsider, "ActionItem", secretId), (w.Member, "ActionItem", secretId),
                     (w.Admin, "Project", secretProjectId), (w.Outsider, "Project", secretProjectId),
                     (w.Outsider, "ActionItem", itemId), (w.Outsider, "Project", projectId), (w.PrivMember, "Project", projectId),
                 })
        {
            var who = $"{reader.UserId} reading {type} {(id == secretId ? "secret" : id == itemId ? "item" : "project")}";
            var own = await SendAsync(HttpMethod.Get, type == "Project" ? $"/api/projects/{id}" : $"/api/action-items/{id}", reader);
            var r = await RecordLinksAsync(reader, type, id);
            if (own.StatusCode == HttpStatusCode.OK)
            {
                r.StatusCode.Should().Be(HttpStatusCode.OK, who);
                continue;
            }
            own.StatusCode.Should().Be(HttpStatusCode.NotFound, who);
            r.StatusCode.Should().Be(HttpStatusCode.NotFound, who);
            (await r.Content.ReadAsStringAsync()).Should().Be(notFound, who);
        }
        foreach (var reader in new[] { w.Admin, w.Outsider, w.Member })
        {
            (await RecordLinksAsync(reader, "ActionItem", secretId)).StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await RecordLinksAsync(reader, "Project", secretProjectId)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        }
        (await ReadAsync<List<EmailLinkDetailDto>>(await RecordLinksAsync(w.PrivMember, "Project", secretProjectId)))
            .Single().BodyText.Should().Be("Secret project text");

        // A deleted record is not found either.
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            (await db.ActionItems.FindAsync(itemId))!.IsDeleted = true;
            await db.SaveChangesAsync();
        }
        (await RecordLinksAsync(w.Member, "ActionItem", itemId)).StatusCode.Should().Be(HttpStatusCode.NotFound);

        // Unknown type 400; not signed in 401.
        var unknownType = await RecordLinksAsync(w.Member, "Milestone", projectId);
        unknownType.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MessageAsync(unknownType)).Should().Be(OutlookAddinService.EntityTypeMustBeKnown);
        (await SendAsync(HttpMethod.Get, $"/api/email-links?entityType=Project&entityId={projectId}", null))
            .StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }

    [Fact]
    public async Task The_kept_text_needs_the_record_types_read_permission()
    {
        var w = await BuildAsync();
        var messageId = MessageId(w, "perm");
        var item = await ConvertAsync("action-items", w.Member, ItemBody(w.W1, w.Colleague.UserId), Mail(messageId));
        var itemId = Guid.Parse((await BodyAsync(item))["data"]!["actionItem"]!["id"]!.GetValue<string>());

        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            db.UserPermissionOverrides.Add(new UserPermissionOverride
            {
                Id = Guid.NewGuid(), UserId = w.Colleague.UserId, UserDisplayName = w.Colleague.UserId,
                AreaId = PermissionCatalogSeeder.AreaActionItems, AreaName = "ActionItems",
                ActionId = PermissionCatalogSeeder.ActionView, ActionName = "View", IsGranted = false, IsActive = true,
                CreatedBy = "integration-test",
            });
            await db.SaveChangesAsync();
        }

        var refused = await RecordLinksAsync(w.Colleague, "ActionItem", itemId);
        refused.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await MessageAsync(refused)).Should().Be(OutlookAddinService.ActionItemsViewNeeded);
        // Answered before the record is looked at: the same for a made-up id.
        (await MessageAsync(await RecordLinksAsync(w.Colleague, "ActionItem", Guid.NewGuid())))
            .Should().Be(OutlookAddinService.ActionItemsViewNeeded);
    }
}
