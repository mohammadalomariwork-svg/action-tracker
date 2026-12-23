using System.Text.RegularExpressions;
using ActionTracker.Application.Features.Calendars.Services;
using ActionTracker.Domain.Entities;
using ActionTracker.Tests.Integration.CommitteeInboxLocalDb;
using ActionTracker.Tools.DemoData;
using FluentAssertions;
using Xunit;

namespace ActionTracker.Tests.Unit.Demo;

/// <summary>
/// DEMO-1: the demo data loader's own guards and dates — its copy of the committees system's table, the settings
/// file it writes and reads (never inside a git working tree, never ActionsCenter) and the week a move is dated to.
/// </summary>
public class DemoDataToolTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "demo-tool-tests-" + Guid.NewGuid().ToString("N"));

    public DemoDataToolTests() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public void The_demo_committee_inbox_is_the_committees_systems_table_as_HK_2s_tests_build_it()
    {
        static string Normal(string sql) => Regex.Replace(sql, @"\s+", " ").Trim();
        Normal(DemoDatabase.CommitteeInboxTable).Should().Be(Normal(CommitteeInboxDb.TheirTable));
    }

    [Fact]
    public void The_settings_written_for_a_new_demo_database_are_fit_and_hold_no_password()
    {
        var path = Path.Combine(_folder, "appsettings.Demo.json");

        DemoSettings.WriteDefault(path, "KUmmandDemo");
        var settings = DemoSettings.Load(path);

        settings.DatabaseName.Should().Be("KUmmandDemo");
        settings.DataSource.Should().Be(@"(localdb)\MSSQLLocalDB");
        settings.ManifestPath.Should().Be(Path.Combine(_folder, "demo-manifest.json"));
        var text = File.ReadAllText(path);
        Regex.IsMatch(text, "\"[^\"]*(password|pwd)[^\"]*\"\\s*:", RegexOptions.IgnoreCase).Should().BeFalse("no setting is a password");
        Regex.IsMatch(text, "(password|pwd)\\s*=", RegexOptions.IgnoreCase).Should().BeFalse("the connection signs in with Windows");
    }

    [Fact]
    public void An_existing_settings_file_is_kept_and_a_name_that_is_not_KUmmandDemo_refused()
    {
        var path = Path.Combine(_folder, "appsettings.Demo.json");
        DemoSettings.WriteDefault(path, "KUmmandDemo");
        var before = File.ReadAllText(path);

        ((Action)(() => DemoSettings.WriteDefault(path, "KUmmandDemo"))).Should().Throw<DemoRefusedException>();
        ((Action)(() => DemoSettings.WriteDefault(Path.Combine(_folder, "b.json"), "ActionsCenter"))).Should().Throw<DemoRefusedException>();
        ((Action)(() => DemoSettings.WriteDefault(Path.Combine(_folder, "c.json"), "ActionTrackerDb"))).Should().Throw<DemoRefusedException>();
        File.ReadAllText(path).Should().Be(before);
    }

    [Fact]
    public void Settings_naming_ActionsCenter_are_refused_before_any_connection()
    {
        var path = Path.Combine(_folder, "appsettings.Demo.json");
        File.WriteAllText(path, """{ "ConnectionStrings": { "DefaultConnection": "Server=PRDSQL16BADBE;Database=ActionsCenter;Integrated Security=True" } }""");

        ((Action)(() => DemoSettings.Load(path))).Should().Throw<DemoRefusedException>().WithMessage("*ActionsCenter*");
    }

    [Fact]
    public void Settings_inside_a_git_working_tree_are_refused()
    {
        var repository = Path.Combine(_folder, "repo");
        Directory.CreateDirectory(Path.Combine(repository, ".git"));
        var path = Path.Combine(repository, "sub", "appsettings.Demo.json");

        ((Action)(() => DemoSettings.WriteDefault(path, "KUmmandDemo"))).Should().Throw<DemoRefusedException>().WithMessage("*git*");
        File.Exists(path).Should().BeFalse();
    }

    [Theory]
    [InlineData(2026, 12, 21)]   // Monday
    [InlineData(2026, 12, 22)]
    [InlineData(2026, 12, 23)]
    [InlineData(2026, 12, 24)]
    [InlineData(2026, 12, 25)]   // Friday
    [InlineData(2026, 12, 26)]   // Saturday
    [InlineData(2026, 12, 27)]   // Sunday
    public void A_move_dated_this_week_lands_after_last_weeks_snapshot_and_not_after_today(int year, int month, int day)
    {
        var clock = new DemoClock(Calendar(), new DateTime(year, month, day, 6, 0, 0, DateTimeKind.Utc));
        var lastWeek = DemoClock.WeekEnding(clock.Today).AddDays(-7);

        foreach (var daysAgo in new[] { 0, 2, 4, 9 })
        {
            var moved = clock.ThisWeek(daysAgo);
            moved.Should().BeAfter(lastWeek);
            moved.Should().BeOnOrBefore(clock.Today);
        }
        clock.Past(clock.Today).Should().BeBefore(clock.Today);
        clock.IsWorkingDay(clock.Past(clock.Today)).Should().BeTrue();
    }

    [Fact]
    public void The_week_ends_on_Sunday_like_the_snapshot_job()
    {
        DemoClock.WeekEnding(new DateOnly(2026, 12, 21)).Should().Be(new DateOnly(2026, 12, 27));
        DemoClock.WeekEnding(new DateOnly(2026, 12, 27)).Should().Be(new DateOnly(2026, 12, 27));
        DemoClock.WeekEnding(new DateOnly(2026, 12, 28)).Should().Be(new DateOnly(2027, 1, 3));
    }

    private static ResolvedWorkCalendar Calendar()
    {
        var id = Guid.NewGuid();
        var calendar = new WorkCalendar { Id = id, Name = "TEST — DEMO-1", IsDefault = true, IsActive = true, TimeZoneId = "UTC" };
        foreach (var day in Enum.GetValues<DayOfWeek>())
        {
            var working = day is not (DayOfWeek.Saturday or DayOfWeek.Sunday);
            calendar.Days.Add(new WorkCalendarDay
            {
                WorkCalendarId = id, DayOfWeek = day, IsWorkingDay = working,
                StartTime = working ? new TimeOnly(8, 0) : null, EndTime = working ? new TimeOnly(17, 0) : null,
            });
        }
        return new ResolvedWorkCalendar(calendar);
    }
}
