using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ActionTracker.API.Extensions;
using ActionTracker.Application.Features.OutlookAddin;
using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Entities;
using ActionTracker.Infrastructure.Data;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Serilog.Core;
using Serilog.Events;

namespace ActionTracker.Tests.Integration;

/// <summary>The O-6 host: the usual test host plus a Serilog sink that keeps every log event.</summary>
public sealed class OutlookAddinLogCaptureFactory : ActionTrackerWebApplicationFactory
{
    public CapturingSink Sink { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        // Program.cs reads sinks from the container (ReadFrom.Services).
        builder.ConfigureServices(services => services.AddSingleton<ILogEventSink>(Sink));
    }

    public sealed class CapturingSink : ILogEventSink
    {
        public ConcurrentQueue<LogEvent> Events { get; } = new();
        public void Emit(LogEvent logEvent) => Events.Enqueue(logEvent);
    }
}

/// <summary>
/// The API's <c>UseSerilog</c> writes through the static <c>Log.Logger</c>, which the last test host
/// started replaces — so a host's events can land in another host's sinks while classes run in
/// parallel. The log-capturing class therefore runs on its own.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class OutlookAddinLogCaptureCollection
{
    public const string Name = "Outlook add-in log capture (not parallel)";
}

/// <summary>
/// WO-2026-13 O-6 through the real pipeline: the convert routes' rate limit (owner decision 2 — 30 per
/// user per 10 minutes, both routes together, 429 with the reason and <c>Retry-After</c>, nothing
/// created; other users and the reads are not limited; requests refused by the permission policies do
/// not count) and the one structured log line per conversion, with nothing of the e-mail in any log
/// event the request writes.
/// </summary>
[Collection(OutlookAddinLogCaptureCollection.Name)]
public class OutlookAddinHardeningIntegrationTests : ProjectPeopleIntegrationTestBase, IClassFixture<OutlookAddinLogCaptureFactory>
{
    private readonly OutlookAddinLogCaptureFactory _factory;

    public OutlookAddinHardeningIntegrationTests(OutlookAddinLogCaptureFactory factory) : base(factory) => _factory = factory;

    private sealed record FilePart(string Name, string ContentType, byte[] Content);

    private static FilePart Pdf(string name) =>
        new(name, "application/pdf", Encoding.ASCII.GetBytes("%PDF-1.4\n% O-6 test\n%%EOF\n"));

    private async Task<HttpResponseMessage> ConvertRawAsync(string route, Session s, string? payload, params FilePart[] files)
    {
        var form = new MultipartFormDataContent();
        // A stray part keeps "no payload" readable as a form (the route then answers 400).
        form.Add(payload is null ? new StringContent("x") : new StringContent(payload, Encoding.UTF8), payload is null ? "other" : "payload");
        foreach (var f in files)
        {
            var part = new ByteArrayContent(f.Content);
            part.Headers.ContentType = new MediaTypeHeaderValue(f.ContentType);
            form.Add(part, "files", f.Name);
        }
        var request = new HttpRequestMessage(HttpMethod.Post, $"/api/outlook-addin/{route}") { Content = form };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", s.Token);
        return await Client.SendAsync(request);
    }

    private sealed record Mail(string MessageId, string Conversation, string Subject, string SenderName, string SenderEmail, string Body);

    private static Mail NewMail(string n) => new(
        $"<o6.secret-id.{n}@mail.invalid>", $"o6-secret-conversation-{n}", $"O6 secret subject {n}",
        $"O6 Secret Sender {n}", $"o6.secret.sender.{n}@mail.invalid", $"O6 secret body text {n}");

    private static string Payload(object body, Mail mail, string? client)
    {
        var node = JsonSerializer.SerializeToNode(body, JsonOptions)!.AsObject();
        node["email"] = new JsonObject
        {
            ["internetMessageId"] = mail.MessageId, ["conversationId"] = mail.Conversation, ["subject"] = mail.Subject,
            ["senderName"] = mail.SenderName, ["senderEmail"] = mail.SenderEmail, ["receivedAt"] = "2026-12-01T08:00:00Z",
            ["bodyText"] = mail.Body,
        };
        if (client is not null) node["client"] = client;
        return node.ToJsonString();
    }

    private static object ItemBody(Guid ws, string assignee, string title) => new
    {
        title, description = "From an e-mail", workspaceId = ws, assigneeIds = new[] { assignee }, priority = "medium",
        startDate = Start, dueDate = End,
    };

    private async Task<Guid> WorkspaceWithPmListAsync(string title, Session admin)
    {
        var ws = await AddWorkspaceAsync(title, [admin.UserId], []);
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.WorkspaceProjectManagers.Add(new WorkspaceProjectManager { WorkspaceId = ws, UserId = admin.UserId, UserName = admin.UserId });
        await db.SaveChangesAsync();
        return ws;
    }

    private async Task<int> LinksCountAsync(Session s, string messageId)
    {
        var r = await SendAsync(HttpMethod.Post, "/api/outlook-addin/links", s, new { internetMessageId = messageId });
        r.StatusCode.Should().Be(HttpStatusCode.OK);
        return JsonNode.Parse(await r.Content.ReadAsStringAsync())!["data"]!.AsArray().Count;
    }

    // ── Rate limit (owner decision 2) ─────────────────────────────────────────

    [Fact]
    public async Task The_convert_routes_take_30_requests_per_user_in_10_minutes_together_then_answer_429()
    {
        var n = Guid.NewGuid().ToString("N")[..8];
        var heavy = await SignInAsync($"o6.heavy.{n}", AppRoles.ProjectManager);
        var other = await SignInAsync($"o6.other.{n}", AppRoles.ProjectManager);
        var ws = await WorkspaceWithPmListAsync($"O-6 limit {n}", heavy);

        // 30 requests over both routes. Each is refused by the route itself (no payload: 400) — and counts.
        for (var i = 0; i < 20; i++)
            (await ConvertRawAsync("action-items", heavy, null)).StatusCode.Should().Be(HttpStatusCode.BadRequest, $"request {i + 1}");
        for (var i = 0; i < 10; i++)
            (await ConvertRawAsync("projects", heavy, null)).StatusCode.Should().Be(HttpStatusCode.BadRequest, $"request {21 + i}");

        // The 31st on either route: 429 with the reason and Retry-After — and a valid conversion creates nothing.
        var limited = await ConvertRawAsync("action-items", heavy, null);
        limited.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        (await MessageAsync(limited)).Should().Be(OutlookAddinRateLimiting.TooManyMessage);
        var retryAfter = int.Parse(limited.Headers.GetValues("Retry-After").Single());
        retryAfter.Should().BeInRange(1, 600);
        (await ConvertRawAsync("projects", heavy, null)).StatusCode.Should().Be(HttpStatusCode.TooManyRequests);

        var mail = NewMail(n);
        var valid = await ConvertRawAsync("action-items", heavy, Payload(ItemBody(ws, heavy.UserId, $"O-6 limited {n}"), mail, "PC"));
        valid.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        (await LinksCountAsync(heavy, mail.MessageId)).Should().Be(0, "a limited request creates nothing");

        // Another user has a bucket of their own; the reads are not limited.
        var otherOk = await ConvertRawAsync("action-items", other, Payload(ItemBody(ws, other.UserId, $"O-6 other {n}"), NewMail(n + "b"), null));
        otherOk.StatusCode.Should().NotBe(HttpStatusCode.TooManyRequests);
        (await StatusAsync(HttpMethod.Get, "/api/outlook-addin/context", heavy)).Should().Be(HttpStatusCode.OK);
        (await StatusAsync(HttpMethod.Get, "/api/outlook-addin/targets/workspaces?for=actionItem", heavy)).Should().Be(HttpStatusCode.OK);
        (await LinksCountAsync(heavy, mail.MessageId)).Should().Be(0);
    }

    [Fact]
    public async Task Requests_refused_by_the_permission_policies_do_not_count()
    {
        var n = Guid.NewGuid().ToString("N")[..8];
        var member = await SignInAsync($"o6.member.{n}", AppRoles.TeamMember);   // ActionItems.Create, no Projects.Create

        for (var i = 0; i < 35; i++)
            (await ConvertRawAsync("projects", member, null)).StatusCode.Should().Be(HttpStatusCode.Forbidden, $"request {i + 1}");
        // Still the whole allowance on the route the person may use.
        for (var i = 0; i < 30; i++)
            (await ConvertRawAsync("action-items", member, null)).StatusCode.Should().Be(HttpStatusCode.BadRequest, $"request {i + 1}");
        (await ConvertRawAsync("action-items", member, null)).StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
    }

    // ── One log line per conversion, nothing of the e-mail ────────────────────

    private List<LogEvent> EventsSince(int mark) => _factory.Sink.Events.Skip(mark).ToList();

    /// <summary>The conversion lines of one user — the other tests of this class convert in the same host.</summary>
    private static List<LogEvent> ConversionLines(IEnumerable<LogEvent> events, string userId) =>
        events.Where(e => e.MessageTemplate.Text == ConversionLogRules.Template && Equals(Scalar(e, "UserId"), userId)).ToList();

    private static object? Scalar(LogEvent e, string name) =>
        e.Properties.TryGetValue(name, out var v) && v is ScalarValue s ? s.Value : null;

    /// <summary>Everything a log event could carry, as text: the rendered line, every property, the exception.</summary>
    private static string Everything(LogEvent e) =>
        e.RenderMessage() + " " + string.Join(" ", e.Properties.Select(p => p.Key + "=" + p.Value)) + " " + e.Exception;

    private static void NothingOfTheMail(IEnumerable<LogEvent> events, Mail mail, params string[] fileNames)
    {
        foreach (var e in events)
        {
            var text = Everything(e);
            foreach (var secret in new[] { mail.MessageId, mail.Conversation, mail.Subject, mail.SenderName, mail.SenderEmail, mail.Body }.Concat(fileNames))
                text.Should().NotContain(secret, $"log event \"{e.MessageTemplate.Text}\" must carry nothing of the e-mail");
        }
    }

    [Fact]
    public async Task Each_conversion_writes_one_structured_line_without_anything_of_the_e_mail()
    {
        var n = Guid.NewGuid().ToString("N")[..8];
        var pm = await SignInAsync($"o6.pm.{n}", AppRoles.ProjectManager);
        var ws = await WorkspaceWithPmListAsync($"O-6 log {n}", pm);

        // An action item with two files (one attached, one skipped) from the new Outlook (OfficeOnline).
        var mail = NewMail(n);
        var mark = _factory.Sink.Events.Count;
        var item = await ConvertRawAsync("action-items", pm, Payload(ItemBody(ws, pm.UserId, $"O-6 item {n}"), mail, "officeonline"),
            Pdf($"o6-secret-file-{n}.pdf"), new FilePart($"o6-secret-note-{n}.txt", "text/plain", Encoding.UTF8.GetBytes("x")));
        item.StatusCode.Should().Be(HttpStatusCode.Created);
        var itemId = JsonNode.Parse(await item.Content.ReadAsStringAsync())!["data"]!["actionItem"]!["id"]!.GetValue<string>();

        var events = EventsSince(mark);
        var line = ConversionLines(events, pm.UserId).Should().ContainSingle().Subject;
        line.Level.Should().Be(LogEventLevel.Information);
        Scalar(line, "SourceContext").Should().Be("ActionTracker.API.Controllers.OutlookAddinController");
        Scalar(line, "UserId").Should().Be(pm.UserId);
        Scalar(line, "EntityType").Should().Be("ActionItem");
        Scalar(line, "EntityId")!.ToString().Should().Be(itemId);
        Scalar(line, "FilesAttached").Should().Be(1);
        Scalar(line, "FilesSkipped").Should().Be(1);
        Scalar(line, "Client").Should().Be("OfficeOnline");
        NothingOfTheMail(events, mail, $"o6-secret-file-{n}.pdf", $"o6-secret-note-{n}.txt");

        // A project with one file (always skipped — AM-3); a client the server does not know is logged as unknown.
        var projectMail = NewMail(n + "p");
        mark = _factory.Sink.Events.Count;
        var project = await ConvertRawAsync("projects", pm, Payload(new
        {
            name = $"O-6 project {n}", description = "From an e-mail", workspaceId = ws, projectType = "operational", priority = "medium",
            projectManagerUserId = pm.UserId, sponsorUserIds = new[] { pm.UserId }, plannedStartDate = Start, plannedEndDate = End,
        }, projectMail, "Outlook <script>"), Pdf($"o6-secret-plan-{n}.pdf"));
        project.StatusCode.Should().Be(HttpStatusCode.Created);
        var projectId = JsonNode.Parse(await project.Content.ReadAsStringAsync())!["data"]!["project"]!["id"]!.GetValue<string>();

        events = EventsSince(mark);
        line = ConversionLines(events, pm.UserId).Should().ContainSingle().Subject;
        Scalar(line, "EntityType").Should().Be("Project");
        Scalar(line, "EntityId")!.ToString().Should().Be(projectId);
        Scalar(line, "FilesAttached").Should().Be(0);
        Scalar(line, "FilesSkipped").Should().Be(1);
        Scalar(line, "Client").Should().Be(ConversionLogRules.UnknownClient);
        NothingOfTheMail(events, projectMail, $"o6-secret-plan-{n}.pdf");
        Everything(line).Should().NotContain("<script>");

        // A refused conversion writes no conversion line — and still nothing of the e-mail.
        var refusedMail = NewMail(n + "r");
        mark = _factory.Sink.Events.Count;
        var refused = await ConvertRawAsync("action-items", pm, Payload(ItemBody(ws, pm.UserId, ""), refusedMail, "PC"));
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        events = EventsSince(mark);
        ConversionLines(events, pm.UserId).Should().BeEmpty();
        NothingOfTheMail(events, refusedMail);
    }
}
