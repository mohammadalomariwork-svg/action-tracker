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

/// <summary>What a provider gets: the sources of its (narrowing, year) and its validated settings.</summary>
public sealed class WidgetDataContext
{
    public required IWidgetSources Sources { get; init; }
    public required WidgetSettingValues Settings { get; init; }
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
/// stored (or no longer valid for the key's schema, e.g. after a catalogue change).
/// </summary>
public sealed class WidgetSettingValues
{
    private readonly WidgetDefinition _definition;
    private readonly Dictionary<string, int> _stored = new(StringComparer.Ordinal);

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
                if (setting is not null && property.Value.TryGetInt32(out var value)
                    && value >= setting.Min && value <= setting.Max)
                    _stored[property.Name] = value;
            }
        }
        catch (InvalidOperationException) { /* not an object: defaults */ }
    }

    /// <summary>The value of a setting of this key's schema.</summary>
    public int Int(string name)
    {
        var setting = _definition.Settings.FirstOrDefault(s => s.Name == name)
                      ?? throw new ArgumentException($"Widget \"{_definition.Key}\" has no setting \"{name}\".");
        return _stored.TryGetValue(name, out var value) ? value : setting.Default;
    }
}
