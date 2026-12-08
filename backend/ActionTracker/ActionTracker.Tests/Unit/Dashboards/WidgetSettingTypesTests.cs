using System.Text.Json;
using ActionTracker.Application.Features.Dashboards.DTOs;
using ActionTracker.Application.Features.Dashboards.Widgets;
using FluentAssertions;
using Xunit;

namespace ActionTracker.Tests.Unit.Dashboards;

/// <summary>
/// WO-2026-12 F-6 (R9): the setting types Boolean, Choice and MultiChoice — saved by
/// <see cref="WidgetSettings.Normalize"/> (unknown settings and values still refused, 400), read by
/// <see cref="WidgetSettingValues"/> (an invalid stored value reads as the default) and listed by the
/// catalogue DTO. No catalogue key uses them until W-1, so these use a made-up definition. A whole-number
/// setting's catalogue entry stays byte-identical.
/// </summary>
public class WidgetSettingTypesTests
{
    private static readonly WidgetSettingOption[] Rules =
    {
        new("peak", "Peak month"), new("slack", "Tight dependency"), new("gates", "Gates close together"),
    };

    private static readonly WidgetDefinition Widget = new(
        "test.types", WidgetCategory.Projects, "Test", "Test", WidgetPermissions.DashboardView, 1,
        new[]
        {
            WidgetCatalog.TopN(6),
            WidgetSettingDefinition.Switch("showDone", "Show done", false),
            WidgetSettingDefinition.OneOf("groupBy", "Group by", new[]
                { new WidgetSettingOption("department", "Department"), new WidgetSettingOption("type", "Type") }, "department"),
            WidgetSettingDefinition.SomeOf("rules", "Rules", Rules, new[] { "peak", "slack" }),
        });

    private static JsonElement Json(string json) => JsonDocument.Parse(json).RootElement.Clone();

    // ── Saving ───────────────────────────────────────────────────────────────

    [Fact]
    public void Valid_values_of_every_type_are_stored_in_catalogue_order_with_the_choices_in_the_order_given() =>
        WidgetSettings.Normalize(Widget, Json("""{"rules":["gates","peak"],"groupBy":"type","showDone":true,"topN":3}"""))
            .Should().Be("""{"topN":3,"showDone":true,"groupBy":"type","rules":["gates","peak"]}""");

    [Theory]
    [InlineData("""{"showDone":1}""", "\"showDone\" of widget \"test.types\" must be true or false.")]
    [InlineData("""{"showDone":"true"}""", "\"showDone\" of widget \"test.types\" must be true or false.")]
    [InlineData("""{"groupBy":"Department"}""", "\"groupBy\" of widget \"test.types\" must be one of: department, type.")]
    [InlineData("""{"groupBy":["type"]}""", "\"groupBy\" of widget \"test.types\" must be one of: department, type.")]
    [InlineData("""{"rules":[]}""", "\"rules\" of widget \"test.types\" must be a list of at least one of: peak, slack, gates.")]
    [InlineData("""{"rules":"peak"}""", "\"rules\" of widget \"test.types\" must be a list of at least one of: peak, slack, gates.")]
    [InlineData("""{"rules":["peak","other"]}""", "\"rules\" of widget \"test.types\" must list only these values: peak, slack, gates.")]
    [InlineData("""{"rules":["peak",1]}""", "\"rules\" of widget \"test.types\" must list only these values: peak, slack, gates.")]
    [InlineData("""{"rules":["peak","peak"]}""", "\"rules\" of widget \"test.types\" lists \"peak\" more than once.")]
    [InlineData("""{"topN":0}""", "\"topN\" of widget \"test.types\" must be a whole number from 1 to 50.")]
    [InlineData("""{"other":true}""", "Widget \"test.types\" has no setting \"other\". Its settings: topN, showDone, groupBy, rules.")]
    public void Invalid_values_and_unknown_settings_are_refused_with_the_reason(string json, string message) =>
        FluentActions.Invoking(() => WidgetSettings.Normalize(Widget, Json(json)))
            .Should().Throw<ArgumentException>().WithMessage(message);

    // ── Reading ──────────────────────────────────────────────────────────────

    [Fact]
    public void Stored_values_are_read_by_type()
    {
        var values = new WidgetSettingValues(Widget, """{"topN":3,"showDone":true,"groupBy":"type","rules":["gates","peak"]}""");
        values.Int("topN").Should().Be(3);
        values.Bool("showDone").Should().BeTrue();
        values.Choice("groupBy").Should().Be("type");
        values.Choices("rules").Should().Equal("gates", "peak");
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("""{"topN":99,"showDone":"yes","groupBy":"gone","rules":["peak","gone"]}""")]   // e.g. after a catalogue change
    [InlineData("""{"rules":[]}""")]
    [InlineData("not json")]
    public void Missing_or_no_longer_valid_values_read_as_the_defaults(string configJson)
    {
        var values = new WidgetSettingValues(Widget, configJson);
        values.Int("topN").Should().Be(6);
        values.Bool("showDone").Should().BeFalse();
        values.Choice("groupBy").Should().Be("department");
        values.Choices("rules").Should().Equal("peak", "slack");
    }

    [Fact]
    public void Asking_for_a_setting_with_the_wrong_type_or_one_the_key_lacks_is_a_programming_error()
    {
        var values = new WidgetSettingValues(Widget, "{}");
        FluentActions.Invoking(() => values.Int("showDone")).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => values.Bool("topN")).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => values.Choice("rules")).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => values.Choices("groupBy")).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => values.Bool("nothing")).Should().Throw<ArgumentException>();
    }

    // ── Definitions ──────────────────────────────────────────────────────────

    [Fact]
    public void A_choice_s_default_must_be_one_of_its_options_and_a_multiple_choice_s_at_least_one_each_once()
    {
        var two = new[] { new WidgetSettingOption("a", "A"), new WidgetSettingOption("b", "B") };
        FluentActions.Invoking(() => WidgetSettingDefinition.OneOf("x", "X", two, "c")).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => WidgetSettingDefinition.OneOf("x", "X", Array.Empty<WidgetSettingOption>(), "a"))
            .Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => WidgetSettingDefinition.OneOf("x", "X",
            new[] { new WidgetSettingOption("a", "A"), new WidgetSettingOption("a", "B") }, "a")).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => WidgetSettingDefinition.SomeOf("x", "X", two, Array.Empty<string>())).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => WidgetSettingDefinition.SomeOf("x", "X", two, new[] { "a", "a" })).Should().Throw<ArgumentException>();
        FluentActions.Invoking(() => WidgetSettingDefinition.SomeOf("x", "X", two, new[] { "c" })).Should().Throw<ArgumentException>();
    }

    // ── Catalogue DTO ────────────────────────────────────────────────────────

    private static readonly JsonSerializerOptions ApiJson = new()
    {
        PropertyNamingPolicy   = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull,
        Converters             = { new System.Text.Json.Serialization.JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    [Fact]
    public void A_whole_number_setting_reads_in_the_catalogue_exactly_as_before() =>
        JsonSerializer.Serialize(WidgetSettingDto.From(WidgetCatalog.TopN(8)), ApiJson)
            .Should().Be("""{"name":"topN","label":"Rows shown","type":"integer","min":1,"max":50,"default":8}""");

    [Fact]
    public void The_new_types_list_their_default_and_options_without_a_range()
    {
        var dtos = Widget.Settings.Skip(1).Select(s => JsonSerializer.Serialize(WidgetSettingDto.From(s), ApiJson)).ToList();
        dtos[0].Should().Be("""{"name":"showDone","label":"Show done","type":"boolean","default":false}""");
        dtos[1].Should().Be("""{"name":"groupBy","label":"Group by","type":"choice","default":"department","options":[{"value":"department","label":"Department"},{"value":"type","label":"Type"}]}""");
        dtos[2].Should().Be("""{"name":"rules","label":"Rules","type":"multiChoice","default":["peak","slack"],"options":[{"value":"peak","label":"Peak month"},{"value":"slack","label":"Tight dependency"},{"value":"gates","label":"Gates close together"}]}""");
    }
}
