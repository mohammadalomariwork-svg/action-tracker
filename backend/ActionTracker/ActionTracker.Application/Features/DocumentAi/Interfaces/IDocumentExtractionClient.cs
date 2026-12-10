namespace ActionTracker.Application.Features.DocumentAi.Interfaces;

/// <summary>
/// The ConverterAPI (WO-2026-14 MM-1; Infrastructure <c>ConverterApiClient</c>). Every call sends
/// <c>X-OBase-App: KUmmandCenter</c> and <c>X-OBase-Ref</c>; every call but
/// <see cref="GetServerTimeAsync"/> sends the key in <c>X-API-Key</c> — never in the address. No
/// redirect is followed. A read (<c>GetServerTime</c>, <c>GetCapabilities</c>, <c>GetJob</c>,
/// <c>GetJobResult</c>) is retried once when the connection fails; a call that sends a file never
/// is. Every answer of the service maps to a <see cref="ConverterResult{T}"/>; only the caller's
/// own cancellation throws.
/// </summary>
public interface IDocumentExtractionClient
{
    /// <summary>The health check (no key). Success = the service's text (time and host), at most 200 characters.</summary>
    Task<ConverterResult<string>> GetServerTimeAsync(DocumentAiConnection connection, string reference, CancellationToken ct = default);

    Task<ConverterResult<ConverterCapabilities>> GetCapabilitiesAsync(DocumentAiConnection connection, string reference, CancellationToken ct = default);

    /// <summary>StartExtractData with <c>outputFormat=json</c>; success = the job id. A 503 here may mean jobs are not set up on the server: the caller may then use <see cref="ExtractAsync"/> once.</summary>
    Task<ConverterResult<string>> StartExtractAsync(DocumentAiConnection connection, ExtractionRequest request, CancellationToken ct = default);

    Task<ConverterResult<ConverterJob>> GetJobAsync(DocumentAiConnection connection, string jobId, string reference, CancellationToken ct = default);

    Task<ConverterResult<ExtractionResult>> GetJobResultAsync(DocumentAiConnection connection, string jobId, string reference, CancellationToken ct = default);

    /// <summary>The direct ExtractData call (15-minute time-out) — only when StartExtract answered 503.</summary>
    Task<ConverterResult<ExtractionResult>> ExtractAsync(DocumentAiConnection connection, ExtractionRequest request, CancellationToken ct = default);
}
