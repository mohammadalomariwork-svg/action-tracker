using System.Text;
using System.Text.Json;

namespace ActionTracker.Application.Features.Dashboards.Widgets;

/// <summary>
/// Validates a widget's settings against its catalogue schema (WO-2026-11 D-1) and
/// returns the JSON that is stored. Rules: a JSON object (null or missing = <c>{}</c>);
/// only the key's settings, each once; at most <see cref="MaxJsonLength"/> characters; and per type
/// (WO-2026-12 F-6 adds the last three):
/// <list type="bullet">
/// <item><see cref="WidgetSettingType.Integer"/> — a whole number inside the setting's range;</item>
/// <item><see cref="WidgetSettingType.Boolean"/> — <c>true</c> or <c>false</c>;</item>
/// <item><see cref="WidgetSettingType.Choice"/> — one of the setting's option values (exact case);</item>
/// <item><see cref="WidgetSettingType.MultiChoice"/> — an array of option values, at least one, each once,
/// stored in the order given.</item>
/// </list>
/// Settings left out take their default when D-2 reads them; nothing is filled in here. Every refusal
/// is an <see cref="ArgumentException"/> (400) whose message names the setting.
/// </summary>
public static class WidgetSettings
{
    public const int MaxJsonLength = 4000;

    public const string Empty = "{}";

    public static string Normalize(WidgetDefinition widget, JsonElement? settings)
    {
        if (settings is not { } value || value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
            return Empty;

        if (value.ValueKind != JsonValueKind.Object)
            throw new ArgumentException($"The settings of widget \"{widget.Key}\" must be a JSON object.");
        if (value.GetRawText().Length > MaxJsonLength)
            throw new ArgumentException($"The settings of widget \"{widget.Key}\" can be at most {MaxJsonLength} characters.");

        var values = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        foreach (var property in value.EnumerateObject())
        {
            var definition = widget.Settings.FirstOrDefault(s => s.Name == property.Name)
                ?? throw new ArgumentException(widget.Settings.Count == 0
                    ? $"Widget \"{widget.Key}\" has no settings; \"{property.Name}\" is not one."
                    : $"Widget \"{widget.Key}\" has no setting \"{property.Name}\". Its settings: {string.Join(", ", widget.Settings.Select(s => s.Name))}.");

            if (values.ContainsKey(property.Name))
                throw new ArgumentException($"The setting \"{property.Name}\" appears more than once.");

            if (Problem(definition, property.Value) is { } problem)
                throw new ArgumentException($"\"{property.Name}\" of widget \"{widget.Key}\" {problem}.");

            values[property.Name] = property.Value;
        }

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            foreach (var definition in widget.Settings)
            {
                if (!values.TryGetValue(definition.Name, out var stored)) continue;
                switch (definition.Type)
                {
                    case WidgetSettingType.Integer:
                        writer.WriteNumber(definition.Name, stored.GetInt32());
                        break;
                    case WidgetSettingType.Boolean:
                        writer.WriteBoolean(definition.Name, stored.GetBoolean());
                        break;
                    case WidgetSettingType.Choice:
                        writer.WriteString(definition.Name, stored.GetString());
                        break;
                    case WidgetSettingType.MultiChoice:
                        writer.WriteStartArray(definition.Name);
                        foreach (var item in stored.EnumerateArray()) writer.WriteStringValue(item.GetString());
                        writer.WriteEndArray();
                        break;
                }
            }
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }

    /// <summary>
    /// Why <paramref name="value"/> is not a valid value of <paramref name="definition"/> (the end of a sentence
    /// that starts with the setting's name), or null when it is. Shared with <c>WidgetSettingValues</c>, which
    /// reads an invalid stored value as the default.
    /// </summary>
    public static string? Problem(WidgetSettingDefinition definition, JsonElement value)
    {
        switch (definition.Type)
        {
            case WidgetSettingType.Integer:
                return value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number)
                       && number >= definition.Min && number <= definition.Max
                    ? null
                    : $"must be a whole number from {definition.Min} to {definition.Max}";
            case WidgetSettingType.Boolean:
                return value.ValueKind is JsonValueKind.True or JsonValueKind.False ? null : "must be true or false";
            case WidgetSettingType.Choice:
                return value.ValueKind == JsonValueKind.String && IsOption(definition, value.GetString())
                    ? null
                    : $"must be one of: {Values(definition)}";
            case WidgetSettingType.MultiChoice:
                if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() == 0)
                    return $"must be a list of at least one of: {Values(definition)}";
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (var item in value.EnumerateArray())
                {
                    if (item.ValueKind != JsonValueKind.String || !IsOption(definition, item.GetString()))
                        return $"must list only these values: {Values(definition)}";
                    if (!seen.Add(item.GetString()!))
                        return $"lists \"{item.GetString()}\" more than once";
                }
                return null;
            default:
                return "has a type this server does not know";
        }
    }

    private static bool IsOption(WidgetSettingDefinition definition, string? value) =>
        value is not null && definition.Options.Any(o => o.Value == value);

    private static string Values(WidgetSettingDefinition definition) =>
        string.Join(", ", definition.Options.Select(o => o.Value));

    /// <summary>The stored JSON as an element for a response (an unreadable value reads as <c>{}</c>).</summary>
    public static JsonElement ToElement(string? json)
    {
        try
        {
            using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(json) ? Empty : json);
            return document.RootElement.Clone();
        }
        catch (JsonException)
        {
            using var document = JsonDocument.Parse(Empty);
            return document.RootElement.Clone();
        }
    }
}
