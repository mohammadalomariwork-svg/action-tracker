using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using ActionTracker.API.Converters;
using ActionTracker.Application.Features.Projects.DTOs;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// WO-2026-14 MM-5: <c>meetingCount</c> on <c>GET /api/projects/{id}</c> only — the live meetings the caller sees,
/// through the meeting's own query filter (its soft delete, the project's private-workspace clause) — so the project
/// page needs no meeting-list request to decide whether to offer the Meetings view. Every other answer (the lists,
/// My Projects, the POST / PUT answers) leaves it out, and every other field of the GET answer is written as before.
/// The world is P-2's private workspace: the lead, an additional PM, a sponsor, a viewer and a team member reach the
/// project only through their project role; its sibling is seen by the workspace admin alone.
/// </summary>
[Collection(DocumentAiLogCaptureCollection.Name)]
public class ProjectMeetingCountIntegrationTests : ProjectPeopleIntegrationTestBase, IClassFixture<ProjectMeetingFactory>
{
    public ProjectMeetingCountIntegrationTests(ProjectMeetingFactory factory) : base(factory)
    {
        factory.DocumentAi.Enabled = false;
    }

    /// <summary>The API's JSON options (Program.cs <c>AddJsonOptions</c>).</summary>
    private static readonly JsonSerializerOptions ApiJson = BuildApiJson();

    private static JsonSerializerOptions BuildApiJson()
    {
        var o = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        };
        o.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        o.Converters.Add(new UtcDateTimeJsonConverter());
        o.Converters.Add(new UtcNullableDateTimeJsonConverter());
        return o;
    }

    private async Task AddMeetingsAsync(Guid projectId, string uploader, int live, int removed)
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        for (var i = 0; i < live + removed; i++)
        {
            db.ProjectMeetings.Add(new ProjectMeeting
            {
                Id = Guid.NewGuid(), ProjectId = projectId, Title = $"MM-5 meeting {i}", FileSha256 = Guid.NewGuid().ToString("N"),
                PromptVersion = "committee-sample-2026-12", UploadedByUserId = uploader,
                Status = i % 2 == 0 ? ProjectMeetingStatus.ReadyForReview : ProjectMeetingStatus.Failed,
                IsDeleted = i >= live, DeletedAt = i >= live ? DateTime.UtcNow : null,
            });
        }
        await db.SaveChangesAsync();
    }

    private async Task<(HttpStatusCode Status, string Body)> GetAsync(string url, Session as_)
    {
        var r = await SendAsync(HttpMethod.Get, url, as_);
        return (r.StatusCode, await r.Content.ReadAsStringAsync());
    }

    private static JsonObject Data(string body) => JsonNode.Parse(body)!["data"]!.AsObject();

    [Fact]
    public async Task Get_by_id_counts_the_live_meetings_the_caller_sees()
    {
        var w = await BuildWorldAsync();
        await AddMeetingsAsync(w.ProjectId, w.Lead.UserId, live: 2, removed: 1);
        await AddMeetingsAsync(w.SiblingId, w.WsAdmin.UserId, live: 3, removed: 0);

        // Through a project role in a private workspace, and at workspace level: the removed meeting is not counted.
        foreach (var s in new[] { w.Lead, w.AdditionalPm, w.Sponsor, w.Viewer, w.Team, w.WsAdmin })
        {
            var (status, body) = await GetAsync($"/api/projects/{w.ProjectId}", s);
            status.Should().Be(HttpStatusCode.OK, body);
            Data(body)["meetingCount"]!.GetValue<int>().Should().Be(2);
        }

        // The sibling: its own meetings only, for the one who sees it; hidden from the project's people (404 as before).
        var sibling = await GetAsync($"/api/projects/{w.SiblingId}", w.WsAdmin);
        Data(sibling.Body)["meetingCount"]!.GetValue<int>().Should().Be(3);
        (await GetAsync($"/api/projects/{w.SiblingId}", w.Lead)).Status.Should().Be(HttpStatusCode.NotFound);
        var outsider = await GetAsync($"/api/projects/{w.ProjectId}", w.Outsider);
        outsider.Status.Should().Be(HttpStatusCode.NotFound);
        outsider.Body.Should().NotContain("meetingCount");
    }

    [Fact]
    public async Task A_project_without_meetings_answers_zero()
    {
        var w = await BuildWorldAsync(isPrivate: false);
        var (status, body) = await GetAsync($"/api/projects/{w.ProjectId}", w.Lead);
        status.Should().Be(HttpStatusCode.OK);
        Data(body)["meetingCount"]!.GetValue<int>().Should().Be(0);
    }

    [Fact]
    public async Task Lists_and_write_answers_carry_no_meeting_count()
    {
        var w = await BuildWorldAsync();
        await AddMeetingsAsync(w.ProjectId, w.Lead.UserId, live: 2, removed: 0);

        foreach (var (url, s) in new[]
                 {
                     ($"/api/projects?workspaceId={w.WorkspaceId}&pageSize=100", w.WsAdmin),
                     ("/api/projects?mine=true&pageSize=100", w.Lead),
                 })
        {
            var (status, body) = await GetAsync(url, s);
            status.Should().Be(HttpStatusCode.OK, body);
            body.Should().Contain(w.ProjectId.ToString());
            body.Should().NotContain("meetingCount", url);
        }

        var put = await SendAsync(HttpMethod.Put, $"/api/projects/{w.ProjectId}", w.Lead, ProjectPut(w, "MM-5 renamed"));
        var putBody = await put.Content.ReadAsStringAsync();
        put.StatusCode.Should().Be(HttpStatusCode.OK, putBody);
        putBody.Should().NotContain("meetingCount");
    }

    [Fact]
    public async Task Every_other_field_of_the_answer_is_written_as_before()
    {
        var w = await BuildWorldAsync();
        await AddMeetingsAsync(w.ProjectId, w.Lead.UserId, live: 2, removed: 1);

        var (_, body) = await GetAsync($"/api/projects/{w.ProjectId}", w.Lead);
        var data = Data(body).ToJsonString();

        // The count is the last property, and the answer without it is the DTO as it is written without one.
        data.Should().EndWith(",\"meetingCount\":2}");
        var withoutCount = data[..^",\"meetingCount\":2}".Length] + "}";
        var dto = JsonSerializer.Deserialize<ProjectResponseDto>(data, ApiJson)!;
        dto.MeetingCount.Should().Be(2);
        dto.MeetingCount = null;
        JsonSerializer.Serialize(dto, ApiJson).Should().Be(withoutCount);
    }
}
