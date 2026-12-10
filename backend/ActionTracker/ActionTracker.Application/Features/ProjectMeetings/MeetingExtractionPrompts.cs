using System.Text;
using ActionTracker.Application.Features.DocumentAi;

namespace ActionTracker.Application.Features.ProjectMeetings;

/// <summary>
/// The fixed parts of every Extract Data call for minutes (WO-2026-14 MM-2, Q6): the system prompt,
/// the instructions and the output schema of <c>ExtractData Sample - Committee Documents.txt</c>,
/// parts 1–3, embedded byte for byte (a test compares them with the reference file; the files are
/// kept out of git's line-ending conversion). Sent as they are on every call — only the file changes.
/// </summary>
public static class MeetingExtractionPrompts
{
    /// <summary>Saved on each import (<c>ProjectMeeting.PromptVersion</c>).</summary>
    public const string Version = "committee-sample-2026-12";

    public const string SystemPromptResource = "ProjectMeetings.Prompts." + Version + ".system-prompt.txt";
    public const string InstructionsResource = "ProjectMeetings.Prompts." + Version + ".instructions.txt";
    public const string OutputSchemaResource = "ProjectMeetings.Prompts." + Version + ".output-schema.json";

    private static readonly Lazy<ExtractionPrompts> Loaded = new(() => new ExtractionPrompts
    {
        SystemPrompt = Text(SystemPromptResource),
        Instructions = Text(InstructionsResource),
        OutputSchema = Text(OutputSchemaResource),
    });

    /// <summary>The three parts as text (ASCII; sent as UTF-8, which is the same bytes).</summary>
    public static ExtractionPrompts Current => Loaded.Value;

    /// <summary>The embedded bytes of one part, exactly as stored.</summary>
    public static byte[] Bytes(string resourceName)
    {
        using var stream = typeof(MeetingExtractionPrompts).Assembly.GetManifestResourceStream(resourceName)
            ?? throw new InvalidOperationException($"The embedded prompt part '{resourceName}' is missing from the build.");
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }

    private static string Text(string resourceName) =>
        new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true).GetString(Bytes(resourceName));

    /// <summary>The names of the three embedded parts (for the build check).</summary>
    public static IReadOnlyList<string> ResourceNames { get; } =
        new[] { SystemPromptResource, InstructionsResource, OutputSchemaResource };
}
