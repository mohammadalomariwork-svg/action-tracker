using System.ComponentModel.DataAnnotations;
using System.Reflection;
using ActionTracker.Application.Features.ActionItems;
using ActionTracker.Application.Features.ActionItems.DTOs;
using ActionTracker.Application.Features.CommitteeInbox;
using ActionTracker.Application.Features.CommitteeInbox.DTOs;
using ActionTracker.Domain.Entities;
using ActionTracker.Domain.Enums;
using ActionTracker.Infrastructure.Services;
using FluentAssertions;
using Xunit;

namespace ActionTracker.Tests.Unit.CommitteeInbox;

/// <summary>
/// WO-2026-15 CM-1 — <see cref="CommitteeInboxRules"/>: the text offered to the Create form, the
/// source, the lines written back, the query = function pairs (whose row, open), and that the SQL of
/// <see cref="CommitteeInboxWriter"/> writes the same markers and touches only the read flag, the read
/// date and the notes.
/// </summary>
public class CommitteeInboxRulesTests
{
    private static CommitteeInboxRow Row(
        string email = "someone@ku.ac.ae", string? empNo = null, bool isRead = false, string? notes = null) => new()
    {
        InboxId = 1, ActionId = 10, UserEmail = email, EmpNo = empNo, CommitteeCode = "CMT-01",
        CommitteeName = "Committee", MeetingNumber = "5", MeetingDate = new DateTime(2026, 11, 24),
        ActionNumber = "3", ActionDescription = "Text", SentDate = new DateTime(2026, 12, 8, 9, 0, 0),
        IsRead = isRead, Notes = notes,
    };

    // ── Text offered to the form ─────────────────────────────────────────────

    [Fact]
    public void The_title_is_the_first_non_empty_line_with_spaces_collapsed()
    {
        CommitteeInboxRules.SuggestedTitle("\r\n  Prepare   the\tbudget  \r\nSecond line", "3")
            .Should().Be("Prepare the budget");
        CommitteeInboxRules.SuggestedTitle("One\u0007 line", null).Should().Be("One line");
    }

    [Fact]
    public void A_long_first_line_is_cut_at_a_word_with_an_ellipsis_within_the_item_limit()
    {
        var words = string.Join(' ', Enumerable.Repeat("budgeting", 60));   // 599 characters
        var title = CommitteeInboxRules.SuggestedTitle(words, "3");

        title.Length.Should().BeLessThanOrEqualTo(CommitteeInboxRules.TitleMaxLength);
        title.Should().EndWith("budgeting…");

        var oneWord = new string('x', 400);
        CommitteeInboxRules.SuggestedTitle(oneWord, null).Should().Be(new string('x', 254) + "…");
    }

    [Fact]
    public void An_empty_text_gives_a_title_from_the_action_number()
    {
        CommitteeInboxRules.SuggestedTitle("  \r\n ", " 7 ").Should().Be("Committee action 7");
        CommitteeInboxRules.SuggestedTitle(null, null).Should().Be("Committee action");
    }

    [Fact]
    public void The_description_keeps_line_breaks_and_drops_other_control_characters()
    {
        var (text, cut) = CommitteeInboxRules.SuggestedDescription("  Line one\r\nLine\u0000 two\rLine three  ");
        text.Should().Be("Line one\nLine two\nLine three");
        cut.Should().BeFalse();
    }

    [Fact]
    public void A_long_description_is_cut_to_the_item_limit_with_what_was_left_out_noted()
    {
        var text = new string('a', 6200);
        var (description, cut) = CommitteeInboxRules.SuggestedDescription(text);

        cut.Should().BeTrue();
        description.Length.Should().Be(CommitteeInboxRules.DescriptionMaxLength);
        var kept = description.IndexOf('\n');
        description.Should().EndWith(
            $"\n\n[{(6200 - kept).ToString("N0", System.Globalization.CultureInfo.InvariantCulture)} more characters are in the committees system.]");
        (6200 - kept).Should().BeGreaterThan(1000, "the note says 1,2xx with a thousands separator in every culture");
        description[..kept].Should().Be(new string('a', kept));

        CommitteeInboxRules.SuggestedDescription(new string('b', 5000)).Cut.Should().BeFalse();
    }

    [Theory]
    [InlineData("High", ActionPriority.High)]
    [InlineData(" critical ", ActionPriority.Critical)]
    [InlineData("LOW", ActionPriority.Low)]
    [InlineData("medium", ActionPriority.Medium)]
    public void Their_priority_word_becomes_ours(string word, ActionPriority expected) =>
        CommitteeInboxRules.SuggestedPriority(word).Should().Be(expected);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Urgent")]
    [InlineData("2")]
    public void Any_other_priority_word_suggests_nothing(string? word) =>
        CommitteeInboxRules.SuggestedPriority(word).Should().BeNull();

    // ── Source (Q6) ──────────────────────────────────────────────────────────

    [Fact]
    public void The_reference_names_the_committee_meeting_and_action_and_fits_the_source_rule()
    {
        CommitteeInboxRules.SourceReference(Row()).Should().Be("CMT-01, Meeting 5, Action 3");

        var partial = Row();
        partial.MeetingNumber = null;
        partial.ActionNumber = "  ";
        CommitteeInboxRules.SourceReference(partial).Should().Be("CMT-01");

        var long_ = Row();
        long_.CommitteeCode = new string('C', 300);
        var reference = CommitteeInboxRules.SourceReference(long_);
        reference.Length.Should().Be(ActionItemSourceRules.ReferenceMaxLength);
        ActionItemSourceRules.ReferenceFits(reference).Should().BeTrue();
    }

    [Fact]
    public void The_meeting_date_is_the_source_date_unless_it_is_after_today()
    {
        var today = new DateTime(2026, 12, 10);
        CommitteeInboxRules.SourceDate(new DateTime(2026, 11, 24), today).Should().Be(new DateTime(2026, 11, 24));
        CommitteeInboxRules.SourceDate(today, today).Should().Be(today);
        CommitteeInboxRules.SourceDate(new DateTime(2026, 12, 11), today).Should().BeNull();
    }

    // ── What is written back (Q4 / Q5) ───────────────────────────────────────

    [Fact]
    public void The_converted_line_names_the_item_its_code_the_user_and_the_UTC_time()
    {
        var id = Guid.Parse("6f9b2c1e-0000-4000-8000-000000000001");
        var line = CommitteeInboxRules.ConvertedLine(id, "ACT-2026-001", "user-1", new DateTime(2026, 12, 10, 8, 5, 9, DateTimeKind.Utc));

        line.Should().Be("KUMMAND_ACTION_ID=6f9b2c1e-0000-4000-8000-000000000001;CODE=ACT-2026-001;BY=user-1;AT=2026-12-10T08:05:09Z");
        line.Should().StartWith(CommitteeInboxRules.OriginMarker(id), "committee-origin finds the row by this part");
        CommitteeInboxRules.IsMarked(line).Should().BeTrue();
    }

    [Fact]
    public void The_dismissed_line_keeps_the_reason_last_on_one_line()
    {
        var line = CommitteeInboxRules.DismissedLine("user-1", new DateTime(2026, 12, 10, 8, 5, 9, DateTimeKind.Utc), " Not\r\nours,\tsee   CMT ");
        line.Should().Be("KUMMAND_DISMISSED;BY=user-1;AT=2026-12-10T08:05:09Z;REASON=Not ours, see CMT");

        CommitteeInboxRules.DismissedLine("u", new DateTime(2026, 12, 10, 0, 0, 0, DateTimeKind.Utc), null)
            .Should().EndWith(";REASON=");
        CommitteeInboxRules.IsMarked(line).Should().BeTrue();
    }

    [Fact]
    public void A_reason_over_200_characters_is_refused()
    {
        CommitteeInboxRules.CleanReason(new string('r', 200)).Should().HaveLength(200);
        var act = () => CommitteeInboxRules.CleanReason(new string('r', 201));
        act.Should().Throw<ArgumentException>().WithMessage(CommitteeInboxRules.ReasonTooLong);
    }

    [Fact]
    public void A_line_is_appended_on_a_new_line_after_their_notes()
    {
        CommitteeInboxRules.AppendNotes(null, "L").Should().Be("L");
        CommitteeInboxRules.AppendNotes("", "L").Should().Be("L");
        CommitteeInboxRules.AppendNotes("Their note", "L").Should().Be("Their note\r\nL");
        CommitteeInboxRules.AppendNotes("A\r\nB", "L").Should().Be("A\r\nB\r\nL");
    }

    [Fact]
    public void The_reason_for_a_409_names_what_happened()
    {
        CommitteeInboxRules.HandledReason(Row(notes: "x\r\nKUMMAND_ACTION_ID=1;")).Should().Be(CommitteeInboxRules.AlreadyConverted);
        CommitteeInboxRules.HandledReason(Row(notes: "KUMMAND_DISMISSED;BY=u")).Should().Be(CommitteeInboxRules.AlreadyDismissed);
        CommitteeInboxRules.HandledReason(Row(isRead: true)).Should().Be(CommitteeInboxRules.AlreadyHandled);
    }

    // ── Open: the query and the function ─────────────────────────────────────

    public static TheoryData<bool, string?, bool> OpenCases => new()
    {
        { false, null, true },
        { false, "", true },
        { false, "Their own note", true },
        { true, null, false },                                                  // read in their system
        { false, "Note\r\nKUMMAND_ACTION_ID=abc;CODE=ACT-1", false },           // converted, read flag reset there
        { false, "KUMMAND_DISMISSED;BY=u;AT=x;REASON=", false },                // dismissed, read flag reset there
        { true, "KUMMAND_ACTION_ID=abc;", false },
    };

    [Theory]
    [MemberData(nameof(OpenCases))]
    public void Open_is_the_same_rule_as_a_query_and_as_a_function(bool isRead, string? notes, bool expected)
    {
        var row = Row(isRead: isRead, notes: notes);
        CommitteeInboxRules.IsOpen(row).Should().Be(expected);
        new[] { row }.AsQueryable().Where(CommitteeInboxRules.Open).Any().Should().Be(expected);
    }

    [Fact]
    public void A_marker_in_any_case_closes_the_row_as_the_database_compares_it()
    {
        // SQL Server's case-insensitive collation finds the marker in any case; so does the function.
        CommitteeInboxRules.IsOpen(Row(notes: "kummand_action_id=abc;")).Should().BeFalse();
        CommitteeInboxRules.IsOpen(Row(notes: "Kummand_Dismissed;")).Should().BeFalse();
    }

    // ── Whose row (Q2): the query and the function ───────────────────────────

    private static readonly ApplicationUser[] Accounts =
    {
        new() { Id = "me", Email = "Me@KU.ac.ae", IsActive = true },
        new() { Id = "other", Email = "other@ku.ac.ae", IsActive = true },
        new() { Id = "gone", Email = "left@ku.ac.ae", IsActive = false },
    };

    public static TheoryData<string, string?, bool> AddressCases => new()
    {
        { "me@ku.ac.ae", null, true },                      // the account's e-mail
        { "  ME@KU.AC.AE ", null, true },                   // any case, trimmed
        { "old.address@ku.ac.ae", "1234", true },           // an address of nobody, my employee number
        { "old.address@ku.ac.ae", " 1234 ", true },
        { "left@ku.ac.ae", "1234", true },                  // an inactive account's address, my number
        { "other@ku.ac.ae", "1234", false },                // someone else's active account wins
        { "old.address@ku.ac.ae", "9999", false },          // not my number
        { "old.address@ku.ac.ae", null, false },
        { "other@ku.ac.ae", null, false },
    };

    [Theory]
    [MemberData(nameof(AddressCases))]
    public void Whose_row_is_the_same_rule_as_a_query_and_as_a_function(string userEmail, string? empNo, bool expected)
    {
        const string me = "me@ku.ac.ae";
        var empNos = new[] { "1234" };
        var row = Row(email: userEmail, empNo: empNo);
        var activeAddresses = Accounts.Where(a => a.IsActive).Select(a => a.Email!.Trim().ToLowerInvariant()).ToHashSet();

        CommitteeInboxRules.IsAddressedTo(row, me, empNos, activeAddresses.Contains).Should().Be(expected);
        new[] { row }.AsQueryable()
            .Where(CommitteeInboxRules.AddressedTo(me, empNos, Accounts.AsQueryable()))
            .Any().Should().Be(expected);
    }

    [Fact]
    public void The_caller_address_is_compared_in_lower_case_and_trimmed()
    {
        CommitteeInboxRules.NormalizeEmail("  Me@KU.ac.ae ").Should().Be("me@ku.ac.ae");
        CommitteeInboxRules.NormalizeEmail(" ").Should().BeNull();
        CommitteeInboxRules.NormalizeEmail(null).Should().BeNull();
    }

    // ── Limits and the writer's SQL ──────────────────────────────────────────

    private static int MaxLengthOf<T>(string property) =>
        typeof(T).GetProperty(property)!.GetCustomAttribute<MaxLengthAttribute>()!.Length;

    [Fact]
    public void The_limits_are_the_item_form_s_and_the_source_rule_s()
    {
        CommitteeInboxRules.TitleMaxLength.Should().Be(MaxLengthOf<ActionItemCreateDto>(nameof(ActionItemCreateDto.Title)));
        CommitteeInboxRules.DescriptionMaxLength.Should().Be(MaxLengthOf<ActionItemCreateDto>(nameof(ActionItemCreateDto.Description)));
        CommitteeInboxRules.ReferenceMaxLength.Should().Be(ActionItemSourceRules.ReferenceMaxLength);

        MaxLengthOf<CommitteeInboxConvertDto>(nameof(CommitteeInboxConvertDto.Title)).Should().Be(CommitteeInboxRules.TitleMaxLength);
        MaxLengthOf<CommitteeInboxConvertDto>(nameof(CommitteeInboxConvertDto.Description)).Should().Be(CommitteeInboxRules.DescriptionMaxLength);
        MaxLengthOf<CommitteeInboxDismissDto>(nameof(CommitteeInboxDismissDto.Reason)).Should().Be(CommitteeInboxRules.DismissReasonMaxLength);
    }

    [Fact]
    public void The_writer_s_SQL_uses_the_same_markers_and_touches_only_the_read_flag_date_and_notes()
    {
        CommitteeInboxWriter.OpenCondition.Should().Contain($"N'{CommitteeInboxRules.ConvertedMarker}'")
            .And.Contain($"N'{CommitteeInboxRules.DismissedMarker}'").And.Contain("[IsRead] = 0");
        CommitteeInboxWriter.AppendedNotes.Should().Contain("NCHAR(13) + NCHAR(10)");
        CommitteeInboxRules.NotesSeparator.Should().Be("\r\n");

        CommitteeInboxWriter.ClaimSql.Should().Be(
            "UPDATE [dbo].[CMT_ActionsInbox] SET [IsRead] = 1, [ReadDate] = SYSDATETIME() WHERE [InboxId] = @id AND "
            + CommitteeInboxWriter.OpenCondition);
        CommitteeInboxWriter.DismissSql.Should().StartWith(
            "UPDATE [dbo].[CMT_ActionsInbox] SET [IsRead] = 1, [ReadDate] = SYSDATETIME(), [Notes] = ")
            .And.EndWith("WHERE [InboxId] = @id AND " + CommitteeInboxWriter.OpenCondition);
        CommitteeInboxWriter.CompleteSql.Should().StartWith("UPDATE [dbo].[CMT_ActionsInbox] SET [Notes] = ")
            .And.EndWith("WHERE [InboxId] = @id AND [IsRead] = 1");

        foreach (var sql in new[] { CommitteeInboxWriter.ClaimSql, CommitteeInboxWriter.CompleteSql, CommitteeInboxWriter.DismissSql })
        {
            sql.Should().StartWith("UPDATE ");
            foreach (var word in new[] { "DELETE", "INSERT", "ALTER", "DROP", "TRUNCATE", "MERGE", "CREATE" })
                sql.ToUpperInvariant().Should().NotContain(word);
            var set = sql[(sql.IndexOf(" SET ", StringComparison.Ordinal) + 5)..sql.IndexOf(" WHERE ", StringComparison.Ordinal)];
            System.Text.RegularExpressions.Regex.Matches(set, @"\[(\w+)\] = ")
                .Select(m => m.Groups[1].Value)
                .Should().BeSubsetOf(new[] { "IsRead", "ReadDate", "Notes" });
        }
    }
}
