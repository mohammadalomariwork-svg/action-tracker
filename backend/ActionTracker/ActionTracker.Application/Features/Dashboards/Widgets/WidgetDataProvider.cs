using System.Text.Json;

namespace ActionTracker.Application.Features.Dashboards.Widgets;

/// <summary>
/// The data of one catalogue key (WO-2026-11 D-2). Providers only slice the shared
/// <see cref="IWidgetSources"/>: the counting rules stay in <c>DashboardRules.cs</c> and the
/// scope comes from the server (<see cref="IWidgetSources.Narrowing"/>), never from a request.
/// Exactly one provider per catalogue key (the three D-5 staff widgets since WO-2026-11 D-5).
/// </summary>
public interface IWidgetDataProvider
{
    string Key { get; }

    Task<object> GetDataAsync(WidgetDataContext context, CancellationToken ct);
}

/// <summary>
/// WO-2026-12 F-6: a provider that reads <see cref="IWidgetSources.PortfolioDataAsync"/>. Only such a widget gets the
/// portfolio input (its covered scope and the request's office choice) and its own pool of sources, so a dashboard
/// without portfolio widgets computes exactly what it did before.
/// </summary>
public interface IPortfolioWidgetProvider : IWidgetDataProvider
{
}

/// <summary>What a provider gets: the sources of its (narrowing, year) and its validated settings.</summary>
public sealed class WidgetDataContext
{
    public required IWidgetSources Sources { get; init; }
    public required WidgetSettingValues Settings { get; init; }

    /// <summary>
    /// WO-2026-12 W-7: the roadmap scenario a <c>POST …/scenario</c> request runs (only the roadmap widgets read it); null on
    /// every other request, which is then answered exactly as before.
    /// </summary>
    public Portfolio.RoadmapScenario? Scenario { get; init; }
}

/// <summary>Typed base: <typeparamref name="TData"/> is the widget's data shape.</summary>
public abstract class WidgetDataProvider<TData> : IWidgetDataProvider where TData : class
{
    public abstract string Key { get; }

    public async Task<object> GetDataAsync(WidgetDataContext context, CancellationToken ct) =>
        await GetAsync(context, ct);

    public abstract Task<TData> GetAsync(WidgetDataContext context, CancellationToken ct);
}

/// <summary>
/// A widget's settings as values: the stored value, or the catalogue default when it is not
/// stored (or no longer valid for the key's schema, e.g. after a catalogue change —
/// <see cref="WidgetSettings.Problem"/>). One accessor per type (WO-2026-12 F-6 adds
/// <see cref="Bool"/>, <see cref="Choice"/> and <see cref="Choices"/>); asking for a setting the key
/// does not have, or with the wrong type, is a programming error (<see cref="ArgumentException"/>).
/// </summary>
public sealed class WidgetSettingValues
{
    private readonly WidgetDefinition _definition;
    private readonly Dictionary<string, JsonElement> _stored = new(StringComparer.Ordinal);

    public WidgetSettingValues(WidgetDefinition definition, string? configJson)
    {
        _definition = definition;
        try
        {
            var element = WidgetSettings.ToElement(configJson);
            if (element.ValueKind != JsonValueKind.Object) return;
            foreach (var property in element.EnumerateObject())
            {
                var setting = definition.Settings.FirstOrDefault(s => s.Name == property.Name);
                if (setting is not null && WidgetSettings.Problem(setting, property.Value) is null)
                    _stored[property.Name] = property.Value;
            }
        }
        catch (InvalidOperationException) { /* not an object: defaults */ }
    }

    /// <summary>The value of a whole-number setting of this key's schema.</summary>
    public int Int(string name)
    {
        var setting = SettingOf(name, WidgetSettingType.Integer);
        return _stored.TryGetValue(name, out var value) ? value.GetInt32() : setting.Default;
    }

    /// <summary>The value of a switch (WO-2026-12 F-6).</summary>
    public bool Bool(string name)
    {
        var setting = SettingOf(name, WidgetSettingType.Boolean);
        return _stored.TryGetValue(name, out var value) ? value.GetBoolean() : setting.DefaultBoolean;
    }

    /// <summary>The value of a single choice (WO-2026-12 F-6): one of its option values.</summary>
    public string Choice(string name)
    {
        var setting = SettingOf(name, WidgetSettingType.Choice);
        return _stored.TryGetValue(name, out var value) ? value.GetString()! : setting.DefaultChoice!;
    }

    /// <summary>The values of a multiple choice (WO-2026-12 F-6), in the order chosen.</summary>
    public IReadOnlyList<string> Choices(string name)
    {
        var setting = SettingOf(name, WidgetSettingType.MultiChoice);
        return _stored.TryGetValue(name, out var value)
            ? value.EnumerateArray().Select(v => v.GetString()!).ToList()
            : setting.DefaultChoices;
    }

    private WidgetSettingDefinition SettingOf(string name, WidgetSettingType type)
    {
        var setting = _definition.Settings.FirstOrDefault(s => s.Name == name)
                      ?? throw new ArgumentException($"Widget \"{_definition.Key}\" has no setting \"{name}\".");
        if (setting.Type != type)
            throw new ArgumentException($"Setting \"{name}\" of widget \"{_definition.Key}\" is {setting.Type}, not {type}.");
        return setting;
    }
}
