using System.Text;
using System.Text.Json;

namespace ActionTracker.Application.Features.Dashboards.Widgets;

/// <summary>
/// Validates a widget's settings against its catalogue schema (WO-2026-11 D-1) and
/// returns the JSON that is stored. Rules: a JSON object (null or missing = <c>{}</c>);
/// only the key's settings, each once; a whole number inside the setting's range;
/// at most <see cref="MaxJsonLength"/> characters. Settings left out take their
/// default when D-2 reads them; nothing is filled in here. Every refusal is an
/// <see cref="ArgumentException"/> (400) whose message names the setting.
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

        var values = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var property in value.EnumerateObject())
        {
            var definition = widget.Settings.FirstOrDefault(s => s.Name == property.Name)
                ?? throw new ArgumentException(widget.Settings.Count == 0
                    ? $"Widget \"{widget.Key}\" has no settings; \"{property.Name}\" is not one."
                    : $"Widget \"{widget.Key}\" has no setting \"{property.Name}\". Its settings: {string.Join(", ", widget.Settings.Select(s => s.Name))}.");

            if (values.ContainsKey(property.Name))
                throw new ArgumentException($"The setting \"{property.Name}\" appears more than once.");

            if (property.Value.ValueKind != JsonValueKind.Number
                || !property.Value.TryGetInt32(out var number)
                || number < definition.Min || number > definition.Max)
                throw new ArgumentException(
                    $"\"{property.Name}\" of widget \"{widget.Key}\" must be a whole number from {definition.Min} to {definition.Max}.");

            values[property.Name] = number;
        }

        using var stream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(stream))
        {
            writer.WriteStartObject();
            foreach (var definition in widget.Settings)
                if (values.TryGetValue(definition.Name, out var number))
                    writer.WriteNumber(definition.Name, number);
            writer.WriteEndObject();
        }
        return Encoding.UTF8.GetString(stream.ToArray());
    }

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
