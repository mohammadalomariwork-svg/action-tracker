using ActionTracker.Application.Features.ActionItems;
using ActionTracker.Application.Features.OutlookAddin;
using ActionTracker.Application.Features.OutlookAddin.DTOs;
using ActionTracker.Application.Features.OutlookAddin.Services;
using FluentAssertions;

namespace ActionTracker.Tests.Unit;

/// <summary>
/// WO-2026-13 O-2 (Q6, AM-3): the e-mail's text as kept (<see cref="EmailText"/>) and the e-mail block's
/// checks, the description cut and the action item's source reference (<see cref="EmailConversionRules"/>).
/// </summary>
public class EmailConversionRulesTests
{
    // ── EmailText.Clean ──────────────────────────────────────────────────────

    [Theory]
    [InlineData(null, "")]
    [InlineData("", "")]
    [InlineData("  \r\n\t ", "")]
    [InlineData("Hello", "Hello")]
    [InlineData("  Hello  ", "Hello")]
    public void Clean_trims_and_answers_blank_with_empty(string? input, string expected) =>
        EmailText.Clean(input).Should().Be(expected);

    [Fact]
    public void Clean_normalises_line_breaks_trailing_spaces_and_empty_lines()
    {
        EmailText.Clean("one  \r\ntwo\rthree\n\n\n\n\nfour \t\n")
            .Should().Be("one\ntwo\nthree\n\nfour");
    }

    [Fact]
    public void Clean_keeps_tabs_and_drops_other_control_characters()
    {
        EmailText.Clean("a\tb\u0000c\u0007d\u001Be").Should().Be("a\tbcde");
    }

    [Fact]
    public void Clean_removes_markup_with_script_style_and_comments_and_their_content()
    {
        var html = "<html><head><style>p { color: red }</style><script type=\"x\">alert('x')</script></head>"
            + "<body><!-- note --><p>First&nbsp;line</p><div>Second &amp; third</div>Line<br/>break<br>"
            + "<ul><li>one</li><li>two</li></ul><h2>Head</h2>tail</body></html>";

        EmailText.Clean(html).Should().Be("First line\nSecond & third\nLine\nbreak\none\ntwo\nHead\ntail");
    }

    [Fact]
    public void Clean_leaves_text_that_only_looks_like_markup()
    {
        // "<" not followed by a letter, "/" or "!" is not a tag; without a removed tag nothing is decoded.
        EmailText.Clean("if a < b and c > d, write &lt; for <").Should().Be("if a < b and c > d, write &lt; for <");
        EmailText.Clean("3 <= 4").Should().Be("3 <= 4");
    }

    [Fact]
    public void Clean_decodes_references_only_when_markup_was_removed()
    {
        EmailText.Clean("<b>Tom &amp; Jerry</b>").Should().Be("Tom & Jerry");
        EmailText.Clean("Tom &amp; Jerry").Should().Be("Tom &amp; Jerry");
    }

    [Fact]
    public void Clean_handles_an_unclosed_script_without_losing_the_rest()
    {
        // No closing tag: the block rule does not match; the opening tag alone is removed.
        EmailText.Clean("<script>text after").Should().Be("text after");
    }

    // ── EmailText.Cut ────────────────────────────────────────────────────────

    [Fact]
    public void Cut_returns_text_that_fits_unchanged()
    {
        EmailText.Cut("12345", 5, "…").Should().Be("12345");
    }

    [Fact]
    public void Cut_keeps_the_start_and_the_marker_within_the_limit()
    {
        var cut = EmailText.Cut(new string('x', 50), 20, " [more]");
        cut.Should().Be(new string('x', 13) + " [more]");
        cut.Length.Should().Be(20);
    }

    [Fact]
    public void Cut_never_splits_a_surrogate_pair()
    {
        var text = "abcd" + "😀" + "efgh";                 // the emoji is two chars at index 4 and 5
        var cut = EmailText.Cut(text, 6, "|");              // keep 5 → would end inside the pair
        cut.Should().Be("abcd|");
        cut.Length.Should().BeLessThanOrEqualTo(6);
    }

    [Fact]
    public void Cut_trims_trailing_spaces_before_the_marker()
    {
        EmailText.Cut("abc      defghij", 8, "|").Should().Be("abc|");
    }

    // ── EmailConversionRules.Check ───────────────────────────────────────────

    private static EmailMessageDto Mail(string? id = "<m1@ku.ac.ae>") => new()
    {
        InternetMessageId = id,
        ConversationId = "conv-1",
        Subject = "  Budget\r\n  review\t please ",
        SenderName = " Sender   Name ",
        SenderEmail = " sender@example.org ",
        ReceivedAt = new DateTime(2030, 6, 3, 21, 30, 0, DateTimeKind.Utc),
        BodyText = "<p>Body</p>",
    };

    [Fact]
    public void Check_refuses_a_missing_email_and_message_id_with_the_reason()
    {
        FluentActions.Invoking(() => EmailConversionRules.Check(null))
            .Should().Throw<EmailConversionRuleException>().WithMessage(EmailConversionRules.EmailRequired);
        FluentActions.Invoking(() => EmailConversionRules.Check(Mail(null)))
            .Should().Throw<EmailConversionRuleException>().WithMessage(OutlookAddinService.MessageIdRequired);
        FluentActions.Invoking(() => EmailConversionRules.Check(Mail("   ")))
            .Should().Throw<EmailConversionRuleException>().WithMessage(OutlookAddinService.MessageIdRequired);
        FluentActions.Invoking(() => EmailConversionRules.Check(Mail(new string('m', EmailLinkEntityTypes.InternetMessageIdMaxLength + 1))))
            .Should().Throw<EmailConversionRuleException>().WithMessage(OutlookAddinService.MessageIdTooLong);
    }

    [Fact]
    public void Check_refuses_an_overlong_conversation_id_or_sender_address()
    {
        var mail = Mail();
        mail.ConversationId = new string('c', EmailConversionRules.ConversationIdMaxLength + 1);
        FluentActions.Invoking(() => EmailConversionRules.Check(mail))
            .Should().Throw<EmailConversionRuleException>().WithMessage(EmailConversionRules.ConversationIdTooLong);

        mail = Mail();
        mail.SenderEmail = new string('s', EmailConversionRules.SenderEmailMaxLength + 1);
        FluentActions.Invoking(() => EmailConversionRules.Check(mail))
            .Should().Throw<EmailConversionRuleException>().WithMessage(EmailConversionRules.SenderEmailTooLong);
    }

    [Fact]
    public void Check_is_an_argument_exception_shown_in_every_environment()
    {
        var ex = FluentActions.Invoking(() => EmailConversionRules.Check(null)).Should().Throw<EmailConversionRuleException>().Which;
        ex.Should().BeAssignableTo<ArgumentException>();
        ex.Should().BeAssignableTo<ActionTracker.Application.Features.Projects.IUserFacingException>();
    }

    [Fact]
    public void Check_keeps_one_line_subject_and_name_trimmed_values_and_the_cleaned_text()
    {
        var origin = EmailConversionRules.Check(Mail());

        origin.InternetMessageId.Should().Be("<m1@ku.ac.ae>");
        origin.ConversationId.Should().Be("conv-1");
        origin.Subject.Should().Be("Budget review please");
        origin.SenderName.Should().Be("Sender Name");
        origin.SenderEmail.Should().Be("sender@example.org");
        origin.ReceivedAtUtc.Should().Be(new DateTime(2030, 6, 3, 21, 30, 0, DateTimeKind.Utc));
        origin.ReceivedAtUtc!.Value.Kind.Should().Be(DateTimeKind.Utc);
        origin.BodyText.Should().Be("Body");
        origin.BodyTextCut.Should().BeFalse();
    }

    [Fact]
    public void Check_answers_blank_optional_values_with_null()
    {
        var origin = EmailConversionRules.Check(new EmailMessageDto
        {
            InternetMessageId = "<m2@ku.ac.ae>", ConversationId = " ", Subject = "\r\n", SenderName = "",
            SenderEmail = "  ", BodyText = "<p> </p>",
        });

        origin.ConversationId.Should().BeNull();
        origin.Subject.Should().BeNull();
        origin.SenderName.Should().BeNull();
        origin.SenderEmail.Should().BeNull();
        origin.ReceivedAtUtc.Should().BeNull();
        origin.BodyText.Should().BeNull();
    }

    [Fact]
    public void Check_cuts_subject_and_sender_name_at_their_limits()
    {
        var mail = Mail();
        mail.Subject = new string('s', EmailConversionRules.SubjectMaxLength + 40);
        mail.SenderName = new string('n', EmailConversionRules.SenderNameMaxLength + 40);
        var origin = EmailConversionRules.Check(mail);
        origin.Subject!.Length.Should().Be(EmailConversionRules.SubjectMaxLength);
        origin.SenderName!.Length.Should().Be(EmailConversionRules.SenderNameMaxLength);
    }

    [Fact]
    public void Check_cuts_the_text_at_100000_characters_with_the_marker()
    {
        var mail = Mail();
        mail.BodyText = new string('b', EmailConversionRules.BodyTextMaxLength + 5_000);
        var origin = EmailConversionRules.Check(mail);

        origin.BodyTextCut.Should().BeTrue();
        origin.BodyText!.Length.Should().Be(EmailConversionRules.BodyTextMaxLength);
        origin.BodyText.Should().EndWith(EmailConversionRules.BodyTextCutMarker);

        mail.BodyText = new string('b', EmailConversionRules.BodyTextMaxLength);
        EmailConversionRules.Check(mail).BodyTextCut.Should().BeFalse();
    }

    [Fact]
    public void Check_reads_an_unspecified_time_as_utc_and_converts_a_local_one()
    {
        var mail = Mail();
        mail.ReceivedAt = new DateTime(2030, 6, 3, 8, 0, 0, DateTimeKind.Unspecified);
        EmailConversionRules.Check(mail).ReceivedAtUtc.Should().Be(new DateTime(2030, 6, 3, 8, 0, 0, DateTimeKind.Utc));

        var local = new DateTime(2030, 6, 3, 8, 0, 0, DateTimeKind.Local);
        mail.ReceivedAt = local;
        EmailConversionRules.Check(mail).ReceivedAtUtc.Should().Be(local.ToUniversalTime());
    }

    // ── Description ──────────────────────────────────────────────────────────

    [Fact]
    public void Description_keeps_a_missing_description_missing()
    {
        EmailConversionRules.Description(null, 100).Should().Be(((string?)null, false));
    }

    [Fact]
    public void Description_cleans_and_cuts_with_the_marker()
    {
        EmailConversionRules.Description("<p>Short</p>", 100).Should().Be(("Short", false));

        var (text, cut) = EmailConversionRules.Description(new string('d', 6_000), 5_000);
        cut.Should().BeTrue();
        text!.Length.Should().Be(5_000);
        text.Should().EndWith(EmailConversionRules.DescriptionCutMarker);
    }

    // ── SourceReference ──────────────────────────────────────────────────────

    private static EmailConversionRules.EmailOrigin Origin(string? name, string? email) =>
        new("<id>", null, null, name, email, null, null, false);

    [Fact]
    public void SourceReference_is_sender_and_day_either_alone_or_null()
    {
        var day = new DateTime(2030, 6, 4);
        EmailConversionRules.SourceReference(Origin("Sender Name", "s@example.org"), day).Should().Be("Sender Name, 2030-06-04");
        EmailConversionRules.SourceReference(Origin(null, "s@example.org"), day).Should().Be("s@example.org, 2030-06-04");
        EmailConversionRules.SourceReference(Origin("Sender Name", null), null).Should().Be("Sender Name");
        EmailConversionRules.SourceReference(Origin(null, null), day).Should().Be("2030-06-04");
        EmailConversionRules.SourceReference(Origin(null, null), null).Should().BeNull();
    }

    [Fact]
    public void SourceReference_fits_the_source_reference_limit_by_cutting_the_sender()
    {
        var reference = EmailConversionRules.SourceReference(
            Origin(new string('n', 300), null), new DateTime(2030, 6, 4))!;

        reference.Length.Should().Be(ActionItemSourceRules.ReferenceMaxLength);
        reference.Should().EndWith(", 2030-06-04");

        EmailConversionRules.SourceReference(Origin(new string('n', 300), null), null)!
            .Length.Should().Be(ActionItemSourceRules.ReferenceMaxLength);
    }
}
