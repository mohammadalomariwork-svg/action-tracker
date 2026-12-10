using ActionTracker.Application.Features.DocumentAi;
using ActionTracker.Application.Features.ProjectMeetings;
using ActionTracker.Application.Features.ProjectPeople.Interfaces;
using ActionTracker.Domain.Enums;
using FluentAssertions;
using Xunit;

namespace ActionTracker.Tests.Unit.ProjectMeetings;

/// <summary>WO-2026-14 MM-2: the pure rules — titles, descriptions, files, sentences, flags, the stale rule.</summary>
public class ProjectMeetingRulesTests
{
    private static readonly byte[] Pdf = "%PDF-1.7\n"u8.ToArray();
    private static readonly byte[] Zip = "PK\u0003\u0004rest"u8.ToArray();
    private const string PdfType = "application/pdf";
    private const string DocxType = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";

    [Fact]
    public void The_title_is_the_description_on_one_line_cut_at_a_word_with_an_ellipsis()
    {
        ProjectMeetingRules.ActionTitle("Send the\nreport", 1).Should().Be("Send the report");
        ProjectMeetingRules.ActionTitle(null, 3).Should().Be("Action 3");
        ProjectMeetingRules.ActionTitle("   ", 4).Should().Be("Action 4");

        var words = string.Join(' ', Enumerable.Repeat("milestone", 60));    // 599 characters
        var title = ProjectMeetingRules.ActionTitle(words, 1);
        title.Length.Should().BeLessThanOrEqualTo(ProjectMeetingRules.ActionTitleMax);
        title.Should().EndWith("milestone…");

        var oneWord = new string('x', 400);
        ProjectMeetingRules.ActionTitle(oneWord, 1).Should().Be(new string('x', 254) + "…");
    }

    [Fact]
    public void The_description_keeps_its_source_line_whole_and_fits_the_column()
    {
        var d = ProjectMeetingRules.ActionDescription("Do it.", "Soon.", "Board 3", new DateOnly(2026, 11, 20), "2", "Budget");
        d.Should().Be("Do it.\n\nNotes: Soon.\n\nFrom the minutes of Board 3 (2026-11-20), discussion item 2: Budget.");

        ProjectMeetingRules.ActionDescription(null, null, "Board 3", null, null, null).Should().Be("From the minutes of Board 3.");

        var longText = ProjectMeetingRules.ActionDescription(new string('d', 4000), new string('n', 4000), "Board", null, "1", null);
        longText.Length.Should().BeLessThanOrEqualTo(ProjectMeetingRules.ActionDescriptionMax);
        longText.Should().EndWith("…\n\nFrom the minutes of Board, discussion item 1.");
    }

    [Theory]
    [InlineData("minutes.pdf", PdfType, "pdf", null)]
    [InlineData("MINUTES.PDF", PdfType, "pdf", null)]
    [InlineData("minutes.docx", DocxType, "zip", null)]
    [InlineData("minutes.doc", "application/msword", "pdf", ProjectMeetingRules.FileTypeMessage)]
    [InlineData("minutes.png", "image/png", "pdf", ProjectMeetingRules.FileTypeMessage)]
    [InlineData("minutes", PdfType, "pdf", ProjectMeetingRules.FileTypeMessage)]
    [InlineData("minutes.pdf", "text/html", "pdf", ProjectMeetingRules.FileTypeMessage)]
    [InlineData("minutes.pdf", PdfType, "zip", ProjectMeetingRules.FileContentMessage)]
    [InlineData("minutes.docx", DocxType, "pdf", ProjectMeetingRules.FileContentMessage)]
    [InlineData("", PdfType, "pdf", ProjectMeetingRules.FileMissingMessage)]
    public void File_rules(string name, string type, string head, string? expected) =>
        ProjectMeetingRules.FileProblem(name, type, 100, head == "pdf" ? Pdf : Zip).Should().Be(expected);

    [Fact]
    public void Empty_and_oversized_files_are_refused()
    {
        ProjectMeetingRules.FileProblem("m.pdf", PdfType, 0, Pdf).Should().Be(ProjectMeetingRules.FileEmptyMessage);
        ProjectMeetingRules.FileProblem("m.pdf", PdfType, 10 * 1024 * 1024 + 1, Pdf).Should().Be(ProjectMeetingRules.FileSizeMessage);
        ProjectMeetingRules.FileProblem("m.pdf", PdfType, 10 * 1024 * 1024, Pdf).Should().BeNull();
    }

    [Fact]
    public void The_service_gets_a_neutral_file_name() =>
        (ProjectMeetingRules.ServiceFileName("Board – confidential.PDF"), ProjectMeetingRules.ServiceFileName("x.docx"))
            .Should().Be(("minutes.pdf", "minutes.docx"));

    [Fact]
    public void Every_failure_kind_has_the_applications_sentence()
    {
        foreach (var kind in Enum.GetValues<ConverterFailureKind>())
            ProjectMeetingRules.FailureSentence(kind.ToString()).Should().Be(ConverterMessages.For(kind));

        ProjectMeetingRules.FailureSentence(ProjectMeetingRules.Kinds.NotMinutes).Should().Be("This document was not recognised as meeting minutes.");
        ProjectMeetingRules.FailureSentence(ProjectMeetingRules.Kinds.WaitExceeded).Should().Be(ConverterMessages.TimedOutDuringImport);
        foreach (var own in new[]
                 {
                     ProjectMeetingRules.Kinds.EmptyAnswer, ProjectMeetingRules.Kinds.Interrupted, ProjectMeetingRules.Kinds.ServiceRestarted,
                     ProjectMeetingRules.Kinds.FeatureOff, ProjectMeetingRules.Kinds.NotQueued, ProjectMeetingRules.Kinds.NoFile,
                 })
            ProjectMeetingRules.FailureSentence(own).Should().NotBeNullOrWhiteSpace().And.NotBe(ConverterMessages.For(ConverterFailureKind.ModelFailed));
    }

    [Fact]
    public void A_restart_of_the_service_is_recognised_from_the_jobs_error()
    {
        ProjectMeetingRules.IsServiceRestart("The server restarted before the job finished.").Should().BeTrue();
        ProjectMeetingRules.IsServiceRestart("Model failed").Should().BeFalse();
        ProjectMeetingRules.IsServiceRestart(null).Should().BeFalse();
    }

    private static ProjectAccess Access(ProjectStatus status, bool manages) =>
        new(Guid.NewGuid(), Guid.NewGuid(), status, WorkspaceLevel: true, IsLeadProjectManager: manages,
            IsAdditionalProjectManager: false, IsSponsor: false, IsViewer: !manages, IsTeamMember: false);

    [Fact]
    public void Import_retry_and_delete_flags()
    {
        var manager = Access(ProjectStatus.Active, manages: true);
        var closed = Access(ProjectStatus.Completed, manages: true);
        var viewer = Access(ProjectStatus.Active, manages: false);

        ProjectMeetingRules.CanImport(manager).Should().BeTrue();
        ProjectMeetingRules.CanImport(closed).Should().BeFalse();
        ProjectMeetingRules.CanImport(viewer).Should().BeFalse();

        ProjectMeetingRules.CanRetry(manager, ProjectMeetingStatus.Failed, "u1", "U1").Should().BeTrue();
        ProjectMeetingRules.CanRetry(manager, ProjectMeetingStatus.Failed, "u1", "u2").Should().BeFalse();
        ProjectMeetingRules.CanRetry(manager, ProjectMeetingStatus.ReadyForReview, "u1", "u1").Should().BeFalse();
        ProjectMeetingRules.CanRetry(closed, ProjectMeetingStatus.Failed, "u1", "u1").Should().BeFalse();
        ProjectMeetingRules.CanRetry(viewer, ProjectMeetingStatus.Failed, "u1", "u1").Should().BeFalse();

        ProjectMeetingRules.CanDelete(closed).Should().BeTrue();
        ProjectMeetingRules.CanDelete(viewer).Should().BeFalse();
    }

    [Fact]
    public void An_import_is_in_progress_until_it_is_stale()
    {
        var now = new DateTime(2026, 12, 10, 12, 0, 0, DateTimeKind.Utc);
        ProjectMeetingRules.IsInProgress(ProjectMeetingStatus.Processing, now.AddMinutes(-134), now).Should().BeTrue();
        ProjectMeetingRules.IsInProgress(ProjectMeetingStatus.Processing, now.AddMinutes(-135), now).Should().BeFalse();
        ProjectMeetingRules.IsStale(ProjectMeetingStatus.Processing, now.AddMinutes(-135), now).Should().BeTrue();
        ProjectMeetingRules.IsInProgress(ProjectMeetingStatus.Failed, now, now).Should().BeFalse();
    }

    [Fact]
    public void Plain_text_drops_unpaired_surrogates_and_keeps_pairs()
    {
        ProjectMeetingRules.Line("Bad \uD800 surrogate \uDC00x", 50).Should().Be("Bad surrogate x");
        ProjectMeetingRules.Line("ok " + char.ConvertFromUtf32(0x1F600), 50).Should().Be("ok " + char.ConvertFromUtf32(0x1F600));
        ProjectMeetingRules.Line("\t \r\n", 50).Should().BeNull();
        ProjectMeetingRules.Text("a\r\nb\rc\u2029d", 50).Should().Be("a\nb\nc\nd");
    }

    [Fact]
    public void Cutting_never_splits_a_surrogate_pair()
    {
        var text = "ab" + char.ConvertFromUtf32(0x1F600) + "cd";   // a, b, high, low, c, d
        ProjectMeetingRules.Cut(text, 3).Should().Be("ab");
        ProjectMeetingRules.Cut(text, 4).Should().Be("ab" + char.ConvertFromUtf32(0x1F600));
    }

    [Fact]
    public void The_limit_message_names_the_minute_the_next_import_may_start() =>
        ProjectMeetingRules.LimitMessage(10, new DateTime(2026, 12, 10, 14, 5, 30, DateTimeKind.Utc))
            .Should().Be("You can import at most 10 minutes files an hour. The next import can start at 14:05 UTC.");
}
