namespace ActionTracker.Application.Features.DocumentAi.DTOs;

/// <summary>
/// <c>GET /api/document-ai-config</c> (WO-2026-14 MM-1). Never the key in any form: only
/// <see cref="HasApiKey"/>.
/// </summary>
public sealed class DocumentAiConfigDto
{
    /// <summary>"" = not set.</summary>
    public string BaseUrl { get; set; } = string.Empty;

    /// <summary>The saved switch.</summary>
    public bool IsEnabled { get; set; }

    /// <summary>What users get (<c>GET /api/document-ai/status</c>): switched on and <see cref="Problems"/> empty.</summary>
    public bool IsActive { get; set; }

    public int MaxWaitMinutes { get; set; }
    public int ImportsPerUserPerHour { get; set; }

    public bool HasApiKey { get; set; }

    /// <summary>False while <see cref="Problems"/> holds anything: a save that turns the feature on is refused (422).</summary>
    public bool CanEnable { get; set; }

    /// <summary>Why the feature cannot be on, in words (e.g. the server has no secret-protection key).</summary>
    public IReadOnlyList<string> Problems { get; set; } = Array.Empty<string>();

    public DateTime? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
}

/// <summary>
/// <c>PUT /api/document-ai-config</c>. Every field: missing keeps the saved value. A missing or
/// blank <see cref="ApiKey"/> keeps the saved key. <see cref="BaseUrl"/> "" removes the address.
/// </summary>
public sealed class UpdateDocumentAiConfigDto
{
    public string? BaseUrl { get; set; }
    public string? ApiKey { get; set; }
    public bool? IsEnabled { get; set; }
    public int? MaxWaitMinutes { get; set; }
    public int? ImportsPerUserPerHour { get; set; }

    public override string ToString() => "UpdateDocumentAiConfigDto";
}

/// <summary><c>GET /api/document-ai/status</c> — any signed-in user; nothing else.</summary>
public sealed class DocumentAiStatusDto
{
    public bool Enabled { get; set; }
}

/// <summary>
/// <c>POST /api/document-ai-config/test</c>: GetServerTime (no key), then GetCapabilities (with the
/// saved key). Nothing is sent but those two calls. Each step's answer in the application's words.
/// </summary>
public sealed class DocumentAiTestResultDto
{
    /// <summary>Both calls succeeded.</summary>
    public bool Ok { get; set; }

    public DateTime TestedAt { get; set; }
    public string BaseUrl { get; set; } = string.Empty;

    /// <summary>GetServerTime answered; null = not tried (no address).</summary>
    public bool? Reachable { get; set; }

    /// <summary>GetServerTime's text (time and host).</summary>
    public string? ServerTime { get; set; }

    /// <summary>GetCapabilities accepted the key; null = not tried.</summary>
    public bool? KeyAccepted { get; set; }

    public IReadOnlyList<string> DocumentExtensions { get; set; } = Array.Empty<string>();
    public int? MaxPdfSizeMB { get; set; }
    public int? MaxPagesLimit { get; set; }

    /// <summary>Both <c>.pdf</c> and <c>.docx</c> are in <see cref="DocumentExtensions"/> (WO-2026-14 Q5).</summary>
    public bool? ReadsPdfAndDocx { get; set; }

    /// <summary>Always set: the job calls cannot be checked without sending a file.</summary>
    public string JobsNote { get; set; } = DocumentAiTestNotes.Jobs;

    /// <summary>The first step that failed; null when <see cref="Ok"/>.</summary>
    public DocumentAiTestFailureDto? Failure { get; set; }
}

public sealed class DocumentAiTestFailureDto
{
    /// <summary><c>address</c>, <c>serverTime</c>, <c>apiKey</c> (no key saved or not readable here) or <c>capabilities</c>.</summary>
    public string Step { get; set; } = string.Empty;

    /// <summary>The failure kind's name (e.g. <c>Unauthorized</c>); null for <c>address</c> / <c>apiKey</c>.</summary>
    public string? Kind { get; set; }

    public int? StatusCode { get; set; }

    /// <summary>The application's sentence.</summary>
    public string Message { get; set; } = string.Empty;

    /// <summary>The document service's own message, plain text, the key removed (administrators only).</summary>
    public string? ServiceMessage { get; set; }
}

public static class DocumentAiTestNotes
{
    public const string Jobs =
        "Whether the job calls (StartExtractData) are set up on the document service cannot be known without sending a file; the first import will show it.";
}
