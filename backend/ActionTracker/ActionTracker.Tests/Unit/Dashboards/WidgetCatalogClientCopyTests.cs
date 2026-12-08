using System.Text.Json;
using ActionTracker.Application.Features.Dashboards.Widgets;
using FluentAssertions;

namespace ActionTracker.Tests.Unit.Dashboards;

/// <summary>
/// WO-2026-11 D-2 step 2 — the frontend's widget registry reads a copy of the catalogue
/// (<c>frontend/action-tracker-ui/src/app/features/dashboard/widgets/widget-catalog.json</c>:
/// key, default column span and settings schema). It must equal <see cref="WidgetCatalog"/>,
/// in the same order — a key, span or setting changed on one side only fails here.
/// <para>
/// WO-2026-12 F-6: the schema covers every setting type. A whole-number setting is written as before
/// (<c>name</c>, <c>label</c>, <c>min</c>, <c>max</c>, <c>default</c>; no <c>type</c> = integer); a switch adds
/// <c>"type": "boolean"</c> and a true / false default; a choice <c>"type": "choice"</c>, <c>options</c>
/// (<c>value</c>, <c>label</c>) and an option value; a multiple choice <c>"type": "multiChoice"</c>, <c>options</c>
/// and an array of option values.
/// </para>
/// </summary>
public class WidgetCatalogClientCopyTests
{
    private const string RelativePath = "frontend/action-tracker-ui/src/app/features/dashboard/widgets/widget-catalog.json";

    private sealed record ClientOption(string Value, string Label);
    private sealed class ClientSetting
    {
        public string Name { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public string? Type { get; set; }
        public int? Min { get; set; }
        public int? Max { get; set; }
        public JsonElement Default { get; set; }
        public List<ClientOption>? Options { get; set; }
    }
    private sealed class ClientEntry
    {
        public string Key { get; set; } = string.Empty;
        public int DefaultColSpan { get; set; }
        public List<ClientSetting> Settings { get; set; } = new();
    }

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

    /// <summary>One setting as a comparable line: type, range, default and options.</summary>
    private static string Describe(ClientSetting s) =>
        $"{s.Name}|{s.Label}|{s.Type ?? "integer"}|{s.Min}|{s.Max}|{s.Default.GetRawText()}|" +
        string.Join(";", (s.Options ?? new()).Select(o => $"{o.Value}={o.Label}"));

    private static string Describe(WidgetSettingDefinition s)
    {
        var (type, min, max, defaultJson) = s.Type switch
        {
            WidgetSettingType.Integer => ("integer", (int?)s.Min, (int?)s.Max, s.Default.ToString()),
            WidgetSettingType.Boolean => ("boolean", null, null, s.DefaultBoolean ? "true" : "false"),
            WidgetSettingType.Choice  => ("choice", null, null, JsonSerializer.Serialize(s.DefaultChoice)),
            _                         => ("multiChoice", null, null, JsonSerializer.Serialize(s.DefaultChoices)),
        };
        return $"{s.Name}|{s.Label}|{type}|{min}|{max}|{defaultJson}|" +
               string.Join(";", s.Options.Select(o => $"{o.Value}={o.Label}"));
    }

    [Fact]
    public void The_client_copy_equals_the_catalogue_key_by_key()
    {
        var json = File.ReadAllText(FindClientCopy());
        var client = JsonSerializer.Deserialize<List<ClientEntry>>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;

        client.Select(e => e.Key).Should().Equal(WidgetCatalog.All.Select(e => e.Key), "the registry lists the widgets in catalogue order");
        foreach (var (c, s) in client.Zip(WidgetCatalog.All))
        {
            c.DefaultColSpan.Should().Be(s.DefaultColSpan, $"the default span of {s.Key}");
            c.Settings.Select(Describe).Should().Equal(s.Settings.Select(Describe), $"the settings of {s.Key}");
        }
    }

    [Fact]
    public void The_description_of_each_type_is_what_the_client_copy_would_hold()
    {
        var options = new[] { new WidgetSettingOption("a", "A"), new WidgetSettingOption("b", "B") };
        Describe(new WidgetSettingDefinition("n", "N", WidgetSettingType.Integer, 1, 9, 3)).Should().Be("n|N|integer|1|9|3|");
        Describe(WidgetSettingDefinition.Switch("s", "S", true)).Should().Be("s|S|boolean|||true|");
        Describe(WidgetSettingDefinition.OneOf("c", "C", options, "b")).Should().Be("c|C|choice|||\"b\"|a=A;b=B");
        Describe(WidgetSettingDefinition.SomeOf("m", "M", options, new[] { "b", "a" })).Should().Be("m|M|multiChoice|||[\"b\",\"a\"]|a=A;b=B");

        static ClientSetting Parse(string json) =>
            JsonSerializer.Deserialize<ClientSetting>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        Describe(Parse("""{"name":"n","label":"N","min":1,"max":9,"default":3}""")).Should().Be("n|N|integer|1|9|3|");
        Describe(Parse("""{"name":"s","label":"S","type":"boolean","default":true}""")).Should().Be("s|S|boolean|||true|");
        Describe(Parse("""{"name":"c","label":"C","type":"choice","options":[{"value":"a","label":"A"},{"value":"b","label":"B"}],"default":"b"}"""))
            .Should().Be("c|C|choice|||\"b\"|a=A;b=B");
        Describe(Parse("""{"name":"m","label":"M","type":"multiChoice","options":[{"value":"a","label":"A"},{"value":"b","label":"B"}],"default":["b","a"]}"""))
            .Should().Be("m|M|multiChoice|||[\"b\",\"a\"]|a=A;b=B");
    }

    [Fact]
    public void Until_the_client_form_draws_them_the_catalogue_uses_whole_number_settings_only() =>
        // WO-2026-12 F-6 step 2 teaches WidgetSettingsFormComponent the switch and the choices; then this goes.
        WidgetCatalog.All.SelectMany(w => w.Settings).Should().OnlyContain(s => s.Type == WidgetSettingType.Integer,
            "the client form draws whole-number settings only until F-6 step 2");
}
