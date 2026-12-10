using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ActionTracker.Application.Features.ProjectMeetings;
using FluentAssertions;
using Xunit;

namespace ActionTracker.Tests.Unit.ProjectMeetings;

/// <summary>
/// WO-2026-14 MM-2 (Q6): the three parts of the ExtractData sample are embedded byte for byte — each
/// embedded file equals the bytes between its part's two marker lines in the reference file.
/// </summary>
public class MeetingExtractionPromptsTests
{
    private const string ReferenceRelativePath = "Docs/WO-2026-14-MoM-to-Actions/reference/ExtractData Sample - Committee Documents.txt";

    /// <summary>The reference file, found by walking up from the test's folder to the repository's.</summary>
    private static byte[] Reference()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, ReferenceRelativePath);
            if (File.Exists(candidate)) return File.ReadAllBytes(candidate);
        }
        throw new FileNotFoundException("The reference sample was not found above the test folder.", ReferenceRelativePath);
    }

    /// <summary>The bytes after the line "==== PART n: … ====" and before the line break ending at "==== END OF PART n ====".</summary>
    private static byte[] Part(byte[] reference, int n)
    {
        var text = Encoding.Latin1.GetString(reference);   // one char per byte: indexes are byte offsets
        var start = text.IndexOf($"==================== PART {n}:", StringComparison.Ordinal);
        start.Should().BeGreaterThan(0, $"part {n} has its opening line");
        start = text.IndexOf('\n', start) + 1;
        var end = text.IndexOf($"==================== END OF PART {n} ", start, StringComparison.Ordinal);
        end.Should().BeGreaterThan(start, $"part {n} has its closing line");
        if (text[end - 1] == '\n') end--;
        if (text[end - 1] == '\r') end--;
        return reference[start..end];
    }

    public static TheoryData<int, string> Parts() => new()
    {
        { 1, MeetingExtractionPrompts.SystemPromptResource },
        { 2, MeetingExtractionPrompts.InstructionsResource },
        { 3, MeetingExtractionPrompts.OutputSchemaResource },
    };

    [Theory]
    [MemberData(nameof(Parts))]
    public void Each_embedded_part_equals_the_reference_byte_for_byte(int part, string resource)
    {
        var expected = Part(Reference(), part);
        var embedded = MeetingExtractionPrompts.Bytes(resource);

        embedded.Length.Should().Be(expected.Length);
        Convert.ToHexString(SHA256.HashData(embedded)).Should().Be(Convert.ToHexString(SHA256.HashData(expected)));
        embedded.SequenceEqual(expected).Should().BeTrue();
    }

    [Fact]
    public void The_text_sent_is_the_embedded_bytes_and_the_schema_is_json()
    {
        var prompts = MeetingExtractionPrompts.Current;
        Encoding.UTF8.GetBytes(prompts.SystemPrompt).Should().Equal(MeetingExtractionPrompts.Bytes(MeetingExtractionPrompts.SystemPromptResource));
        Encoding.UTF8.GetBytes(prompts.Instructions).Should().Equal(MeetingExtractionPrompts.Bytes(MeetingExtractionPrompts.InstructionsResource));
        Encoding.UTF8.GetBytes(prompts.OutputSchema).Should().Equal(MeetingExtractionPrompts.Bytes(MeetingExtractionPrompts.OutputSchemaResource));

        using var schema = JsonDocument.Parse(prompts.OutputSchema);
        schema.RootElement.GetProperty("properties").TryGetProperty("committee_meetings", out _).Should().BeTrue();
        MeetingExtractionPrompts.Version.Should().Be("committee-sample-2026-12");
    }

    [Fact]
    public void The_reference_file_is_the_one_the_owner_supplied()
    {
        var reference = Reference();
        reference.Length.Should().Be(23_002);
        Convert.ToHexString(SHA256.HashData(reference)).ToLowerInvariant().Should().StartWith("e0c2cc7813706f23");
    }
}
