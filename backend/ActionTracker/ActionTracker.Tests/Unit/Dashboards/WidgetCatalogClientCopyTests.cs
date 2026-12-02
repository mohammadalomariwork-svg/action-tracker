using System.Text.Json;
using ActionTracker.Application.Features.Dashboards.Widgets;
using FluentAssertions;

namespace ActionTracker.Tests.Unit.Dashboards;

/// <summary>
/// WO-2026-11 D-2 step 2 — the frontend's widget registry reads a copy of the catalogue
/// (<c>frontend/action-tracker-ui/src/app/features/dashboard/widgets/widget-catalog.json</c>:
/// key, default column span and settings schema). It must equal <see cref="WidgetCatalog"/>,
/// in the same order — a key, span or setting changed on one side only fails here.
/// </summary>
public class WidgetCatalogClientCopyTests
{
    private const string RelativePath = "frontend/action-tracker-ui/src/app/features/dashboard/widgets/widget-catalog.json";

    private sealed record ClientSetting(string Name, string Label, int Min, int Max, int Default);
    private sealed record ClientEntry(string Key, int DefaultColSpan, List<ClientSetting> Settings);

    private static string FindClientCopy()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, RelativePath);
            if (File.Exists(candidate)) return candidate;
        }
        throw new FileNotFoundException(
            $"The client copy of the widget catalogue was not found above {AppContext.BaseDirectory} ({RelativePath}).");
    }

    [Fact]
    public void The_client_copy_equals_the_catalogue_key_by_key()
    {
        var json = File.ReadAllText(FindClientCopy());
        var client = JsonSerializer.Deserialize<List<ClientEntry>>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;

        var server = WidgetCatalog.All
            .Select(w => new ClientEntry(w.Key, w.DefaultColSpan,
                w.Settings.Select(s => new ClientSetting(s.Name, s.Label, s.Min, s.Max, s.Default)).ToList()))
            .ToList();

        client.Select(e => e.Key).Should().Equal(server.Select(e => e.Key), "the registry lists the widgets in catalogue order");
        foreach (var (c, s) in client.Zip(server))
        {
            c.DefaultColSpan.Should().Be(s.DefaultColSpan, $"the default span of {s.Key}");
            c.Settings.Should().Equal(s.Settings, $"the settings of {s.Key}");
        }
        WidgetCatalog.All.SelectMany(w => w.Settings).Should().OnlyContain(s => s.Type == WidgetSettingType.Integer,
            "the client form draws whole-number settings only; a new setting type needs it too");
    }
}
