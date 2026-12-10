using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using ActionTracker.Application.Features.DocumentAi;
using ActionTracker.Application.Features.DocumentAi.Interfaces;
using ActionTracker.Application.Features.Documents;
using ActionTracker.Application.Features.ProjectMeetings;
using ActionTracker.Application.Features.ProjectMeetings.Interfaces;
using ActionTracker.Application.Features.Projects;
using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using ActionTracker.Infrastructure.ProjectMeetings;
using ActionTracker.Tests.Unit.ProjectMeetings;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Serilog.Core;
using Serilog.Events;
using static ActionTracker.Tests.Unit.ProjectMeetings.MeetingTestKit;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// The MM-2 test host: the usual one with the scripted document service of <see cref="FakeExtractionClient"/>
/// (nothing leaves the process — no document reaches the ConverterAPI), the feature's settings as a
/// switch and a sink keeping every log event. The Testing environment records the extraction steps
/// (<see cref="RecordingMeetingExtractionQueue"/>); the tests run them.
/// </summary>
public sealed class ProjectMeetingFactory : ActionTrackerWebApplicationFactory
{
    public FakeExtractionClient Converter { get; } = new();
    public FakeDocumentAi DocumentAi { get; } = new();
    public ConcurrentQueue<LogEvent> Events { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IDocumentExtractionClient>();
            services.AddSingleton<IDocumentExtractionClient>(Converter);
            services.RemoveAll<IDocumentAiConfigService>();
            services.AddSingleton<IDocumentAiConfigService>(DocumentAi);
            services.AddSingleton<ILogEventSink>(new Sink(Events));
        });
    }

    private sealed class Sink(ConcurrentQueue<LogEvent> events) : ILogEventSink
    {
        public void Emit(LogEvent logEvent) => events.Enqueue(logEvent);
    }
}

/// <summary>
/// WO-2026-14 MM-2 through the real pipeline: who sees the meetings and who may import, retry and
/// remove (404 / 403, private workspace), the refusals (503, 400, 409, 429), 202 at once with the
/// work left to the job, the job's outcome (proposed actions only — no action item, nobody assigned,
/// only the uploader notified), the minutes file through <c>/api/documents</c> (read-only), and
/// nothing of a document in any log event.
/// </summary>
[Collection(DocumentAiLogCaptureCollection.Name)]
public class ProjectMeetingsIntegrationTests : ProjectPeopleIntegrationTestBase, IClassFixture<ProjectMeetingFactory>
{
    private readonly ProjectMeetingFactory _factory;
    private readonly RecordingMeetingExtractionQueue _queue;

    public ProjectMeetingsIntegrationTests(ProjectMeetingFactory factory) : base(factory)
    {
        _factory = factory;
        _queue = (RecordingMeetingExtractionQueue)factory.Services.GetRequiredService<IMeetingExtractionQueue>();

        // Every test starts from the same switch and an empty script.
        _queue.Drain();
        factory.DocumentAi.Enabled = true;
        factory.DocumentAi.ImportsPerHour = 10;
        factory.DocumentAi.MaxWaitMinutes = 30;
        factory.Converter.StartAnswers.Clear();
        factory.Converter.JobAnswers.Clear();
        factory.Converter.ResultAnswers.Clear();
        factory.Converter.ExtractAnswers.Clear();
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    private static string Url(Guid projectId) => $"/api/projects/{projectId}/meetings";

    private static byte[] Pdf(string marker) => Encoding.ASCII.GetBytes($"%PDF-1.4\n% {marker} {Guid.NewGuid():N}\n%%EOF\n");

    private static byte[] Docx(string marker) =>
        [0x50, 0x4B, 0x03, 0x04, .. Encoding.ASCII.GetBytes($"word/document.xml {marker} {Guid.NewGuid():N}")];

    private async Task<HttpResponseMessage> UploadAsync(
        Session as_, Guid projectId, byte[]? content, string fileName = "Board minutes.pdf",
        string contentType = "application/pdf", string? title = null, bool confirmDuplicate = false)
    {
        var form = new MultipartFormDataContent();
        if (content is not null)
        {
            var file = new ByteArrayContent(content);
            file.Headers.ContentType = new MediaTypeHeaderValue(contentType);
            form.Add(file, "file", fileName);
        }
        form.Add(new StringContent(title ?? string.Empty), "title");
        if (confirmDuplicate) form.Add(new StringContent("true"), "confirmDuplicate");

        var request = new HttpRequestMessage(HttpMethod.Post, Url(projectId)) { Content = form };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", as_.Token);
        return await Client.SendAsync(request);
    }

    private static async Task<JsonNode> BodyAsync(HttpResponseMessage r) =>
        JsonNode.Parse(await r.Content.ReadAsStringAsync())!;

    private static async Task<JsonNode> DataAsync(HttpResponseMessage r) => (await BodyAsync(r))["data"]!;

    private async Task<Guid> UploadedAsync(Session as_, Guid projectId, byte[]? content = null, string fileName = "Board minutes.pdf", string? title = null)
    {
        var r = await UploadAsync(as_, projectId, content ?? Pdf("minutes"), fileName, title: title);
        r.StatusCode.Should().Be(HttpStatusCode.Accepted, await r.Content.ReadAsStringAsync());
        return (Guid)(await DataAsync(r))["id"]!;
    }

    /// <summary>Runs the recorded extraction steps as Hangfire would — outside any request, nobody signed in.</summary>
    private async Task RunStepsAsync()
    {
        for (var round = 0; round < 20 && _queue.Count > 0; round++)
            foreach (var (meetingId, attempt, _) in _queue.Drain())
            {
                using var scope = Factory.Services.CreateScope();
                await scope.ServiceProvider.GetRequiredService<IMeetingExtractionJob>().RunAsync(meetingId, attempt);
            }
        _queue.Count.Should().Be(0, "the script ends every import");
    }

    private void ScriptSuccess(string data)
    {
        _factory.Converter.StartAnswers.Enqueue(() => ConverterResult<string>.Ok("job-int"));
        _factory.Converter.JobAnswers.Enqueue(() => ConverterResult<ConverterJob>.Ok(JobState("running", 1, 4)));
        _factory.Converter.JobAnswers.Enqueue(() => ConverterResult<ConverterJob>.Ok(JobState("done", 4, 4)));
        _factory.Converter.ResultAnswers.Enqueue(() => ConverterResult<ExtractionResult>.Ok(Result(data)));
    }

    private void ScriptStartFailure(ConverterFailureKind kind) =>
        _factory.Converter.StartAnswers.Enqueue(() => Fail<string>(kind, ConverterOperation.StartExtract, 401));

    private async Task<Guid> FailedMeetingAsync(Session as_, Guid projectId)
    {
        var id = await UploadedAsync(as_, projectId);
        ScriptStartFailure(ConverterFailureKind.Unauthorized);
        await RunStepsAsync();
        return id;
    }

    private async Task<Guid> ReadyMeetingAsync(Session as_, Guid projectId, string? data = null, byte[]? content = null)
    {
        var id = await UploadedAsync(as_, projectId, content);
        ScriptSuccess(data ?? MinutesJson(2));
        await RunStepsAsync();
        return id;
    }

    private async Task<JsonNode> MeetingAsync(Session as_, Guid projectId, Guid meetingId)
    {
        var r = await SendAsync(HttpMethod.Get, $"{Url(projectId)}/{meetingId}", as_);
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        return await DataAsync(r);
    }

    private async Task SetProjectStatusAsync(Guid projectId, ProjectStatus status)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var project = await db.Projects.IgnoreQueryFilters().SingleAsync(p => p.Id == projectId);
        project.Status = status;
        await db.SaveChangesAsync();
    }

    private async Task<T> InDbAsync<T>(Func<AppDbContext, Task<T>> read)
    {
        using var scope = Factory.Services.CreateScope();
        return await read(scope.ServiceProvider.GetRequiredService<AppDbContext>());
    }

    // ── Who sees, who writes ─────────────────────────────────────────────────

    [Fact]
    public async Task Someone_who_cannot_see_the_project_gets_404_on_every_route_like_for_a_made_up_project()
    {
        var w = await BuildWorldAsync(linkRole: AppRoles.ProjectManager);
        var failed = await FailedMeetingAsync(w.Lead, w.ProjectId);
        var madeUp = Guid.NewGuid();

        (await SendAsync(HttpMethod.Get, Url(w.ProjectId), null)).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        foreach (var (method, path) in new (HttpMethod, string)[]
                 {
                     (HttpMethod.Get, ""), (HttpMethod.Get, $"/{failed}"),
                     (HttpMethod.Post, $"/{failed}/retry"), (HttpMethod.Delete, $"/{failed}"),
                 })
        {
            var hidden = await SendAsync(method, Url(w.ProjectId) + path, w.Outsider);
            var unknown = await SendAsync(method, Url(madeUp) + path, w.Outsider);
            hidden.StatusCode.Should().Be(HttpStatusCode.NotFound, method + path);
            unknown.StatusCode.Should().Be(HttpStatusCode.NotFound, method + path);
            (await hidden.Content.ReadAsStringAsync()).Replace(w.ProjectId.ToString(), "{id}")
                .Should().Be((await unknown.Content.ReadAsStringAsync()).Replace(madeUp.ToString(), "{id}"), method + path);
        }

        var upload = await UploadAsync(w.Outsider, w.ProjectId, Pdf("outsider"));
        upload.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await InDbAsync(db => db.ProjectMeetings.IgnoreQueryFilters().CountAsync(m => m.ProjectId == w.ProjectId)))
            .Should().Be(1, "the outsider's upload stored nothing");

        // A meeting of another project, through this project's route.
        var siblingMeeting = await FailedMeetingAsync(w.WsAdmin, w.SiblingId);
        (await StatusAsync(HttpMethod.Get, $"{Url(w.ProjectId)}/{siblingMeeting}", w.Lead)).Should().Be(HttpStatusCode.NotFound);
        (await StatusAsync(HttpMethod.Delete, $"{Url(w.ProjectId)}/{siblingMeeting}", w.Lead)).Should().Be(HttpStatusCode.NotFound);
        (await StatusAsync(HttpMethod.Post, $"{Url(w.ProjectId)}/{siblingMeeting}/retry", w.WsAdmin)).Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Viewers_and_team_members_read_but_only_the_project_managers_write_and_only_the_uploader_retries()
    {
        var w = await BuildWorldAsync(linkRole: AppRoles.ProjectManager);   // so the policy lets them through to the rule
        var failed = await FailedMeetingAsync(w.Lead, w.ProjectId);

        foreach (var reader in new[] { w.Viewer, w.Sponsor, w.Team })
        {
            var list = await SendAsync(HttpMethod.Get, Url(w.ProjectId), reader);
            list.StatusCode.Should().Be(HttpStatusCode.OK);
            var data = await DataAsync(list);
            ((bool)data["canImport"]!).Should().BeFalse();
            data["closedReason"].Should().BeNull();
            ((bool)data["items"]![0]!["canRetry"]!).Should().BeFalse();
            ((bool)data["items"]![0]!["canDelete"]!).Should().BeFalse();
            (await StatusAsync(HttpMethod.Get, $"{Url(w.ProjectId)}/{failed}", reader)).Should().Be(HttpStatusCode.OK);

            var upload = await UploadAsync(reader, w.ProjectId, Pdf("reader"));
            upload.StatusCode.Should().Be(HttpStatusCode.Forbidden);
            (await StatusAsync(HttpMethod.Post, $"{Url(w.ProjectId)}/{failed}/retry", reader)).Should().Be(HttpStatusCode.Forbidden);
            (await StatusAsync(HttpMethod.Delete, $"{Url(w.ProjectId)}/{failed}", reader)).Should().Be(HttpStatusCode.Forbidden);
        }

        // Another manager: may import and remove, not retry someone else's import.
        var other = await DataAsync(await SendAsync(HttpMethod.Get, Url(w.ProjectId), w.AdditionalPm));
        ((bool)other["canImport"]!).Should().BeTrue();
        ((bool)other["items"]![0]!["canRetry"]!).Should().BeFalse();
        ((bool)other["items"]![0]!["canDelete"]!).Should().BeTrue();
        var retry = await SendAsync(HttpMethod.Post, $"{Url(w.ProjectId)}/{failed}/retry", w.AdditionalPm);
        retry.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await MessageAsync(retry)).Should().Be(ProjectMeetingRules.RetryUploaderOnlyMessage);

        var mine = await DataAsync(await SendAsync(HttpMethod.Get, Url(w.ProjectId), w.Lead));
        ((bool)mine["items"]![0]!["canRetry"]!).Should().BeTrue();

        (await InDbAsync(db => db.ProjectMeetings.IgnoreQueryFilters().CountAsync(m => m.ProjectId == w.ProjectId)))
            .Should().Be(1, "no refused upload stored a meeting");
        _queue.Count.Should().Be(0, "no refused request queued a step");
    }

    // ── Upload and the job ───────────────────────────────────────────────────

    [Fact]
    public async Task Upload_answers_202_at_once_and_the_job_proposes_actions_without_creating_assigning_or_notifying_anyone_else()
    {
        var w = await BuildWorldAsync();
        var startsBefore = _factory.Converter.StartCalls;
        var itemsBefore = await InDbAsync(db => db.ActionItems.IgnoreQueryFilters().CountAsync(i => i.ProjectId == w.ProjectId));

        var r = await UploadAsync(w.Lead, w.ProjectId, Pdf("happy"), "Board minutes 3.pdf");
        r.StatusCode.Should().Be(HttpStatusCode.Accepted);
        var created = await DataAsync(r);
        ((string)created["status"]!).Should().Be("processing");
        ((string)created["title"]!).Should().Be("Board minutes 3");
        ((string)created["fileName"]!).Should().Be("Board minutes 3.pdf");
        created["documentId"].Should().NotBeNull();
        ((JsonArray)created["actions"]!).Should().BeEmpty();
        var id = (Guid)created["id"]!;

        _factory.Converter.StartCalls.Should().Be(startsBefore, "nothing is sent during the request");
        _queue.Count.Should().Be(1);

        ScriptSuccess(MinutesJson(3));
        await RunStepsAsync();

        var sent = _factory.Converter.FilesSent.Last();
        sent.FileName.Should().Be("minutes.pdf", "the service gets a neutral file name");
        sent.Prompts.Should().BeSameAs(MeetingExtractionPrompts.Current);

        var meeting = await MeetingAsync(w.Lead, w.ProjectId, id);
        ((string)meeting["status"]!).Should().Be("readyForReview");
        ((string)meeting["title"]!).Should().Be("Board meeting 3", "the minutes' own title replaces the file name");
        ((string)meeting["meetingDate"]!).Should().Be("2026-11-20");
        ((int)meeting["proposedCount"]!).Should().Be(3);
        var actions = (JsonArray)meeting["actions"]!;
        actions.Should().HaveCount(3);
        foreach (var action in actions)
        {
            ((string)action!["state"]!).Should().Be("proposed");
            ((JsonArray)action["assigneeIds"]!).Should().BeEmpty("nobody is assigned from the minutes");
            ((string)action["extractedOwner"]!).Should().Be("Finance");
            ((string)action["plannedEnd"]!).Should().StartWith("2026-12-15");
        }
        ((string)actions[0]!["title"]!).Should().Be("Action number 1 <b>from</b> the minutes", "kept as text, never markup");

        (await InDbAsync(db => db.ActionItems.IgnoreQueryFilters().CountAsync(i => i.ProjectId == w.ProjectId)))
            .Should().Be(itemsBefore, "the import creates no action item");

        var people = new[] { w.Lead, w.AdditionalPm, w.Sponsor, w.Viewer, w.Team, w.WsAdmin, w.Outsider }.Select(s => s.UserId).ToList();
        var notes = await InDbAsync(db => db.AppNotifications.Where(n => people.Contains(n.UserId) && n.ActionType.StartsWith("MeetingMinutes")).ToListAsync());
        notes.Should().ContainSingle();
        notes[0].UserId.Should().Be(w.Lead.UserId);
        notes[0].ActionType.Should().Be("MeetingMinutesReady");
        notes[0].Url.Should().Be($"/projects/{w.ProjectId}?view=meetings&meeting={id}");
        _factory.Emails.Sent.Should().NotContain(e => e.RelatedEntityId == id || e.RelatedEntityId == w.ProjectId, "in-app only");
    }

    [Fact]
    public async Task A_title_given_at_upload_is_kept_and_a_Word_file_is_accepted()
    {
        var w = await BuildWorldAsync();
        var r = await UploadAsync(w.Lead, w.ProjectId, Docx("word"), "Minutes.docx",
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document", title: "  Steering   committee  ");
        r.StatusCode.Should().Be(HttpStatusCode.Accepted, await r.Content.ReadAsStringAsync());
        var id = (Guid)(await DataAsync(r))["id"]!;
        ((string)(await DataAsync(r))["title"]!).Should().Be("Steering committee");

        ScriptSuccess(MinutesJson(1));
        await RunStepsAsync();
        _factory.Converter.FilesSent.Last().FileName.Should().Be("minutes.docx");
        ((string)(await MeetingAsync(w.Lead, w.ProjectId, id))["title"]!).Should().Be("Steering committee");
    }

    [Fact]
    public async Task A_document_that_is_not_minutes_fails_with_the_reason_and_only_the_uploader_is_told()
    {
        var w = await BuildWorldAsync();
        var id = await UploadedAsync(w.AdditionalPm, w.ProjectId);
        ScriptSuccess(MinutesJson(2, typeId: 1));
        await RunStepsAsync();

        var meeting = await MeetingAsync(w.Lead, w.ProjectId, id);
        ((string)meeting["status"]!).Should().Be("failed");
        ((string)meeting["failureMessage"]!).Should().Be(ProjectMeetingRules.NotMinutesMessage);
        ((JsonArray)meeting["actions"]!).Should().BeEmpty();

        var notes = await InDbAsync(db => db.AppNotifications.Where(n => n.RelatedEntityId == w.ProjectId && n.ActionType.StartsWith("MeetingMinutes")).ToListAsync());
        notes.Should().ContainSingle(n => n.UserId == w.AdditionalPm.UserId && n.ActionType == "MeetingMinutesFailed");
    }

    // ── Refusals ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task While_the_feature_is_off_upload_and_retry_answer_503_and_reading_still_works()
    {
        var w = await BuildWorldAsync();
        var failed = await FailedMeetingAsync(w.Lead, w.ProjectId);
        _factory.DocumentAi.Enabled = false;

        var upload = await UploadAsync(w.Lead, w.ProjectId, Pdf("off"));
        upload.StatusCode.Should().Be(HttpStatusCode.ServiceUnavailable);
        (await MessageAsync(upload)).Should().Be(new DocumentAiUnavailableException().Message);
        (await StatusAsync(HttpMethod.Post, $"{Url(w.ProjectId)}/{failed}/retry", w.Lead)).Should().Be(HttpStatusCode.ServiceUnavailable);
        (await StatusAsync(HttpMethod.Get, Url(w.ProjectId), w.Lead)).Should().Be(HttpStatusCode.OK);
        (await StatusAsync(HttpMethod.Get, $"{Url(w.ProjectId)}/{failed}", w.Lead)).Should().Be(HttpStatusCode.OK);
        _queue.Count.Should().Be(0);
    }

    [Fact]
    public async Task The_file_rules_answer_400_with_the_reason_and_store_nothing()
    {
        var w = await BuildWorldAsync();
        var cases = new (byte[]? Content, string Name, string Type, string Message)[]
        {
            (null, "x.pdf", "application/pdf", ProjectMeetingRules.FileMissingMessage),
            (Array.Empty<byte>(), "empty.pdf", "application/pdf", ProjectMeetingRules.FileEmptyMessage),
            (Encoding.ASCII.GetBytes("plain text"), "minutes.txt", "text/plain", ProjectMeetingRules.FileTypeMessage),
            (Encoding.ASCII.GetBytes("%PDF-1.4"), "minutes.doc", "application/msword", ProjectMeetingRules.FileTypeMessage),
            (Encoding.ASCII.GetBytes("<html>not a pdf</html>"), "minutes.pdf", "application/pdf", ProjectMeetingRules.FileContentMessage),
            (Pdf("type"), "minutes.pdf", "text/html", ProjectMeetingRules.FileTypeMessage),
            (Encoding.ASCII.GetBytes("%PDF-1.4 in a docx"), "minutes.docx",
                "application/vnd.openxmlformats-officedocument.wordprocessingml.document", ProjectMeetingRules.FileContentMessage),
        };
        foreach (var (content, name, type, message) in cases)
        {
            var r = await UploadAsync(w.Lead, w.ProjectId, content, name, type);
            r.StatusCode.Should().Be(HttpStatusCode.BadRequest, name);
            (await MessageAsync(r)).Should().Be(message, name);
        }

        (await InDbAsync(db => db.ProjectMeetings.IgnoreQueryFilters().CountAsync(m => m.ProjectId == w.ProjectId))).Should().Be(0);
        _queue.Count.Should().Be(0);
    }

    [Fact]
    public async Task A_running_import_blocks_another_until_it_ends_and_the_same_file_needs_a_confirmation()
    {
        var w = await BuildWorldAsync();
        var file = Pdf("dup");
        var first = await UploadedAsync(w.Lead, w.ProjectId, file);

        var busy = await UploadAsync(w.AdditionalPm, w.ProjectId, Pdf("other"));
        busy.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await MessageAsync(busy)).Should().Be(ProjectMeetingRules.InProgressMessage);

        ScriptSuccess(MinutesJson(1));
        await RunStepsAsync();

        var again = await UploadAsync(w.AdditionalPm, w.ProjectId, file, "Renamed.pdf");
        again.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var dup = await BodyAsync(again);
        ((Guid)dup["data"]!["meetingId"]!).Should().Be(first);
        ((string)dup["data"]!["uploadedByName"]!).Should().NotBeNullOrWhiteSpace();
        ((string)dup["message"]!).Should().Contain((string)dup["data"]!["uploadedByName"]!);

        var confirmed = await UploadAsync(w.AdditionalPm, w.ProjectId, file, "Renamed.pdf", confirmDuplicate: true);
        confirmed.StatusCode.Should().Be(HttpStatusCode.Accepted);
        _queue.Drain().Should().ContainSingle();
    }

    [Fact]
    public async Task A_closed_project_refuses_import_and_retry_with_the_reason()
    {
        var w = await BuildWorldAsync();
        var failed = await FailedMeetingAsync(w.Lead, w.ProjectId);
        await SetProjectStatusAsync(w.ProjectId, ProjectStatus.Completed);

        var upload = await UploadAsync(w.Lead, w.ProjectId, Pdf("closed"));
        upload.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await MessageAsync(upload)).Should().Be(ProjectContentRules.ClosedReason(ProjectStatus.Completed));
        (await StatusAsync(HttpMethod.Post, $"{Url(w.ProjectId)}/{failed}/retry", w.Lead)).Should().Be(HttpStatusCode.Conflict);

        var list = await DataAsync(await SendAsync(HttpMethod.Get, Url(w.ProjectId), w.Lead));
        ((bool)list["canImport"]!).Should().BeFalse();
        ((string)list["closedReason"]!).Should().Be(ProjectContentRules.ClosedReason(ProjectStatus.Completed));
        ((bool)list["items"]![0]!["canRetry"]!).Should().BeFalse();

        // Removing stays possible for a manager.
        (await StatusAsync(HttpMethod.Delete, $"{Url(w.ProjectId)}/{failed}", w.Lead)).Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task The_hourly_limit_answers_429_with_Retry_After_and_a_retry_does_not_count_its_own_meeting_twice()
    {
        var w = await BuildWorldAsync();
        _factory.DocumentAi.ImportsPerHour = 1;

        var failed = await FailedMeetingAsync(w.Lead, w.ProjectId);

        var refused = await UploadAsync(w.Lead, w.ProjectId, Pdf("limit"));
        refused.StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        refused.Headers.RetryAfter!.Delta!.Value.TotalSeconds.Should().BeInRange(1, 3600);
        (await MessageAsync(refused)).Should().StartWith("You can import at most 1 minutes files an hour.");

        // Someone else's count is their own.
        (await UploadAsync(w.AdditionalPm, w.ProjectId, Pdf("other"))).StatusCode.Should().Be(HttpStatusCode.Accepted);
        ScriptStartFailure(ConverterFailureKind.Unauthorized);
        await RunStepsAsync();

        var retry = await SendAsync(HttpMethod.Post, $"{Url(w.ProjectId)}/{failed}/retry", w.Lead);
        retry.StatusCode.Should().Be(HttpStatusCode.Accepted, "the retried meeting is the one already counted");
        _queue.Drain().Should().ContainSingle().Which.Attempt.Should().Be(2);
    }

    // ── Retry, remove, stale ─────────────────────────────────────────────────

    [Fact]
    public async Task Retry_reads_the_stored_file_again_and_only_a_failed_import_can_be_retried()
    {
        var w = await BuildWorldAsync();
        var failed = await FailedMeetingAsync(w.Lead, w.ProjectId);
        var before = await MeetingAsync(w.Lead, w.ProjectId, failed);
        ((string)before["status"]!).Should().Be("failed");
        ((string)before["failureMessage"]!).Should().Be(ConverterMessages.For(ConverterFailureKind.Unauthorized));

        var retry = await SendAsync(HttpMethod.Post, $"{Url(w.ProjectId)}/{failed}/retry", w.Lead);
        retry.StatusCode.Should().Be(HttpStatusCode.Accepted);
        var processing = await DataAsync(retry);
        ((string)processing["status"]!).Should().Be("processing");
        processing["failureMessage"].Should().BeNull();

        var sentBefore = _factory.Converter.FilesSent.Count;
        ScriptSuccess(MinutesJson(2));
        await RunStepsAsync();
        _factory.Converter.FilesSent.Count.Should().Be(sentBefore + 1);
        ((string)(await MeetingAsync(w.Lead, w.ProjectId, failed))["status"]!).Should().Be("readyForReview");

        var again = await SendAsync(HttpMethod.Post, $"{Url(w.ProjectId)}/{failed}/retry", w.Lead);
        again.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await MessageAsync(again)).Should().Be(ProjectMeetingRules.RetryNotFailedMessage);
    }

    [Fact]
    public async Task An_uploader_who_no_longer_manages_the_project_cannot_retry()
    {
        var w = await BuildWorldAsync(linkRole: AppRoles.ProjectManager);
        var failed = await FailedMeetingAsync(w.AdditionalPm, w.ProjectId);

        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var member = await db.ProjectMembers.SingleAsync(m => m.ProjectId == w.ProjectId && m.UserId == w.AdditionalPm.UserId);
            member.Role = ProjectMemberRole.Viewer;
            await db.SaveChangesAsync();
        }

        var list = await DataAsync(await SendAsync(HttpMethod.Get, Url(w.ProjectId), w.AdditionalPm));
        ((bool)list["items"]![0]!["canRetry"]!).Should().BeFalse();
        (await StatusAsync(HttpMethod.Post, $"{Url(w.ProjectId)}/{failed}/retry", w.AdditionalPm)).Should().Be(HttpStatusCode.Forbidden);
        _queue.Count.Should().Be(0);
    }

    [Fact]
    public async Task Removing_a_meeting_does_not_give_its_import_back()
    {
        var w = await BuildWorldAsync();
        _factory.DocumentAi.ImportsPerHour = 1;
        var failed = await FailedMeetingAsync(w.Lead, w.ProjectId);
        (await StatusAsync(HttpMethod.Delete, $"{Url(w.ProjectId)}/{failed}", w.Lead)).Should().Be(HttpStatusCode.NoContent);

        (await UploadAsync(w.Lead, w.ProjectId, Pdf("after-remove"))).StatusCode.Should().Be(HttpStatusCode.TooManyRequests);
        _queue.Count.Should().Be(0);
    }

    [Fact]
    public async Task Removing_hides_the_meeting_and_its_file_and_frees_the_same_file_for_a_new_import()
    {
        var w = await BuildWorldAsync();
        var file = Pdf("remove");
        var id = await ReadyMeetingAsync(w.Lead, w.ProjectId, content: file);
        var docId = (Guid)(await MeetingAsync(w.Lead, w.ProjectId, id))["documentId"]!;

        (await StatusAsync(HttpMethod.Delete, $"{Url(w.ProjectId)}/{id}", w.AdditionalPm)).Should().Be(HttpStatusCode.NoContent);

        (await StatusAsync(HttpMethod.Get, $"{Url(w.ProjectId)}/{id}", w.Lead)).Should().Be(HttpStatusCode.NotFound);
        ((JsonArray)(await DataAsync(await SendAsync(HttpMethod.Get, Url(w.ProjectId), w.Lead)))["items"]!).Should().BeEmpty();
        (await StatusAsync(HttpMethod.Get, $"/api/documents/{docId}/download", w.Lead)).Should().Be(HttpStatusCode.NotFound);
        (await StatusAsync(HttpMethod.Delete, $"{Url(w.ProjectId)}/{id}", w.Lead)).Should().Be(HttpStatusCode.NotFound);

        var row = await InDbAsync(db => db.ProjectMeetings.IgnoreQueryFilters().AsNoTracking().SingleAsync(m => m.Id == id));
        row.IsDeleted.Should().BeTrue();
        row.DeletedByUserId.Should().Be(w.AdditionalPm.UserId);
        row.DeletedAt.Should().NotBeNull();

        (await UploadAsync(w.Lead, w.ProjectId, file)).StatusCode.Should().Be(HttpStatusCode.Accepted, "a removed meeting is no duplicate");
        _queue.Drain();
    }

    [Fact]
    public async Task An_import_still_processing_long_after_it_started_is_marked_failed_when_the_meetings_are_read()
    {
        var w = await BuildWorldAsync();
        var id = await UploadedAsync(w.Lead, w.ProjectId);
        _queue.Drain();   // the step never runs (the server stopped)

        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var m = await db.ProjectMeetings.IgnoreQueryFilters().SingleAsync(x => x.Id == id);
            m.AttemptStartedAt = DateTime.UtcNow - ProjectMeetingRules.StaleAfter - TimeSpan.FromMinutes(1);
            await db.SaveChangesAsync();
        }

        var list = await DataAsync(await SendAsync(HttpMethod.Get, Url(w.ProjectId), w.Viewer));
        ((string)list["items"]![0]!["status"]!).Should().Be("failed");
        ((string)list["items"]![0]!["failureMessage"]!).Should().Be(ProjectMeetingRules.FailureSentence(ProjectMeetingRules.Kinds.WaitExceeded));

        // The project is free again, and the uploader can retry.
        (await SendAsync(HttpMethod.Post, $"{Url(w.ProjectId)}/{id}/retry", w.Lead)).StatusCode.Should().Be(HttpStatusCode.Accepted);
        _queue.Drain();
    }

    // ── The minutes file through /api/documents ──────────────────────────────

    [Fact]
    public async Task The_minutes_file_is_read_only_through_the_documents_routes_and_hidden_like_its_meeting()
    {
        var w = await BuildWorldAsync();
        var content = Pdf("documents");
        var id = await UploadedAsync(w.Lead, w.ProjectId, content);
        _queue.Drain();

        var list = await SendAsync(HttpMethod.Get, $"/api/documents?entityType=ProjectMeeting&entityId={id}", w.Viewer);
        list.StatusCode.Should().Be(HttpStatusCode.OK);
        var files = (JsonArray)(await DataAsync(list));
        files.Should().ContainSingle();
        ((bool)files[0]!["canDelete"]!).Should().BeFalse();
        var docId = (Guid)files[0]!["id"]!;

        var own = (JsonArray)(await DataAsync(await SendAsync(HttpMethod.Get, $"/api/documents?entityType=ProjectMeeting&entityId={id}", w.Lead)));
        ((bool)own[0]!["canDelete"]!).Should().BeFalse("not even its uploader removes the file that was read");

        var download = await SendAsync(HttpMethod.Get, $"/api/documents/{docId}/download", w.Viewer);
        download.StatusCode.Should().Be(HttpStatusCode.OK);
        (await download.Content.ReadAsByteArrayAsync()).Should().Equal(content);

        var form = new MultipartFormDataContent
        {
            { new StringContent("ProjectMeeting"), "entityType" },
            { new StringContent(id.ToString()), "entityId" },
            { new StringContent("Another"), "name" },
        };
        var extra = new ByteArrayContent(Pdf("extra"));
        extra.Headers.ContentType = new MediaTypeHeaderValue("application/pdf");
        form.Add(extra, "file", "extra.pdf");
        var upload = new HttpRequestMessage(HttpMethod.Post, "/api/documents") { Content = form };
        upload.Headers.Authorization = new AuthenticationHeaderValue("Bearer", w.Lead.Token);
        var uploaded = await Client.SendAsync(upload);
        uploaded.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MessageAsync(uploaded)).Should().Be(DocumentEntityTypes.MeetingFileClosedMessage);

        var delete = await SendAsync(HttpMethod.Delete, $"/api/documents/{docId}", w.Lead);
        delete.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await MessageAsync(delete)).Should().Be(DocumentEntityTypes.MeetingFileClosedMessage);

        (await StatusAsync(HttpMethod.Get, $"/api/documents?entityType=ProjectMeeting&entityId={id}", w.Outsider)).Should().Be(HttpStatusCode.NotFound);
        (await StatusAsync(HttpMethod.Get, $"/api/documents/{docId}/download", w.Outsider)).Should().Be(HttpStatusCode.NotFound);
        (await InDbAsync(db => db.Documents.CountAsync(d => d.RelatedEntityId == id))).Should().Be(1);
    }

    // ── Logs ─────────────────────────────────────────────────────────────────

    [Fact]
    public async Task No_log_event_carries_anything_of_the_document_or_the_key()
    {
        var w = await BuildWorldAsync();
        const string uploadTitle = "LOGMARK-title-7c1d";
        const string fileName = "LOGMARK-file-3a9e.pdf";
        const string fileText = "LOGMARK-content-55b0";
        const string minutesTitle = "LOGMARK-minutes-0f42";
        const string actionText = "LOGMARK-action-c6e1";
        _factory.Events.Clear();

        var ok = await UploadAsync(w.Lead, w.ProjectId, Pdf(fileText), fileName, title: uploadTitle);
        ok.StatusCode.Should().Be(HttpStatusCode.Accepted);
        ScriptSuccess(MinutesJson(2, title: minutesTitle).Replace("Action number", actionText));
        await RunStepsAsync();

        var refused = await UploadAsync(w.Lead, w.ProjectId, Encoding.ASCII.GetBytes(fileText), "LOGMARK-bad-1e2f.txt", "text/plain", title: uploadTitle);
        refused.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var notMinutes = await UploadedAsync(w.Lead, w.ProjectId, Pdf(fileText), fileName, uploadTitle);
        ScriptSuccess(MinutesJson(1, title: minutesTitle, typeId: 1));
        await RunStepsAsync();

        var lines = _factory.Events.Select(e =>
            e.RenderMessage() + " " + string.Join(" ", e.Properties.Values.Select(v => v.ToString())) + " " + e.Exception)
            .ToList();
        lines.Should().NotBeEmpty();
        lines.Should().Contain(l => l.Contains(notMinutes.ToString()), "the ids are logged");
        foreach (var marker in new[] { "LOGMARK", "fake-key-for-tests", "Finance" })
            lines.Should().NotContain(l => l.Contains(marker, StringComparison.OrdinalIgnoreCase), marker);
    }
}
