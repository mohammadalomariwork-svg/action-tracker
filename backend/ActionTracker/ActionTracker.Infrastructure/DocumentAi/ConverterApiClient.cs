using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.RegularExpressions;
using ActionTracker.Application.Features.DocumentAi;
using ActionTracker.Application.Features.DocumentAi.Interfaces;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ActionTracker.Infrastructure.DocumentAi;

/// <summary>Time-outs of <see cref="ConverterApiClient"/> (WO-2026-14 MM-1: 100 seconds; 15 minutes for the direct Extract).</summary>
public sealed class ConverterApiClientOptions
{
    public TimeSpan CallTimeout { get; set; } = TimeSpan.FromSeconds(100);
    public TimeSpan DirectExtractTimeout { get; set; } = TimeSpan.FromMinutes(15);
}

/// <summary>
/// The ConverterAPI over <see cref="IHttpClientFactory"/> (named client <see cref="HttpClientName"/>,
/// registered without redirects, cookies or a client-wide time-out, with every logged header value
/// redacted). See <see cref="IDocumentExtractionClient"/> for the contract. The key goes only into
/// <c>X-API-Key</c>; the document service's messages are kept only after the key is removed from
/// them; nothing of a document and no key is logged.
/// </summary>
public sealed class ConverterApiClient : IDocumentExtractionClient
{
    public const string HttpClientName = "ConverterApi";
    public const string RoutePrefix = "/api/OBaseConverter/";
    public const string ApiKeyHeader = "X-API-Key";
    public const string AppHeader = "X-OBase-App";
    public const string ReferenceHeader = "X-OBase-Ref";

    private const int ServiceMessageMax = 500;
    private const int ServerTimeMax = 200;
    private const int JobTextMax = 2000;

    private static readonly Regex ReferenceForm = new("^[A-Za-z0-9._-]{1,100}$", RegexOptions.CultureInvariant);
    private static readonly Regex JobIdForm = new("^[A-Za-z0-9-]{1,100}$", RegexOptions.CultureInvariant);
    private static readonly Regex KeyLike = new(@"sk-[A-Za-z0-9_\-]{4,}", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    private static readonly Regex SizeWording = new(@"size|\d\s*MB\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    private static readonly Regex PromptWording = new(@"prompt|token", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase);
    private static readonly Regex Spaces = new(@"\s+", RegexOptions.CultureInvariant);

    private readonly IHttpClientFactory _factory;
    private readonly ConverterApiClientOptions _options;
    private readonly ILogger<ConverterApiClient> _logger;

    public ConverterApiClient(IHttpClientFactory factory, IOptions<ConverterApiClientOptions> options, ILogger<ConverterApiClient> logger)
    {
        _factory = factory;
        _options = options.Value;
        _logger = logger;
    }

    // ── Calls ───────────────────────────────────────────────────────────────

    public Task<ConverterResult<string>> GetServerTimeAsync(DocumentAiConnection connection, string reference, CancellationToken ct = default) =>
        SendAsync(ConverterOperation.GetServerTime, connection, reference, withKey: false, isRead: true, _options.CallTimeout,
            () => new HttpRequestMessage(HttpMethod.Get, Url(connection, "GetServerTime")),
            body => LooksLikePage(body)
                ? Fail<string>(ConverterFailureKind.WrongAddress, ConverterOperation.GetServerTime, 200)
                : ConverterResult<string>.Ok(Clean(body, connection.ApiKey, ServerTimeMax) ?? string.Empty),
            ct);

    public Task<ConverterResult<ConverterCapabilities>> GetCapabilitiesAsync(DocumentAiConnection connection, string reference, CancellationToken ct = default) =>
        SendAsync(ConverterOperation.GetCapabilities, connection, reference, withKey: true, isRead: true, _options.CallTimeout,
            () => new HttpRequestMessage(HttpMethod.Get, Url(connection, "GetCapabilities")),
            body => ReadObject(body, ConverterOperation.GetCapabilities, root => ConverterResult<ConverterCapabilities>.Ok(new ConverterCapabilities(
                Extensions(root, "pdfExtensions"),
                Extensions(root, "imageExtensions"),
                Extensions(root, "documentExtensions"),
                Int(root, "maxPdfSizeMB"),
                Int(root, "maxImageSizeMB"),
                Int(root, "maxPagesLimit"),
                Strings(root, "extractModels")))),
            ct);

    public Task<ConverterResult<string>> StartExtractAsync(DocumentAiConnection connection, ExtractionRequest request, CancellationToken ct = default) =>
        SendAsync(ConverterOperation.StartExtract, connection, request.Reference, withKey: true, isRead: false, _options.CallTimeout,
            () => new HttpRequestMessage(HttpMethod.Post, Url(connection, "StartExtractData")) { Content = ExtractForm(request) },
            body => ReadObject(body, ConverterOperation.StartExtract, root =>
            {
                var jobId = Str(root, "jobId");
                return JobIdForm.IsMatch(jobId)
                    ? ConverterResult<string>.Ok(jobId)
                    : Fail<string>(ConverterFailureKind.Invalid, ConverterOperation.StartExtract, 202);
            }),
            ct);

    public Task<ConverterResult<ConverterJob>> GetJobAsync(DocumentAiConnection connection, string jobId, string reference, CancellationToken ct = default)
    {
        if (!JobIdForm.IsMatch(jobId ?? string.Empty))
            return Task.FromResult(Fail<ConverterJob>(ConverterFailureKind.Invalid, ConverterOperation.GetJob, null));
        return SendAsync(ConverterOperation.GetJob, connection, reference, withKey: true, isRead: true, _options.CallTimeout,
            () => new HttpRequestMessage(HttpMethod.Get, Url(connection, "GetJob") + "?jobId=" + Uri.EscapeDataString(jobId!)),
            body => ReadObject(body, ConverterOperation.GetJob, root => ConverterResult<ConverterJob>.Ok(new ConverterJob(
                Str(root, "jobId"),
                Str(root, "operation"),
                Str(root, "status").Trim().ToLowerInvariant(),
                Int(root, "pagesDone"),
                Int(root, "pagesTotal"),
                Clean(Str(root, "error"), connection.ApiKey, JobTextMax) ?? string.Empty,
                Clean(Str(root, "warning"), connection.ApiKey, JobTextMax) ?? string.Empty))),
            ct);
    }

    public Task<ConverterResult<ExtractionResult>> GetJobResultAsync(DocumentAiConnection connection, string jobId, string reference, CancellationToken ct = default)
    {
        if (!JobIdForm.IsMatch(jobId ?? string.Empty))
            return Task.FromResult(Fail<ExtractionResult>(ConverterFailureKind.Invalid, ConverterOperation.GetJobResult, null));
        return SendAsync(ConverterOperation.GetJobResult, connection, reference, withKey: true, isRead: true, _options.CallTimeout,
            () => new HttpRequestMessage(HttpMethod.Get, Url(connection, "GetJobResult") + "?jobId=" + Uri.EscapeDataString(jobId!)),
            body => ReadObject(body, ConverterOperation.GetJobResult, root => ConverterResult<ExtractionResult>.Ok(ReadExtraction(root))),
            ct);
    }

    public Task<ConverterResult<ExtractionResult>> ExtractAsync(DocumentAiConnection connection, ExtractionRequest request, CancellationToken ct = default) =>
        SendAsync(ConverterOperation.Extract, connection, request.Reference, withKey: true, isRead: false, _options.DirectExtractTimeout,
            () => new HttpRequestMessage(HttpMethod.Post, Url(connection, "ExtractData")) { Content = ExtractForm(request) },
            body => ReadObject(body, ConverterOperation.Extract, root => ConverterResult<ExtractionResult>.Ok(ReadExtraction(root))),
            ct);

    // ── Sending ─────────────────────────────────────────────────────────────

    private static string Url(DocumentAiConnection connection, string call) => connection.BaseUrl + RoutePrefix + call;

    /// <summary>The Extract Data fields: file, the three fixed parts, <c>outputFormat=json</c> — never <c>model</c>, <c>maxPages</c> or <c>includeDocumentText</c>.</summary>
    private static MultipartFormDataContent ExtractForm(ExtractionRequest request)
    {
        var form = new MultipartFormDataContent();
        var file = new StreamContent(request.Content);
        file.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        form.Add(file, "file", request.FileName);
        form.Add(new StringContent(request.Prompts.SystemPrompt), "systemPrompt");
        form.Add(new StringContent(request.Prompts.Instructions), "instructions");
        form.Add(new StringContent(request.Prompts.OutputSchema), "outputSchema");
        form.Add(new StringContent("json"), "outputFormat");
        return form;
    }

    private async Task<ConverterResult<T>> SendAsync<T>(
        ConverterOperation operation,
        DocumentAiConnection connection,
        string reference,
        bool withKey,
        bool isRead,
        TimeSpan timeout,
        Func<HttpRequestMessage> buildRequest,
        Func<string, ConverterResult<T>> onSuccess,
        CancellationToken ct)
    {
        if (reference is null || !ReferenceForm.IsMatch(reference))
            throw new ArgumentException("The reference must be 1–100 letters, digits, dots, dashes or underscores.", nameof(reference));

        if (connection.BaseUrl.Length == 0 || DocumentAiRules.BaseUrlProblem(connection.BaseUrl) is not null)
            return Logged(Fail<T>(ConverterFailureKind.WrongAddress, operation, null), reference, 0);
        if (withKey && (connection.ApiKey.Length == 0 || DocumentAiRules.ApiKeyProblem(connection.ApiKey) is not null))
            return Logged(Fail<T>(ConverterFailureKind.Unauthorized, operation, null), reference, 0);

        var client = _factory.CreateClient(HttpClientName);
        var attempts = isRead ? 2 : 1;    // a call that sends a file is never sent twice
        var watch = Stopwatch.StartNew();

        for (var attempt = 1; ; attempt++)
        {
            using var request = buildRequest();
            request.Headers.TryAddWithoutValidation(AppHeader, DocumentAiRules.AppHeaderValue);
            request.Headers.TryAddWithoutValidation(ReferenceHeader, reference);
            if (withKey)
                request.Headers.TryAddWithoutValidation(ApiKeyHeader, connection.ApiKey);

            using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutSource.CancelAfter(timeout);
            try
            {
                using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeoutSource.Token);
                var body = await response.Content.ReadAsStringAsync(timeoutSource.Token);
                var status = (int)response.StatusCode;
                var result = status is >= 200 and < 300
                    ? onSuccess(body)
                    : ConverterResult<T>.Fail(MapFailure(operation, status, body, connection.ApiKey));
                return Logged(result, reference, watch.ElapsedMilliseconds);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (OperationCanceledException)
            {
                return Logged(Fail<T>(ConverterFailureKind.TimedOut, operation, null), reference, watch.ElapsedMilliseconds);
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException && attempt < attempts)
            {
                _logger.LogWarning("ConverterAPI {Operation} (ref {Reference}): connection failed ({Error}); trying once more",
                    operation, reference, TransportErrorOf(ex));
            }
            catch (Exception ex) when (ex is HttpRequestException or IOException)
            {
                return Logged(ConverterResult<T>.Fail(new ConverterFailure
                {
                    Kind = ConverterFailureKind.Unreachable,
                    Operation = operation,
                    TransportError = TransportErrorOf(ex),
                }), reference, watch.ElapsedMilliseconds);
            }
        }
    }

    private static string TransportErrorOf(Exception ex) =>
        ex is HttpRequestException http ? http.HttpRequestError.ToString() : ex.GetType().Name;

    private ConverterResult<T> Logged<T>(ConverterResult<T> result, string reference, long elapsedMs)
    {
        if (result.Failure is { } f)
            _logger.LogWarning("ConverterAPI {Operation} (ref {Reference}) failed: {Kind}, status {Status}{Transport}, {ElapsedMs} ms",
                f.Operation, reference, f.Kind, f.StatusCode, f.TransportError is null ? "" : ", " + f.TransportError, elapsedMs);
        return result;
    }

    // ── Answers ─────────────────────────────────────────────────────────────

    /// <summary>Every documented status (Appendix A), and the undocumented ones, to one kind.</summary>
    public static ConverterFailure MapFailure(ConverterOperation operation, int status, string? body, string apiKey)
    {
        var message = ServiceMessage(body, apiKey);
        var inferred = false;
        var isJobCall = operation is ConverterOperation.GetJob or ConverterOperation.GetJobResult;

        var kind = status switch
        {
            400 => ConverterFailureKind.Invalid,
            401 or 403 => ConverterFailureKind.Unauthorized,
            404 => isJobCall ? ConverterFailureKind.JobNotFound : ConverterFailureKind.WrongAddress,
            409 => operation == ConverterOperation.GetJobResult ? ConverterFailureKind.JobNotFinished : ConverterFailureKind.Invalid,
            410 => ConverterFailureKind.JobExpired,
            413 => Classify413(message, out inferred),
            415 => ConverterFailureKind.Unsupported,
            422 => ConverterFailureKind.NoText,
            500 or 502 => ConverterFailureKind.ModelFailed,
            503 => ConverterFailureKind.Unavailable,
            >= 300 and < 400 => ConverterFailureKind.WrongAddress,   // a redirect is never followed
            >= 500 => ConverterFailureKind.Unavailable,
            _ => ConverterFailureKind.Invalid,
        };

        return new ConverterFailure
        {
            Kind = kind,
            Operation = operation,
            StatusCode = status,
            ServiceMessage = message,
            KindInferred = inferred,
        };
    }

    /// <summary>
    /// 413 covers the file size and the model's prompt limit (Appendix A); only the size wording is
    /// documented. Prompt or token wording → TooLong; size wording → TooLarge; neither → TooLong,
    /// marked inferred, the service's message kept (owner answer 3).
    /// </summary>
    public static ConverterFailureKind Classify413(string? message, out bool inferred)
    {
        inferred = false;
        if (message is not null && PromptWording.IsMatch(message)) return ConverterFailureKind.TooLong;
        if (message is not null && SizeWording.IsMatch(message)) return ConverterFailureKind.TooLarge;
        inferred = true;
        return ConverterFailureKind.TooLong;
    }

    /// <summary>
    /// The error's text from any of the documented shapes — <c>{"error","message"}</c>, the bad-key
    /// <c>{"error":{"message","type","code"}}</c>, ASP.NET's <c>{"title","status","errors"}</c> — or
    /// null for a body that is not JSON. Never throws.
    /// </summary>
    public static string? ServiceMessage(string? body, string apiKey)
    {
        if (string.IsNullOrWhiteSpace(body)) return null;
        try
        {
            using var doc = JsonDocument.Parse(body);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;

            string? text = null;
            if (Prop(root, "message") is { ValueKind: JsonValueKind.String } m) text = m.GetString();
            else if (Prop(root, "error") is { ValueKind: JsonValueKind.Object } e && Prop(e, "message") is { ValueKind: JsonValueKind.String } em) text = em.GetString();
            else if (Prop(root, "error") is { ValueKind: JsonValueKind.String } es) text = es.GetString();
            else if (Prop(root, "title") is { ValueKind: JsonValueKind.String } t) text = t.GetString();
            return Clean(text, apiKey, ServiceMessageMax);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Plain text: the key and anything key-like removed, control characters and runs of spaces made one space, cut at <paramref name="max"/>.</summary>
    public static string? Clean(string? text, string apiKey, int max)
    {
        if (string.IsNullOrEmpty(text)) return null;
        if (!string.IsNullOrEmpty(apiKey))
            text = text.Replace(apiKey, "[key]", StringComparison.Ordinal);
        text = KeyLike.Replace(text, "[key]");
        text = new string(text.Select(c => char.IsControl(c) ? ' ' : c).ToArray());
        text = Spaces.Replace(text, " ").Trim();
        if (text.Length == 0) return null;
        return text.Length <= max ? text : text[..max];
    }

    private static bool LooksLikePage(string body)
    {
        var start = body.TrimStart();
        return start.StartsWith('<');
    }

    private static ConverterResult<T> ReadObject<T>(string body, ConverterOperation operation, Func<JsonElement, ConverterResult<T>> read)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.ValueKind == JsonValueKind.Object
                ? read(doc.RootElement)
                : Fail<T>(ConverterFailureKind.WrongAddress, operation, 200);
        }
        catch (JsonException)
        {
            // A page or other text where JSON was expected: not the document service.
            return Fail<T>(ConverterFailureKind.WrongAddress, operation, 200);
        }
    }

    private static ExtractionResult ReadExtraction(JsonElement root) => new()
    {
        FileName       = Str(root, "fileName"),
        PageCount      = Int(root, "pageCount") ?? 0,
        OutputFormat   = Str(root, "outputFormat"),
        DataJson       = Prop(root, "data") is { } data && data.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined) ? data.GetRawText() : null,
        Text           = Str(root, "text"),
        Model          = Str(root, "model"),
        InputTokens    = Long(root, "inputTokens") ?? 0,
        OutputTokens   = Long(root, "outputTokens") ?? 0,
        Cost           = Prop(root, "cost") is { ValueKind: JsonValueKind.Number } c && c.TryGetDecimal(out var cost) ? cost : 0m,
        UsageEstimated = Prop(root, "usageEstimated") is { ValueKind: JsonValueKind.True },
        Warning        = Str(root, "warning"),
        DurationMs     = Long(root, "durationMs") ?? 0,
    };

    private static ConverterResult<T> Fail<T>(ConverterFailureKind kind, ConverterOperation operation, int? status) =>
        ConverterResult<T>.Fail(new ConverterFailure { Kind = kind, Operation = operation, StatusCode = status });

    // ── Tolerant JSON reading: a missing field or a wrong type is the field's empty value ──

    private static JsonElement? Prop(JsonElement obj, string name)
    {
        if (obj.ValueKind != JsonValueKind.Object) return null;
        if (obj.TryGetProperty(name, out var exact)) return exact;
        foreach (var p in obj.EnumerateObject())
            if (string.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase))
                return p.Value;
        return null;
    }

    private static string Str(JsonElement obj, string name) =>
        Prop(obj, name) is { ValueKind: JsonValueKind.String } v ? v.GetString() ?? string.Empty : string.Empty;

    private static int? Int(JsonElement obj, string name) =>
        Prop(obj, name) is { ValueKind: JsonValueKind.Number } v && v.TryGetInt32(out var n) ? n : null;

    private static long? Long(JsonElement obj, string name) =>
        Prop(obj, name) is { ValueKind: JsonValueKind.Number } v && v.TryGetInt64(out var n) ? n : null;

    private static IReadOnlyList<string> Strings(JsonElement obj, string name) =>
        Prop(obj, name) is { ValueKind: JsonValueKind.Array } list
            ? list.EnumerateArray().Where(e => e.ValueKind == JsonValueKind.String).Select(e => e.GetString()!.Trim()).Where(s => s.Length > 0).ToList()
            : Array.Empty<string>();

    private static IReadOnlyList<string> Extensions(JsonElement obj, string name) =>
        Strings(obj, name).Select(s => s.ToLowerInvariant()).Distinct().ToList();
}
