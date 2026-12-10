using System.Net;
using System.Text.Json;
using ActionTracker.Application.Features.Dashboards.DTOs;
using ActionTracker.Application.Features.Dashboards.Widgets;
using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// WO-2026-15 DB-3 through the real pipeline: <c>PUT</c> / <c>DELETE /api/dashboards/{id}/my-layout</c> need
/// Dashboard.View; a dashboard that is not the caller's is 404; an id of a widget not shown to the caller is answered
/// byte for byte like a made-up one; the order reaches <c>/mine</c>, <c>/{id}</c> and <c>/{id}/data</c>, while every
/// widget's figures stay exactly what they were.
/// </summary>
public class DashboardMyLayoutIntegrationTests : DashboardsIntegrationTestBase, IClassFixture<ActionTrackerWebApplicationFactory>
{
    public DashboardMyLayoutIntegrationTests(ActionTrackerWebApplicationFactory factory) : base(factory) { }

    private async Task<(Session Team, Guid Board, Guid[] Widgets)> BoardAsync(string n)
    {
        var team = await SignInAsync($"db3.team.{n}", AppRoles.TeamMember);
        var board = await SeedDashboardAsync($"DB3 board {n}",
            assignments: [(DashboardTargetType.User, team.UserId)],
            widgets: ["actions.status", "actions.by-priority", "actions.by-due"]);
        var widgets = (await ReadAsync<DashboardViewDto>(await SendAsync(HttpMethod.Get, $"/api/dashboards/{board}", team)))
            .Widgets.Select(w => w.Id).ToArray();
        return (team, board, widgets);
    }

    private static async Task<string> BodyAsync(HttpResponseMessage response)
    {
        response.StatusCode.Should().Be(HttpStatusCode.OK, await response.Content.ReadAsStringAsync());
        return await response.Content.ReadAsStringAsync();
    }

    [Fact]
    public async Task The_order_reaches_mine_the_dashboard_and_its_data_and_reset_brings_back_the_answer_of_before()
    {
        var (team, board, w) = await BoardAsync(Unique());
        var getBefore = await BodyAsync(await SendAsync(HttpMethod.Get, $"/api/dashboards/{board}", team));
        getBefore.Should().NotContain("ownOrder");

        var saved = await SendAsync(HttpMethod.Put, $"/api/dashboards/{board}/my-layout", team, new { widgetIds = new[] { w[2], w[0], w[1] } });
        var savedBody = await BodyAsync(saved);
        savedBody.Should().Contain("\"ownOrder\":true");

        (await ReadAsync<DashboardViewDto>(await SendAsync(HttpMethod.Get, $"/api/dashboards/{board}", team)))
            .Widgets.Select(x => x.Id).Should().Equal(w[2], w[0], w[1]);
        (await ReadAsync<List<DashboardViewDto>>(await SendAsync(HttpMethod.Get, "/api/dashboards/mine", team)))
            .Single(d => d.Id == board).Widgets.Select(x => x.Id).Should().Equal(w[2], w[0], w[1]);
        (await ReadAsync<DashboardDataDto>(await SendAsync(HttpMethod.Get, $"/api/dashboards/{board}/data", team)))
            .Widgets.Select(x => x.WidgetId).Should().Equal(w[2], w[0], w[1]);

        var reset = await BodyAsync(await SendAsync(HttpMethod.Delete, $"/api/dashboards/{board}/my-layout", team));
        reset.Should().Be(getBefore);
        (await BodyAsync(await SendAsync(HttpMethod.Get, $"/api/dashboards/{board}", team))).Should().Be(getBefore);
    }

    [Fact]
    public async Task Every_widgets_figures_are_the_same_in_the_users_order()
    {
        var (team, board, w) = await BoardAsync(Unique());
        static Dictionary<Guid, string> ByWidget(JsonElement data) => data.GetProperty("data").GetProperty("widgets").EnumerateArray()
            .ToDictionary(x => x.GetProperty("widgetId").GetGuid(), x => x.GetRawText());

        using var before = JsonDocument.Parse(await BodyAsync(await SendAsync(HttpMethod.Get, $"/api/dashboards/{board}/data", team)));
        await BodyAsync(await SendAsync(HttpMethod.Put, $"/api/dashboards/{board}/my-layout", team, new { widgetIds = new[] { w[1], w[2], w[0] } }));
        using var after = JsonDocument.Parse(await BodyAsync(await SendAsync(HttpMethod.Get, $"/api/dashboards/{board}/data", team)));

        ByWidget(after.RootElement).Should().BeEquivalentTo(ByWidget(before.RootElement));
        after.RootElement.GetProperty("data").GetProperty("workspaces").GetRawText()
            .Should().Be(before.RootElement.GetProperty("data").GetProperty("workspaces").GetRawText());
        foreach (var id in w)
            (await BodyAsync(await SendAsync(HttpMethod.Get, $"/api/dashboards/{board}/widgets/{id}/data", team)))
                .Should().Contain(id.ToString());
    }

    [Fact]
    public async Task An_id_not_shown_to_the_caller_is_answered_byte_for_byte_like_a_made_up_one_and_never_stored()
    {
        var n = Unique();
        var (team, board, w) = await BoardAsync(n);
        var other = await SignInAsync($"db3.other.{n}", AppRoles.TeamMember);
        Guid forOther, ofOtherBoard;
        using (var scope = Factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            forOther = Guid.NewGuid();
            db.DashboardWidgets.Add(new DashboardWidget
            {
                Id = forOther, DashboardId = board, WidgetKey = "actions.by-age", SortOrder = 9, ColSpan = 1, ConfigJson = "{}", CreatedAt = DateTime.UtcNow,
            });
            db.DashboardWidgetAudiences.Add(new DashboardWidgetAudience
            {
                Id = Guid.NewGuid(), DashboardWidgetId = forOther, TargetType = DashboardTargetType.User, TargetId = other.UserId,
            });
            await db.SaveChangesAsync();
        }
        var otherBoard = await SeedDashboardAsync($"DB3 other {n}", assignments: [(DashboardTargetType.User, other.UserId)], widgets: ["actions.status"]);
        using (var scope = Factory.Services.CreateScope())
            ofOtherBoard = await scope.ServiceProvider.GetRequiredService<AppDbContext>().DashboardWidgets
                .Where(x => x.DashboardId == otherBoard).Select(x => x.Id).SingleAsync();

        var answers = new List<string>();
        foreach (var extra in new[] { forOther, ofOtherBoard, Guid.NewGuid() })
        {
            answers.Add(await BodyAsync(await SendAsync(HttpMethod.Put, $"/api/dashboards/{board}/my-layout", team,
                new { widgetIds = new[] { extra, w[2], w[1] } })));
            using var scope = Factory.Services.CreateScope();
            var stored = await scope.ServiceProvider.GetRequiredService<AppDbContext>().DashboardUserLayouts
                .Where(l => l.DashboardId == board && l.UserId == team.UserId).Select(l => l.OrderJson).SingleAsync();
            stored.Should().NotContain(extra.ToString()).And.NotContain(forOther.ToString());
        }
        answers.Distinct().Should().ContainSingle("a hidden widget, a widget of another dashboard and a made-up id are alike");
        answers[0].Should().NotContain(forOther.ToString());
    }

    [Fact]
    public async Task A_dashboard_that_is_not_the_callers_is_404_like_a_made_up_one()
    {
        var n = Unique();
        var (team, _, w) = await BoardAsync(n);
        var notTheirs = await SeedDashboardAsync($"DB3 not theirs {n}", widgets: ["actions.status"]);

        foreach (var method in new[] { HttpMethod.Put, HttpMethod.Delete })
        {
            var hidden = await SendAsync(method, $"/api/dashboards/{notTheirs}/my-layout", team, method == HttpMethod.Put ? new { widgetIds = w } : null);
            var madeUp = await SendAsync(method, $"/api/dashboards/{Guid.NewGuid()}/my-layout", team, method == HttpMethod.Put ? new { widgetIds = w } : null);
            hidden.StatusCode.Should().Be(HttpStatusCode.NotFound);
            madeUp.StatusCode.Should().Be(HttpStatusCode.NotFound);
            (await hidden.Content.ReadAsStringAsync()).Should().Be(await madeUp.Content.ReadAsStringAsync());
        }
    }

    [Fact]
    public async Task The_routes_need_Dashboard_View_and_a_list_of_at_most_a_hundred_ids()
    {
        var (team, board, _) = await BoardAsync(Unique());
        var viewer = await SignInAsync($"db3.viewer.{Unique()}", "Viewer");

        (await StatusAsync(HttpMethod.Put, $"/api/dashboards/{board}/my-layout", viewer, new { widgetIds = Array.Empty<Guid>() })).Should().Be(HttpStatusCode.Forbidden);
        (await StatusAsync(HttpMethod.Delete, $"/api/dashboards/{board}/my-layout", viewer)).Should().Be(HttpStatusCode.Forbidden);
        (await StatusAsync(HttpMethod.Put, $"/api/dashboards/{board}/my-layout", null, new { widgetIds = Array.Empty<Guid>() })).Should().Be(HttpStatusCode.Unauthorized);
        (await StatusAsync(HttpMethod.Delete, $"/api/dashboards/{board}/my-layout", null)).Should().Be(HttpStatusCode.Unauthorized);

        (await StatusAsync(HttpMethod.Put, $"/api/dashboards/{board}/my-layout", team, new { })).Should().Be(HttpStatusCode.BadRequest);
        (await StatusAsync(HttpMethod.Put, $"/api/dashboards/{board}/my-layout", team,
            new { widgetIds = Enumerable.Range(0, 101).Select(_ => Guid.NewGuid()).ToArray() })).Should().Be(HttpStatusCode.BadRequest);
        (await StatusAsync(HttpMethod.Put, $"/api/dashboards/{board}/my-layout", team,
            new { widgetIds = Enumerable.Range(0, 100).Select(_ => Guid.NewGuid()).ToArray() })).Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Swagger_lists_the_layout_routes_with_their_policy_answers()
    {
        var response = await Factory.CreateClient().GetAsync("/swagger/v1/swagger.json");
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        var item = document.RootElement.GetProperty("paths").GetProperty("/api/dashboards/{id}/my-layout");
        foreach (var verb in new[] { "put", "delete" })
        {
            var responses = item.GetProperty(verb).GetProperty("responses");
            responses.TryGetProperty("403", out _).Should().BeTrue(verb);
            responses.TryGetProperty("404", out _).Should().BeTrue(verb);
        }
        item.GetProperty("put").GetProperty("responses").TryGetProperty("400", out _).Should().BeTrue();
    }
}
