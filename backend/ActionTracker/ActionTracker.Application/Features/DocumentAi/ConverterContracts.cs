namespace ActionTracker.Application.Features.DocumentAi;

/// <summary>The ConverterAPI calls the client makes (WO-2026-14 Appendix A).</summary>
public enum ConverterOperation
{
    GetServerTime,
    GetCapabilities,
    StartExtract,
    GetJob,
    GetJobResult,
    Extract,
}

/// <summary>
/// What went wrong, in the application's terms. The first eleven are the work order's (MM-1);
/// <see cref="Unreachable"/>, <see cref="TimedOut"/> and <see cref="WrongAddress"/> cover a call
/// that got no answer from the document service at all (owner answer 3).
/// </summary>
public enum ConverterFailureKind
{
    Unauthorized,
    TooLarge,
    TooLong,
    Unsupported,
    NoText,
    ModelFailed,
    Unavailable,
    JobNotFinished,
    JobExpired,
    JobNotFound,
    Invalid,
    /// <summary>No answer: the name did not resolve, the connection or the TLS handshake failed.</summary>
    Unreachable,
    /// <summary>No answer within the call's time-out (100 seconds; 15 minutes for the direct Extract).</summary>
    TimedOut,
    /// <summary>The address answers, but not as the document service: 404 on a call that is not a job's, a redirect (never followed), or a page instead of JSON.</summary>
    WrongAddress,
}

/// <summary>A failed call. Carries nothing of a document and never the key.</summary>
public sealed class ConverterFailure
{
    public required ConverterFailureKind Kind { get; init; }
    public required ConverterOperation Operation { get; init; }

    /// <summary>The HTTP status, when an answer came.</summary>
    public int? StatusCode { get; init; }

    /// <summary>
    /// The document service's own <c>message</c> (or <c>error.message</c> / <c>title</c>), as plain
    /// text of at most 500 characters, with the API key removed. Kept for the administrator's test
    /// and for the case below; never shown to an end user in place of <see cref="Sentence"/>.
    /// </summary>
    public string? ServiceMessage { get; init; }

    /// <summary>
    /// True when the answer's wording did not confirm the kind — a 413 whose message speaks neither
    /// of the file size nor of the prompt limit is <see cref="ConverterFailureKind.TooLong"/> by
    /// assumption, with <see cref="ServiceMessage"/> kept (owner answer 3).
    /// </summary>
    public bool KindInferred { get; init; }

    /// <summary>For <see cref="ConverterFailureKind.Unreachable"/>: the transport error's name (e.g. <c>NameResolutionError</c>).</summary>
    public string? TransportError { get; init; }

    /// <summary>The application's sentence for the kind (Appendix A).</summary>
    public string Sentence => ConverterMessages.For(Kind);

    public override string ToString() =>
        $"ConverterFailure({Operation}, {Kind}, status {(StatusCode?.ToString() ?? "none")}{(TransportError is null ? "" : ", " + TransportError)})";
}

/// <summary>Success with a value, or a <see cref="ConverterFailure"/>. The client never throws for an answer of the service.</summary>
public sealed class ConverterResult<T>
{
    private ConverterResult(T? value, ConverterFailure? failure) { Value = value; Failure = failure; }

    public T? Value { get; }
    public ConverterFailure? Failure { get; }
    public bool Succeeded => Failure is null;

    public static ConverterResult<T> Ok(T value) => new(value, null);
    public static ConverterResult<T> Fail(ConverterFailure failure) => new(default, failure);
}

/// <summary>
/// Where to call and with which key. Built by <c>IDocumentAiConfigService</c> from the saved
/// settings for one use and dropped after it. <see cref="ToString"/> never shows the key.
/// </summary>
public sealed class DocumentAiConnection
{
    public DocumentAiConnection(string baseUrl, string apiKey)
    {
        BaseUrl = DocumentAiRules.NormalizeBaseUrl(baseUrl);
        ApiKey = apiKey ?? string.Empty;
    }

    /// <summary>Absolute <c>https://</c> address without a trailing slash.</summary>
    public string BaseUrl { get; }

    /// <summary>Sent only in the <c>X-API-Key</c> header.</summary>
    public string ApiKey { get; }

    public override string ToString() => $"DocumentAiConnection({BaseUrl}, key {(ApiKey.Length > 0 ? "set" : "none")})";
}

/// <summary>GetCapabilities' answer, read tolerantly (a missing or wrong field is empty).</summary>
public sealed record ConverterCapabilities(
    IReadOnlyList<string> PdfExtensions,
    IReadOnlyList<string> ImageExtensions,
    IReadOnlyList<string> DocumentExtensions,
    int? MaxPdfSizeMB,
    int? MaxImageSizeMB,
    int? MaxPagesLimit,
    IReadOnlyList<string> ExtractModels);

/// <summary>GetJob's answer. <see cref="Status"/> is the API's word in lower case (queued / running / done / failed).</summary>
public sealed record ConverterJob(
    string JobId,
    string Operation,
    string Status,
    int? PagesDone,
    int? PagesTotal,
    string Error,
    string Warning)
{
    public bool IsDone => Status == "done";
    public bool IsFailed => Status == "failed";
    public bool IsFinished => IsDone || IsFailed;
}

/// <summary>The three fixed parts of an Extract Data call (MM-2 fills them from the sample).</summary>
public sealed class ExtractionPrompts
{
    public required string SystemPrompt { get; init; }
    public required string Instructions { get; init; }
    public required string OutputSchema { get; init; }

    public override string ToString() => "ExtractionPrompts";
}

/// <summary>One document to read. <see cref="Reference"/> becomes <c>X-OBase-Ref</c> (the meeting record's id).</summary>
public sealed class ExtractionRequest
{
    public required string FileName { get; init; }
    public required Stream Content { get; init; }
    public required ExtractionPrompts Prompts { get; init; }
    public required string Reference { get; init; }

    public override string ToString() => $"ExtractionRequest(ref {Reference})";
}

/// <summary>
/// The Extract Data answer (direct call or a finished job's result). <see cref="DataJson"/> is the
/// model's JSON as text — valid JSON, but not checked against the schema (MM-2 checks it).
/// <see cref="ToString"/> carries nothing of the document.
/// </summary>
public sealed class ExtractionResult
{
    public string FileName { get; init; } = string.Empty;
    public int PageCount { get; init; }
    public string OutputFormat { get; init; } = string.Empty;
    public string? DataJson { get; init; }
    public string Text { get; init; } = string.Empty;
    public string Model { get; init; } = string.Empty;
    public long InputTokens { get; init; }
    public long OutputTokens { get; init; }
    public decimal Cost { get; init; }
    public bool UsageEstimated { get; init; }
    public string Warning { get; init; } = string.Empty;
    public long DurationMs { get; init; }

    public override string ToString() =>
        $"ExtractionResult(pages {PageCount}, tokens {InputTokens}/{OutputTokens}, {DurationMs} ms)";
}

/// <summary>The application's sentence for each failure kind (WO-2026-14 Appendix A).</summary>
public static class ConverterMessages
{
    public const string TimedOutDuringImport = "Reading the document took too long. Press Retry.";

    public static string For(ConverterFailureKind kind) => kind switch
    {
        ConverterFailureKind.Invalid        => "The document service refused the request.",
        ConverterFailureKind.Unauthorized   => "The document service did not accept the application's key. Ask an administrator to check AI document parsing in the Admin Panel.",
        ConverterFailureKind.TooLarge       => "The file is larger than the document service accepts.",
        ConverterFailureKind.TooLong        => "The document is too long to be read in one piece. Split it and import the parts.",
        ConverterFailureKind.Unsupported    => "This file type cannot be read.",
        ConverterFailureKind.NoText         => "No text was found in the document.",
        ConverterFailureKind.ModelFailed    => "The document could not be read this time. Try again.",
        ConverterFailureKind.Unavailable    => "The document service is not available at the moment.",
        ConverterFailureKind.JobNotFound    => "The result is no longer available. Press Retry to read the file again.",
        ConverterFailureKind.JobExpired     => "The result is no longer available. Press Retry to read the file again.",
        ConverterFailureKind.JobNotFinished => "The document is still being read.",
        ConverterFailureKind.Unreachable    => "The document service could not be reached. Check its address, and that this server may connect to it.",
        ConverterFailureKind.TimedOut       => "The document service did not answer in time. Try again.",
        ConverterFailureKind.WrongAddress   => "The address does not lead to the document service. Check the address in AI document parsing.",
        _                                   => "The document service refused the request.",
    };
}
