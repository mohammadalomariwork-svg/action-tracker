using System.Text.Json;
using System.Text.Json.Nodes;
using ActionTracker.Application.Features.ProjectMeetings;
using FluentAssertions;
using Xunit;

namespace ActionTracker.Tests.Unit.ProjectMeetings;

/// <summary>
/// WO-2026-14 MM-2, "Checking the answer": the model's JSON is read tolerantly — wrong types, missing
/// lists, 500 action items, markup in a description and a date like "next week" are stored safely;
/// only "not minutes" (Q7) and no usable JSON fail.
/// </summary>
public class MinutesReaderTests
{
    private static JsonObject Minutes(Action<JsonObject>? meeting = null, Action<JsonObject>? root = null)
    {
        var m = new JsonObject
        {
            ["meeting_number"] = "3-2026",
            ["meeting_date"] = "2026-11-20",
            ["meeting_time"] = "10:00 - 11:00 AM",
            ["meeting_location"] = "Room 1",
            ["meeting_duration"] = "1 hour",
            ["next_meeting"] = "2026-12-18",
            ["committee_meeting_attendees"] = new JsonArray(
                new JsonObject { ["name"] = "A. Person", ["role"] = "Chair", ["is_present"] = true, ["is_guest"] = false },
                new JsonObject { ["name"] = "B. Person", ["is_present"] = false }),
            ["committee_meeting_agenda_items"] = new JsonArray(new JsonObject { ["item_number"] = "1", ["title"] = "Budget", ["was_discussed"] = true }),
            ["committee_meeting_discussion_items"] = new JsonArray(
                new JsonObject { ["item_number"] = "1", ["title"] = "Budget review", ["decision"] = 1, ["decision_details"] = "Approved." }),
            ["committee_meeting_action_items"] = new JsonArray(new JsonObject
            {
                ["action_number"] = "A1", ["action_description"] = "Prepare the report", ["owner"] = "Finance",
                ["planned_closure_date"] = "2026-12-01", ["status"] = 2, ["priority"] = "High",
                ["related_discussion_item"] = "1", ["notes"] = "Draft first.",
            }),
        };
        meeting?.Invoke(m);
        var r = new JsonObject
        {
            ["document_title"] = "Minutes of the third meeting",
            ["document_type_id"] = 2,
            ["document_date"] = "2026-11-21",
            ["is_confidential"] = true,
            ["document_summary"] = "A summary.",
            ["committee_meetings"] = m,
        };
        root?.Invoke(r);
        return r;
    }

    private static CheckedMinutes Ok(JsonNode json)
    {
        var result = MinutesReader.Read(json.ToJsonString());
        result.FailureKind.Should().BeNull();
        return result.Minutes!;
    }

    [Fact]
    public void A_well_formed_answer_is_read()
    {
        var m = Ok(Minutes());
        m.DocumentTitle.Should().Be("Minutes of the third meeting");
        m.MeetingNumber.Should().Be("3-2026");
        m.MeetingDate.Should().Be(new DateOnly(2026, 11, 20));
        m.NextMeetingDate.Should().Be(new DateOnly(2026, 12, 18));
        m.IsConfidential.Should().BeTrue();
        m.Attendees.Should().HaveCount(2);
        m.Attendees[0].IsPresent.Should().BeTrue();
        m.DiscussionItems.Single().Decision.Should().Be(1);
        var a = m.ActionItems.Single();
        a.Description.Should().Be("Prepare the report");
        a.DueDate.Should().Be(new DateOnly(2026, 12, 1));
        a.Status.Should().Be(2);
        a.Priority.Should().Be("High");
        m.Notes.Should().BeEmpty();
    }

    [Theory]
    [InlineData("1")]
    [InlineData("0")]
    [InlineData("null")]
    [InlineData("\"minutes\"")]
    public void Another_document_type_is_not_minutes(string typeId)
    {
        var json = Minutes(root: r => r["document_type_id"] = JsonNode.Parse(typeId));
        MinutesReader.Read(json.ToJsonString()).FailureKind.Should().Be(ProjectMeetingRules.Kinds.NotMinutes);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("\"text\"")]
    public void Minutes_without_their_meeting_object_are_not_minutes(string meeting)
    {
        var json = Minutes(root: r => r["committee_meetings"] = JsonNode.Parse(meeting));
        MinutesReader.Read(json.ToJsonString()).FailureKind.Should().Be(ProjectMeetingRules.Kinds.NotMinutes);
        MinutesReader.Read(new JsonObject { ["document_type_id"] = 2 }.ToJsonString()).FailureKind.Should().Be(ProjectMeetingRules.Kinds.NotMinutes);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("{ not json")]
    [InlineData("[1,2]")]
    [InlineData("\"just text\"")]
    public void No_usable_json_is_an_empty_answer(string? data) =>
        MinutesReader.Read(data).FailureKind.Should().Be(ProjectMeetingRules.Kinds.EmptyAnswer);

    [Fact]
    public void A_type_id_written_as_text_is_accepted() =>
        Ok(Minutes(root: r => r["document_type_id"] = "2")).ActionItems.Should().HaveCount(1);

    [Fact]
    public void Wrong_types_empty_their_field_and_never_fail_the_import()
    {
        var m = Ok(Minutes(meeting: x =>
        {
            x["meeting_number"] = 5;
            x["meeting_date"] = 20261120;
            x["meeting_location"] = new JsonArray("a");
            x["committee_meeting_attendees"] = new JsonObject { ["name"] = "not a list" };
            x["committee_meeting_agenda_items"] = "not a list";
            x["committee_meeting_discussion_items"] = new JsonArray(7, "x", new JsonObject { ["title"] = 9, ["decision"] = "seven" });
            x["committee_meeting_action_items"] = new JsonArray(
                new JsonObject { ["action_description"] = 12, ["status"] = "In Progress", ["priority"] = 3, ["is_present"] = "yes" },
                new JsonObject { ["action_description"] = "Second", ["status"] = 9, ["planned_closure_date"] = 1, ["owner"] = new JsonObject() },
                new JsonObject { ["action_description"] = "Third", ["status"] = "3", ["priority"] = " low " });
        }, root: r => { r["is_confidential"] = "true"; r["document_title"] = 42; }));

        m.MeetingNumber.Should().BeNull();
        m.MeetingDate.Should().BeNull();
        m.Location.Should().BeNull();
        m.IsConfidential.Should().BeFalse();
        m.DocumentTitle.Should().BeNull();
        m.Attendees.Should().BeEmpty();
        m.AgendaItems.Should().BeEmpty();
        m.DiscussionItems.Should().ContainSingle().Which.Should().Match<CheckedDiscussionItem>(d => d.Title == null && d.Decision == 5);
        m.ActionItems.Should().HaveCount(3);
        m.ActionItems[0].Should().Match<CheckedActionItem>(a => a.Description == null && a.Status == 1 && a.Priority == null);
        m.ActionItems[1].Should().Match<CheckedActionItem>(a => a.Status == 1 && a.DueDate == null && a.Owner == null);
        m.ActionItems[2].Should().Match<CheckedActionItem>(a => a.Status == 3 && a.Priority == "Low");
    }

    [Fact]
    public void Missing_lists_and_fields_are_empty()
    {
        var m = Ok(new JsonObject { ["document_type_id"] = 2, ["committee_meetings"] = new JsonObject() });
        m.ActionItems.Should().BeEmpty();
        m.Attendees.Should().BeEmpty();
        m.AgendaItems.Should().BeEmpty();
        m.DiscussionItems.Should().BeEmpty();
        m.MeetingDate.Should().BeNull();
        m.DocumentTitle.Should().BeNull();
        m.Notes.Should().BeEmpty();
    }

    [Fact]
    public void Five_hundred_action_items_are_kept_up_to_the_cap_and_the_cut_is_said()
    {
        var m = Ok(Minutes(meeting: x =>
        {
            x["committee_meeting_action_items"] = new JsonArray(Enumerable.Range(1, 500)
                .Select(i => (JsonNode)new JsonObject { ["action_number"] = $"A{i}", ["action_description"] = $"Action {i}" }).ToArray());
            x["committee_meeting_attendees"] = new JsonArray(Enumerable.Range(1, 350)
                .Select(i => (JsonNode)new JsonObject { ["name"] = $"P{i}" }).ToArray());
            x["committee_meeting_discussion_items"] = new JsonArray(Enumerable.Range(1, 201)
                .Select(i => (JsonNode)new JsonObject { ["item_number"] = $"{i}" }).ToArray());
        }));

        m.ActionItems.Should().HaveCount(ProjectMeetingRules.MaxActionItems);
        m.ActionItems.Last().Number.Should().Be("A200");
        m.Attendees.Should().HaveCount(ProjectMeetingRules.MaxAttendees);
        m.DiscussionItems.Should().HaveCount(ProjectMeetingRules.MaxDiscussionItems);
        m.Notes.Should().BeEquivalentTo(
            "The minutes list 350 attendees; the first 300 are kept.",
            "The minutes list 201 discussion items; the first 200 are kept.",
            "The minutes list 500 action items; the first 200 are kept.");
    }

    [Fact]
    public void Markup_in_a_description_is_kept_as_literal_text()
    {
        const string markup = "<script>alert('x')</script> <b>Send</b> the <a href=\"javascript:x\">report</a> & {{ notes }}";
        var m = Ok(Minutes(meeting: x => x["committee_meeting_action_items"] = new JsonArray(
            new JsonObject { ["action_description"] = markup, ["owner"] = "<img src=x onerror=alert(1)>" })));

        m.ActionItems.Single().Description.Should().Be(markup);
        m.ActionItems.Single().Owner.Should().Be("<img src=x onerror=alert(1)>");
        // Round trip through the stored JSON gives the same text back.
        CheckedMinutes.FromJson(m.ToJson())!.ActionItems.Single().Description.Should().Be(markup);
    }

    [Theory]
    [InlineData("next week")]
    [InlineData("2026-13-01")]
    [InlineData("2026-02-30")]
    [InlineData("10/12/2026")]
    [InlineData("2026-12-10T10:00:00")]
    [InlineData("")]
    public void A_date_that_is_not_exactly_yyyy_MM_dd_is_null(string date)
    {
        var m = Ok(Minutes(meeting: x =>
        {
            x["meeting_date"] = date;
            x["committee_meeting_action_items"] = new JsonArray(new JsonObject { ["action_description"] = "x", ["planned_closure_date"] = date });
        }, root: r => r["document_date"] = date));
        m.MeetingDate.Should().BeNull();
        m.DocumentDate.Should().BeNull();
        m.ActionItems.Single().DueDate.Should().BeNull();
    }

    [Fact]
    public void Control_characters_and_direction_overrides_are_removed_and_lengths_cut()
    {
        var m = Ok(Minutes(meeting: x =>
        {
            x["meeting_number"] = "  4\u0000-\t2026\r\n ";
            x["meeting_location"] = "Room \u202Eevil\u202C 2";
            x["committee_meeting_action_items"] = new JsonArray(new JsonObject
            {
                ["action_description"] = "First line\r\n\r\n\r\nSecond\u0007 line\u2028third",
                ["notes"] = new string('n', 6000),
                ["owner"] = "Finance",
            });
        }));
        m.MeetingNumber.Should().Be("4 - 2026");
        m.Location.Should().Be("Room evil 2");
        var a = m.ActionItems.Single();
        a.Description.Should().Be("First line\n\nSecond line\nthird");
        a.Notes!.Length.Should().Be(ProjectMeetingRules.ExtractedTextMax);
        a.Owner.Should().Be("Finance");
    }

    [Fact]
    public void Text_the_reader_cannot_decode_empties_its_field_and_never_fails_the_import()
    {
        // A lone escaped surrogate: valid JSON syntax, but not text .NET can decode.
        var json = Minutes().ToJsonString().Replace("\"Finance\"", "\"Bad \\ud800 owner\"");
        json.Should().Contain("\\ud800");
        var m = MinutesReader.Read(json).Minutes!;
        m.ActionItems.Single().Owner.Should().BeNull();
        m.ActionItems.Single().Description.Should().Be("Prepare the report");
    }
}
