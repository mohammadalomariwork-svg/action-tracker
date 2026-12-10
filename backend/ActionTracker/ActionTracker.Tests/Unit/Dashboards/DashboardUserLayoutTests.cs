using System.Text.Json;
using System.Text.Json.Serialization;
using ActionTracker.Application.Features.Dashboards;
using ActionTracker.Application.Features.Dashboards.DTOs;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Data.Seeders;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace ActionTracker.Tests.Unit.Dashboards;

/// <summary>
/// WO-2026-15 DB-3 (Q8) — each user's own widget order. It is applied after every visibility rule and decides the
/// order only: one user's order never changes another's or the standard one, an id that is not a widget shown to the
/// user is ignored exactly like a made-up one and never stored, a widget lost disappears and a new one comes last,
/// and the data scope of every widget is what it was.
/// </summary>
public class DashboardUserLayoutTests : DashboardTestBase
{
    /// <summary>The route's JSON (Program.cs): camelCase, enums as camelCase names, nulls left out.</summary>
    internal static readonly JsonSerializerOptions ApiJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    private readonly Guid _board;
    private readonly Guid _w1, _w2, _w3;

    public DashboardUserLayoutTests()
    {
        Role("Board");
        Grant("Board", "Dashboard");
        User("u-a", "Board");
        User("u-b", "Board");
        _board = Dashboard("Board");
        AssignRole(_board, "Board");
        _w1 = Widget(_board, "actions.status", 1);
        _w2 = Widget(_board, "actions.by-priority", 2);
        _w3 = Widget(_board, "actions.by-due", 3);
    }

    private Task<DashboardViewDto> GetAsync(string user, Guid? board = null) => As(user, () => Viewer().GetAsync(board ?? _board));
    private Task<DashboardViewDto> SaveAsync(string user, params Guid[] ids) => As(user, () => Viewer().SaveMyLayoutAsync(_board, ids));
    private Task<DashboardViewDto> ResetAsync(string user) => As(user, () => Viewer().ResetMyLayoutAsync(_board));
    private static Guid[] Order(DashboardViewDto d) => d.Widgets.Select(w => w.Id).ToArray();
    private string? Stored(string user) =>
        Db.DashboardUserLayouts.AsNoTracking().Where(l => l.UserId == user && l.DashboardId == _board).Select(l => l.OrderJson).SingleOrDefault();

    // ── The rules ────────────────────────────────────────────────────────────

    [Fact]
    public void Order_puts_the_saved_ids_first_then_every_other_in_the_standard_order_and_skips_what_is_not_there()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid(), d = Guid.NewGuid(), gone = Guid.NewGuid();
        DashboardUserLayoutRules.Order(new[] { a, b, c, d }, x => x, new[] { c, gone, a, c }).Should().Equal(c, a, b, d);
        DashboardUserLayoutRules.Order(new[] { a, b }, x => x, null).Should().Equal(a, b);
        DashboardUserLayoutRules.Order(new[] { a, b }, x => x, Array.Empty<Guid>()).Should().Equal(a, b);
    }

    [Fact]
    public void ToStore_keeps_only_shown_ids_once_completes_the_order_and_stores_nothing_for_the_standard_order()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), c = Guid.NewGuid(), hidden = Guid.NewGuid();
        DashboardUserLayoutRules.ToStore(new[] { a, b, c }, new[] { hidden, c, c, a }).Should().Equal(c, a, b);
        DashboardUserLayoutRules.ToStore(new[] { a, b, c }, new[] { a, b, c }).Should().BeNull();
        DashboardUserLayoutRules.ToStore(new[] { a, b, c }, new[] { hidden }).Should().BeNull("nothing of theirs was named");
        DashboardUserLayoutRules.ToStore(Array.Empty<Guid>(), new[] { hidden }).Should().BeNull();
    }

    [Fact]
    public void Parse_reads_what_Serialize_writes_and_an_unreadable_value_as_none()
    {
        var ids = new[] { Guid.NewGuid(), Guid.NewGuid() };
        DashboardUserLayoutRules.Parse(DashboardUserLayoutRules.Serialize(ids)).Should().Equal(ids);
        DashboardUserLayoutRules.Parse("not json").Should().BeEmpty();
        DashboardUserLayoutRules.Parse(null).Should().BeEmpty();
        DashboardUserLayoutRules.Parse("null").Should().BeEmpty();
    }

    // ── Saving ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task One_users_order_changes_neither_another_users_nor_the_standard_order()
    {
        var bBefore = JsonSerializer.Serialize(await GetAsync("u-b"), ApiJson);
        var rowBefore = await Db.Dashboards.AsNoTracking().Where(d => d.Id == _board).Select(d => new { d.UpdatedAt, d.UpdatedByUserId }).SingleAsync();
        var sortBefore = await Db.DashboardWidgets.AsNoTracking().Where(w => w.DashboardId == _board).OrderBy(w => w.Id).Select(w => w.SortOrder).ToListAsync();

        var saved = await SaveAsync("u-a", _w3, _w1, _w2);
        Order(saved).Should().Equal(_w3, _w1, _w2);
        saved.OwnOrder.Should().BeTrue();
        saved.Widgets.Select(w => w.SortOrder).Should().Equal(new[] { 3, 1, 2 }, "each widget keeps its standard sort order");
        Order(await GetAsync("u-a")).Should().Equal(_w3, _w1, _w2);
        (await As("u-a", () => Viewer().GetMineAsync())).Single(d => d.Id == _board).Widgets.Select(w => w.Id).Should().Equal(_w3, _w1, _w2);

        JsonSerializer.Serialize(await GetAsync("u-b"), ApiJson).Should().Be(bBefore);
        (await Db.Dashboards.AsNoTracking().Where(d => d.Id == _board).Select(d => new { d.UpdatedAt, d.UpdatedByUserId }).SingleAsync())
            .Should().Be(rowBefore, "the dashboard's version is untouched");
        (await Db.DashboardWidgets.AsNoTracking().Where(w => w.DashboardId == _board).OrderBy(w => w.Id).Select(w => w.SortOrder).ToListAsync())
            .Should().Equal(sortBefore);
    }

    [Fact]
    public async Task The_standard_order_stores_nothing_and_answers_exactly_as_before()
    {
        var before = JsonSerializer.Serialize(await GetAsync("u-a"), ApiJson);
        before.Should().NotContain("ownOrder");

        var answer = await SaveAsync("u-a", _w1, _w2, _w3);
        JsonSerializer.Serialize(answer, ApiJson).Should().Be(before);
        Stored("u-a").Should().BeNull();
    }

    [Fact]
    public async Task A_partial_list_is_completed_in_the_standard_order_and_stored_whole()
    {
        var answer = await SaveAsync("u-a", _w3);
        Order(answer).Should().Equal(_w3, _w1, _w2);
        DashboardUserLayoutRules.Parse(Stored("u-a")).Should().Equal(_w3, _w1, _w2);
    }

    [Fact]
    public async Task Reset_removes_the_saved_order_and_answers_the_standard_order_byte_for_byte()
    {
        var before = JsonSerializer.Serialize(await GetAsync("u-a"), ApiJson);
        await SaveAsync("u-a", _w2, _w3, _w1);
        Stored("u-a").Should().NotBeNull();

        JsonSerializer.Serialize(await ResetAsync("u-a"), ApiJson).Should().Be(before);
        Stored("u-a").Should().BeNull();
        JsonSerializer.Serialize(await ResetAsync("u-a"), ApiJson).Should().Be(before, "a second reset changes nothing");
    }

    [Fact]
    public async Task A_second_save_replaces_the_first()
    {
        await SaveAsync("u-a", _w2, _w3, _w1);
        Order(await SaveAsync("u-a", _w3, _w2, _w1)).Should().Equal(_w3, _w2, _w1);
        Db.DashboardUserLayouts.AsNoTracking().Count(l => l.UserId == "u-a").Should().Be(1);
    }

    // ── Nothing hidden is named or revealed ──────────────────────────────────

    [Fact]
    public async Task Ids_of_widgets_not_shown_to_the_user_are_ignored_exactly_like_made_up_ids_and_never_stored()
    {
        User("u-other", "Board");
        var forOther = Widget(_board, "actions.by-age", 4, audience: (DashboardTargetType.User, "u-other"));   // audience
        var needsPermission = Widget(_board, "staff.on-time-ranking", 5);                                         // ManagementDashboard.View
        var switchedOff = Widget(_board, "actions.stats", 6, visible: false);
        var notInCatalogue = Widget(_board, "no.such-widget", 7);
        var elsewhere = Dashboard("Elsewhere");
        AssignRole(elsewhere, "Board");
        var ofAnotherDashboard = Widget(elsewhere, "actions.status", 1);

        Order(await GetAsync("u-a")).Should().Equal(_w1, _w2, _w3);
        var plain = JsonSerializer.Serialize(await SaveAsync("u-a", _w3, _w1), ApiJson);
        var storedPlain = Stored("u-a");
        await ResetAsync("u-a");

        foreach (var hidden in new[] { forOther, needsPermission, switchedOff, notInCatalogue, ofAnotherDashboard, Guid.NewGuid() })
        {
            JsonSerializer.Serialize(await SaveAsync("u-a", hidden, _w3, hidden, _w1), ApiJson).Should().Be(plain, $"{hidden} is not theirs");
            Stored("u-a").Should().Be(storedPlain).And.NotContain(hidden.ToString());
            await ResetAsync("u-a");
        }

        // Only hidden ids: nothing of theirs was named — nothing is stored.
        JsonSerializer.Serialize(await SaveAsync("u-a", forOther, needsPermission), ApiJson).Should().NotContain("ownOrder");
        Stored("u-a").Should().BeNull();
    }

    [Fact]
    public async Task A_widget_the_user_loses_disappears_without_breaking_the_order_and_a_new_one_comes_last()
    {
        await SaveAsync("u-a", _w3, _w1, _w2);
        var stored = Stored("u-a");

        var added = Widget(_board, "actions.by-age", 0);   // first in the standard order
        Order(await GetAsync("u-a")).Should().Equal(_w3, _w1, _w2, added);
        Order(await GetAsync("u-b")).Should().Equal(new[] { added, _w1, _w2, _w3 }, "the standard order puts it first");

        // Lost through its audience: skipped; the saved order stays as it was.
        Db.DashboardWidgetAudiences.Add(new Domain.Entities.DashboardWidgetAudience
        {
            Id = Guid.NewGuid(), DashboardWidgetId = _w1, TargetType = DashboardTargetType.User, TargetId = "u-b",
        });
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
        Order(await GetAsync("u-a")).Should().Equal(_w3, _w2, added);
        Stored("u-a").Should().Be(stored);

        // Back again: where it was.
        Db.DashboardWidgetAudiences.RemoveRange(Db.DashboardWidgetAudiences.Where(a => a.DashboardWidgetId == _w1));
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
        Order(await GetAsync("u-a")).Should().Equal(_w3, _w1, _w2, added);

        // Removed from the dashboard: skipped.
        Db.DashboardWidgets.Remove(Db.DashboardWidgets.Single(w => w.Id == _w3));
        await Db.SaveChangesAsync();
        Db.ChangeTracker.Clear();
        Order(await GetAsync("u-a")).Should().Equal(_w1, _w2, added);
    }

    [Fact]
    public async Task A_permission_lost_hides_the_widget_and_the_order_of_the_rest_holds()
    {
        Grant("Board", "ManagementDashboard");
        var staff = Widget(_board, "staff.on-time-ranking", 4);
        await SaveAsync("u-a", staff, _w3, _w1, _w2);
        Order(await GetAsync("u-a")).Should().Equal(staff, _w3, _w1, _w2);

        Revoke("u-a", "ManagementDashboard");
        Order(await GetAsync("u-a")).Should().Equal(_w3, _w1, _w2);
    }

    [Fact]
    public async Task A_dashboard_that_is_not_the_users_is_not_found_and_nothing_is_written()
    {
        var unassigned = Dashboard("Unassigned");
        var w = Widget(unassigned, "actions.status", 1);
        var inactive = Dashboard("Off", active: false);
        AssignRole(inactive, "Board");

        foreach (var id in new[] { unassigned, inactive, Guid.NewGuid() })
        {
            await FluentActions.Invoking(() => As("u-a", () => Viewer().SaveMyLayoutAsync(id, new[] { w })))
                .Should().ThrowAsync<KeyNotFoundException>();
            await FluentActions.Invoking(() => As("u-a", () => Viewer().ResetMyLayoutAsync(id)))
                .Should().ThrowAsync<KeyNotFoundException>();
        }

        SetActive("u-b", false);
        await FluentActions.Invoking(() => SaveAsync("u-b", _w3)).Should().ThrowAsync<KeyNotFoundException>();
        Db.DashboardUserLayouts.AsNoTracking().Count().Should().Be(0);
    }

    // ── Order only: the data scope is what it was ────────────────────────────

    [Fact]
    public async Task The_widgets_whose_data_is_loaded_and_their_scopes_are_unchanged_only_their_order_follows()
    {
        var ws = Workspace("WS", admins: ["u-a"]);
        LinkWidget(_w2, ws);
        static string Scopes(IEnumerable<ShownWidget> widgets) => string.Join(";", widgets.OrderBy(w => w.Id).Select(w =>
            $"{w.Id}|{w.WidgetKey}|{w.ConfigJson}|{string.Join(",", w.Scope.WorkspaceIds ?? [])}|{w.Scope.IsLinked}|{string.Join(",", w.Covered.WorkspaceIds ?? [])}"));

        var before = await As("u-a", () => Viewer().GetShownWidgetsAsync(_board, null));
        var chosenBefore = await As("u-a", () => Viewer().GetShownWidgetsAsync(_board, null, ws));
        await SaveAsync("u-a", _w2, _w3, _w1);
        var after = await As("u-a", () => Viewer().GetShownWidgetsAsync(_board, null));
        var chosenAfter = await As("u-a", () => Viewer().GetShownWidgetsAsync(_board, null, ws));

        Scopes(after).Should().Be(Scopes(before));
        Scopes(chosenAfter).Should().Be(Scopes(chosenBefore));
        after.Select(w => w.Id).Should().Equal(new[] { _w2, _w3, _w1 }, "the data answer lists the widgets in the order they are drawn");
        (await As("u-a", () => Viewer().GetScopeAsync(_board, _w2))).WorkspaceIds.Should().Equal(ws);
    }

    // ── The standard dashboards ──────────────────────────────────────────────

    [Fact]
    public async Task A_system_dashboard_can_be_arranged_per_user_and_still_refuses_definition_changes()
    {
        Role("Admin");   // the overview's portfolio cards are for the Admin role: the seeder needs it
        await SystemDashboardSeeder.SeedAsync(Db, NullLogger.Instance);
        Db.ChangeTracker.Clear();
        var overview = await Db.Dashboards.AsNoTracking().SingleAsync(d => d.SystemKey == "overview");
        var standard = Order(await GetAsync("u-a", overview.Id));
        standard.Should().HaveCountGreaterThan(1);

        var reversed = standard.Reverse().ToArray();
        Order(await As("u-a", () => Viewer().SaveMyLayoutAsync(overview.Id, reversed))).Should().Equal(reversed);
        Order(await GetAsync("u-b", overview.Id)).Should().Equal(standard);

        User("u-admin", "Admin");
        Grant("Admin", "DashboardManagement", "Edit");   // the right to reorder; a system dashboard still refuses it
        await FluentActions.Invoking(() => As("u-admin", () => Admin().ReorderWidgetsAsync(
                overview.Id, new ReorderDashboardWidgetsDto { WidgetIds = reversed.ToList() }, "u-admin")))
            .Should().ThrowAsync<DashboardConflictException>("system dashboards refuse every change but assignments (409)");
        Order(await GetAsync("u-b", overview.Id)).Should().Equal(standard);
    }
}
