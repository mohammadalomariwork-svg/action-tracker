using System.Net;
using System.Text;
using ActionTracker.API.Extensions;
using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.DocumentAi;
using ActionTracker.Application.Features.DocumentAi.Interfaces;
using ActionTracker.Infrastructure.DocumentAi;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace ActionTracker.Tests.Unit.DocumentAi;

/// <summary>
/// WO-2026-14 MM-1 — the ConverterAPI client against a fake <see cref="HttpMessageHandler"/> (no test
/// calls the real service): every documented answer maps to its kind (Appendix A and the PDF's error
/// table, both irregular shapes included), the headers, the key only in <c>X-API-Key</c> and removed
/// from every message, one retry for reads only, the time-outs, no redirect.
/// </summary>
public class ConverterApiClientTests
{
    internal const string Base = "https://converter.test/OConverter";
    internal const string Key = "sk-obase-MARKERKEY0123456789abcdef";

    internal sealed class FakeHandler : HttpMessageHandler
    {
        public List<Recorded> Calls { get; } = new();
        public Func<HttpRequestMessage, int, CancellationToken, Task<HttpResponseMessage>> Respond { get; set; } =
            (_, _, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var body = request.Content is null ? null : await request.Content.ReadAsStringAsync(ct);
            Calls.Add(new Recorded(request.Method, request.RequestUri!,
                request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value)), body));
            return await Respond(request, Calls.Count, ct);
        }
    }

    internal sealed record Recorded(HttpMethod Method, Uri Uri, Dictionary<string, string> Headers, string? Body);

    private sealed class Factory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan };
    }

    internal static ConverterApiClient Client(FakeHandler handler, TimeSpan? callTimeout = null, TimeSpan? extractTimeout = null) =>
        new(new Factory(handler),
            Options.Create(new ConverterApiClientOptions
            {
                CallTimeout = callTimeout ?? TimeSpan.FromSeconds(100),
                DirectExtractTimeout = extractTimeout ?? TimeSpan.FromMinutes(15),
            }),
            NullLogger<ConverterApiClient>.Instance);

    internal static DocumentAiConnection Connection(string key = Key) => new(Base, key);

    internal static HttpResponseMessage Answer(int status, string? body, string mediaType = "application/json") => new((HttpStatusCode)status)
    {
        Content = new StringContent(body ?? string.Empty, Encoding.UTF8, mediaType),
    };

    private static ExtractionRequest Document(string reference = "6f9c3a2e-1d4b-4a5e-9c8f-0123456789ab") => new()
    {
        FileName = "minutes.docx",
        Content = new MemoryStream(Encoding.UTF8.GetBytes("DOCUMENT-BYTES")),
        Prompts = new ExtractionPrompts { SystemPrompt = "SYS", Instructions = "INS", OutputSchema = "{\"type\":\"object\"}" },
        Reference = reference,
    };

    private static Task<ConverterFailure?> FailureOf(ConverterApiClient client, ConverterOperation operation) => operation switch
    {
        ConverterOperation.GetServerTime   => client.GetServerTimeAsync(Connection(), "t").ContinueWith(t => t.Result.Failure),
        ConverterOperation.GetCapabilities => client.GetCapabilitiesAsync(Connection(), "t").ContinueWith(t => t.Result.Failure),
        ConverterOperation.StartExtract    => client.StartExtractAsync(Connection(), Document()).ContinueWith(t => t.Result.Failure),
        ConverterOperation.GetJob          => client.GetJobAsync(Connection(), "3f2c9d7e5b1a4c8e9f0d2b6a7c1e4f58", "t").ContinueWith(t => t.Result.Failure),
        ConverterOperation.GetJobResult    => client.GetJobResultAsync(Connection(), "3f2c9d7e5b1a4c8e9f0d2b6a7c1e4f58", "t").ContinueWith(t => t.Result.Failure),
        _                                  => client.ExtractAsync(Connection(), Document()).ContinueWith(t => t.Result.Failure),
    };

    // ── Every documented answer → its kind (recorded from the PDF's examples and error table) ──

    private const string AspNet400 =
        "{\"type\":\"https://tools.ietf.org/html/rfc9110#section-15.5.1\",\"title\":\"One or more validation errors occurred.\",\"status\":400,\"errors\":{\"file\":[\"The file field is required.\"]}}";
    private const string BadKey401 =
        "{\"error\":{\"message\":\"Invalid API key\",\"type\":\"invalid_request_error\",\"code\":\"invalid_api_key\"}}";

    public static IEnumerable<object?[]> RecordedAnswers() => new[]
    {
        new object?[] { ConverterOperation.Extract,         400, "{\"error\":\"Invalid parameter value\",\"message\":\"outputSchema is not a JSON object\"}", ConverterFailureKind.Invalid, "outputSchema is not a JSON object" },
        new object?[] { ConverterOperation.StartExtract,    400, AspNet400, ConverterFailureKind.Invalid, "One or more validation errors occurred." },
        new object?[] { ConverterOperation.GetCapabilities, 401, BadKey401, ConverterFailureKind.Unauthorized, "Invalid API key" },
        new object?[] { ConverterOperation.GetJob,          401, "", ConverterFailureKind.Unauthorized, null },
        new object?[] { ConverterOperation.GetCapabilities, 403, "{\"error\":\"Forbidden\"}", ConverterFailureKind.Unauthorized, "Forbidden" },
        new object?[] { ConverterOperation.GetJob,          404, "{\"error\":\"Job not found\",\"message\":\"No job with this jobId for this API key\"}", ConverterFailureKind.JobNotFound, "No job with this jobId for this API key" },
        new object?[] { ConverterOperation.GetJobResult,    404, "{\"error\":\"Job not found\",\"message\":\"No job with this jobId for this API key\"}", ConverterFailureKind.JobNotFound, "No job with this jobId for this API key" },
        new object?[] { ConverterOperation.GetCapabilities, 404, "<html><body>Not Found</body></html>", ConverterFailureKind.WrongAddress, null },
        new object?[] { ConverterOperation.GetServerTime,   404, "", ConverterFailureKind.WrongAddress, null },
        new object?[] { ConverterOperation.GetJobResult,    409, "{\"error\":\"Job not finished\",\"message\":\"GetJobResult was called before the job ended\"}", ConverterFailureKind.JobNotFinished, "GetJobResult was called before the job ended" },
        new object?[] { ConverterOperation.GetCapabilities, 409, "{\"error\":\"Conflict\"}", ConverterFailureKind.Invalid, "Conflict" },
        new object?[] { ConverterOperation.GetJobResult,    410, "{\"error\":\"Result expired\",\"message\":\"The result of the job is no longer kept: send the file again\"}", ConverterFailureKind.JobExpired, "The result of the job is no longer kept: send the file again" },
        new object?[] { ConverterOperation.StartExtract,    413, "{\"error\":\"Payload too large\",\"message\":\"File size exceeds maximum allowed (50MB)\"}", ConverterFailureKind.TooLarge, "File size exceeds maximum allowed (50MB)" },
        new object?[] { ConverterOperation.Extract,         413, "{\"error\":\"Payload too large\",\"message\":\"The document with the prompts is longer than the model's prompt limit (128000 tokens)\"}", ConverterFailureKind.TooLong, "The document with the prompts is longer than the model's prompt limit (128000 tokens)" },
        new object?[] { ConverterOperation.StartExtract,    415, "{\"error\":\"Unsupported media type\",\"message\":\"File extension is not in the supported list\"}", ConverterFailureKind.Unsupported, "File extension is not in the supported list" },
        new object?[] { ConverterOperation.Extract,         422, "{\"error\":\"No text\",\"message\":\"Extract Data found no text in the document\"}", ConverterFailureKind.NoText, "Extract Data found no text in the document" },
        new object?[] { ConverterOperation.Extract,         500, "{\"error\":\"Conversion failed\",\"message\":\"The document could not be processed\"}", ConverterFailureKind.ModelFailed, "The document could not be processed" },
        new object?[] { ConverterOperation.GetJobResult,    502, "{\"error\":\"Model call failed\",\"message\":\"The model's answer is not valid JSON\"}", ConverterFailureKind.ModelFailed, "The model's answer is not valid JSON" },
        new object?[] { ConverterOperation.StartExtract,    503, "{\"error\":\"Service unavailable\",\"message\":\"Jobs are not set up on this server\"}", ConverterFailureKind.Unavailable, "Jobs are not set up on this server" },
        new object?[] { ConverterOperation.GetServerTime,   503, "Service Unavailable", ConverterFailureKind.Unavailable, null },
        new object?[] { ConverterOperation.GetCapabilities, 504, "", ConverterFailureKind.Unavailable, null },
        new object?[] { ConverterOperation.GetCapabilities, 301, "", ConverterFailureKind.WrongAddress, null },
        new object?[] { ConverterOperation.GetServerTime,   302, "", ConverterFailureKind.WrongAddress, null },
        new object?[] { ConverterOperation.GetCapabilities, 418, "{\"message\":\"teapot\"}", ConverterFailureKind.Invalid, "teapot" },
    };

    [Theory]
    [MemberData(nameof(RecordedAnswers))]
    public async Task Each_documented_answer_maps_to_its_kind_without_throwing(
        ConverterOperation operation, int status, string body, ConverterFailureKind kind, string? message)
    {
        var handler = new FakeHandler { Respond = (_, _, _) => Task.FromResult(Answer(status, body)) };

        var failure = await FailureOf(Client(handler), operation);

        failure.Should().NotBeNull();
        failure!.Kind.Should().Be(kind);
        failure.Operation.Should().Be(operation);
        failure.StatusCode.Should().Be(status);
        failure.ServiceMessage.Should().Be(message);
        failure.KindInferred.Should().BeFalse();
        failure.Sentence.Should().Be(ConverterMessages.For(kind));
        handler.Calls.Should().HaveCount(1, "an answer — even an error — is never sent again");
    }

    [Fact]
    public async Task A_413_that_names_neither_the_size_nor_the_prompt_limit_is_TooLong_with_the_message_kept()
    {
        var handler = new FakeHandler { Respond = (_, _, _) => Task.FromResult(Answer(413, "{\"error\":\"Payload too large\",\"message\":\"Request rejected by the gateway\"}")) };

        var failure = await FailureOf(Client(handler), ConverterOperation.StartExtract);

        failure!.Kind.Should().Be(ConverterFailureKind.TooLong);
        failure.KindInferred.Should().BeTrue();
        failure.ServiceMessage.Should().Be("Request rejected by the gateway");
    }

    [Theory]
    [InlineData("File size exceeds maximum allowed (50MB)", ConverterFailureKind.TooLarge, false)]
    [InlineData("Maximum is 10 MB", ConverterFailureKind.TooLarge, false)]
    [InlineData("Prompt limit exceeded", ConverterFailureKind.TooLong, false)]
    [InlineData("Too many tokens", ConverterFailureKind.TooLong, false)]
    [InlineData(null, ConverterFailureKind.TooLong, true)]
    [InlineData("Payload too large", ConverterFailureKind.TooLong, true)]
    public void The_413_wording_decides_the_kind(string? message, ConverterFailureKind kind, bool inferred)
    {
        ConverterApiClient.Classify413(message, out var wasInferred).Should().Be(kind);
        wasInferred.Should().Be(inferred);
    }

    // ── Headers and the key ──────────────────────────────────────────────────

    [Fact]
    public async Task GetServerTime_sends_no_key_and_reads_the_plain_text_answer()
    {
        var handler = new FakeHandler { Respond = (_, _, _) => Task.FromResult(Answer(200, "2026-08-06T09:15:00\r\nHost: SERVER-01", "text/plain")) };

        var result = await Client(handler).GetServerTimeAsync(Connection(), "connection-test");

        result.Succeeded.Should().BeTrue();
        result.Value.Should().Be("2026-08-06T09:15:00 Host: SERVER-01");
        var call = handler.Calls.Single();
        call.Method.Should().Be(HttpMethod.Get);
        call.Uri.ToString().Should().Be(Base + "/api/OBaseConverter/GetServerTime");
        call.Headers.Should().NotContainKey("X-API-Key");
        call.Headers.Should().NotContainKey("Authorization");
        call.Headers["X-OBase-App"].Should().Be("KUmmandCenter");
        call.Headers["X-OBase-Ref"].Should().Be("connection-test");
    }

    [Fact]
    public async Task A_page_where_the_time_or_JSON_was_expected_is_a_wrong_address()
    {
        var handler = new FakeHandler { Respond = (_, _, _) => Task.FromResult(Answer(200, "<!DOCTYPE html><html><body>Sign in</body></html>", "text/html")) };
        var client = Client(handler);

        (await client.GetServerTimeAsync(Connection(), "t")).Failure!.Kind.Should().Be(ConverterFailureKind.WrongAddress);
        (await client.GetCapabilitiesAsync(Connection(), "t")).Failure!.Kind.Should().Be(ConverterFailureKind.WrongAddress);
    }

    [Fact]
    public async Task GetCapabilities_sends_the_key_only_in_its_header_and_reads_the_answer()
    {
        const string body = """
            {
              "pdfExtensions": [".pdf"],
              "imageExtensions": [".jpg", ".jpeg", ".png", ".bmp", ".tiff", ".tif"],
              "documentExtensions": [".pdf", ".png", ".jpg", ".jpeg", ".bmp", ".tif", ".tiff", ".DOCX", ".pptx", ".xlsx", ".md", ".txt", ".csv"],
              "maxPdfSizeMB": 50, "maxImageSizeMB": 10, "maxPagesLimit": 200, "extractModels": []
            }
            """;
        var handler = new FakeHandler { Respond = (_, _, _) => Task.FromResult(Answer(200, body)) };

        var result = await Client(handler).GetCapabilitiesAsync(Connection(), "connection-test");

        result.Succeeded.Should().BeTrue();
        result.Value!.DocumentExtensions.Should().Contain(new[] { ".pdf", ".docx" });
        result.Value.MaxPdfSizeMB.Should().Be(50);
        result.Value.MaxImageSizeMB.Should().Be(10);
        result.Value.MaxPagesLimit.Should().Be(200);
        result.Value.ExtractModels.Should().BeEmpty();

        var call = handler.Calls.Single();
        call.Uri.ToString().Should().Be(Base + "/api/OBaseConverter/GetCapabilities");
        call.Uri.ToString().Should().NotContain("MARKERKEY");
        call.Headers["X-API-Key"].Should().Be(Key);
        call.Headers.Should().NotContainKey("Authorization");
        call.Headers["X-OBase-App"].Should().Be("KUmmandCenter");
    }

    [Fact]
    public async Task A_field_of_the_wrong_type_is_empty_and_never_fails_the_call()
    {
        var handler = new FakeHandler { Respond = (_, _, _) => Task.FromResult(Answer(200,
            "{\"documentExtensions\":\".pdf\",\"maxPdfSizeMB\":\"50\",\"maxPagesLimit\":2.5,\"extractModels\":[1,\"a/b\",null]}")) };

        var result = await Client(handler).GetCapabilitiesAsync(Connection(), "t");

        result.Succeeded.Should().BeTrue();
        result.Value!.DocumentExtensions.Should().BeEmpty();
        result.Value.MaxPdfSizeMB.Should().BeNull();
        result.Value.MaxPagesLimit.Should().BeNull();
        result.Value.ExtractModels.Should().Equal("a/b");
    }

    [Fact]
    public async Task The_key_is_removed_from_every_message_the_service_sends_back()
    {
        var handler = new FakeHandler
        {
            Respond = (_, n, _) => Task.FromResult(n == 1
                ? Answer(401, "{\"error\":{\"message\":\"The key " + Key + " is not recognised\",\"type\":\"auth\",\"code\":\"bad\"}}")
                : Answer(200, "{\"jobId\":\"abc\",\"status\":\"failed\",\"error\":\"key MARKERKEY0123456789abcdef refused for sk-obase-OTHERKEY99\",\"warning\":\"\"}")),
        };
        var client = Client(handler);

        var refused = await client.GetCapabilitiesAsync(Connection(), "t");
        var job = await client.GetJobAsync(Connection("MARKERKEY0123456789abcdef"), "abc", "t");

        refused.Failure!.ServiceMessage.Should().Be("The key [key] is not recognised");
        refused.Failure.ToString().Should().NotContain("MARKERKEY");
        job.Value!.Error.Should().NotContain("MARKERKEY").And.NotContain("OTHERKEY").And.Contain("[key]");
    }

    [Fact]
    public void Neither_the_connection_nor_the_results_show_the_key_or_the_document_as_text()
    {
        Connection().ToString().Should().NotContain("MARKERKEY").And.Contain("key set");
        new ExtractionResult { FileName = "Secret board minutes.pdf", Text = "CONFIDENTIAL", DataJson = "{\"x\":1}" }
            .ToString().Should().NotContain("Secret").And.NotContain("CONFIDENTIAL");
        Document().ToString().Should().NotContain("minutes");
    }

    [Fact]
    public async Task No_call_is_made_without_a_usable_address_or_key()
    {
        var handler = new FakeHandler();
        var client = Client(handler);

        (await client.GetServerTimeAsync(new DocumentAiConnection("", Key), "t")).Failure!.Kind.Should().Be(ConverterFailureKind.WrongAddress);
        (await client.GetServerTimeAsync(new DocumentAiConnection("http://plain/OConverter", Key), "t")).Failure!.Kind.Should().Be(ConverterFailureKind.WrongAddress);
        (await client.GetCapabilitiesAsync(Connection(key: ""), "t")).Failure!.Kind.Should().Be(ConverterFailureKind.Unauthorized);
        (await client.GetCapabilitiesAsync(Connection(key: "two words"), "t")).Failure!.Kind.Should().Be(ConverterFailureKind.Unauthorized);
        (await client.GetJobAsync(Connection(), "../GetCapabilities", "t")).Failure!.Kind.Should().Be(ConverterFailureKind.Invalid);
        (await client.GetJobResultAsync(Connection(), "", "t")).Failure!.Kind.Should().Be(ConverterFailureKind.Invalid);
        handler.Calls.Should().BeEmpty();

        var badReference = () => client.GetServerTimeAsync(Connection(), "Ahmed's meeting\r\nX-Other: 1");
        await badReference.Should().ThrowAsync<ArgumentException>();
    }

    // ── Extract Data, jobs ───────────────────────────────────────────────────

    [Fact]
    public async Task StartExtract_sends_the_file_and_the_three_parts_with_json_and_nothing_else()
    {
        var handler = new FakeHandler { Respond = (_, _, _) => Task.FromResult(Answer(202, "{\"jobId\":\"3f2c9d7e5b1a4c8e9f0d2b6a7c1e4f58\",\"status\":\"queued\"}")) };

        var result = await Client(handler).StartExtractAsync(Connection(), Document());

        result.Value.Should().Be("3f2c9d7e5b1a4c8e9f0d2b6a7c1e4f58");
        var call = handler.Calls.Single();
        call.Method.Should().Be(HttpMethod.Post);
        call.Uri.ToString().Should().Be(Base + "/api/OBaseConverter/StartExtractData");
        call.Headers["X-OBase-Ref"].Should().Be("6f9c3a2e-1d4b-4a5e-9c8f-0123456789ab");
        call.Headers["X-API-Key"].Should().Be(Key);
        var body = call.Body!;
        body.Should().Contain("name=file; filename=minutes.docx").And.Contain("DOCUMENT-BYTES");
        body.Should().Contain("name=systemPrompt").And.Contain("SYS");
        body.Should().Contain("name=instructions").And.Contain("INS");
        body.Should().Contain("name=outputSchema");
        body.Should().Contain("name=outputFormat").And.Contain("json");
        body.Should().NotContain("name=model").And.NotContain("name=maxPages").And.NotContain("name=includeDocumentText");
        body.Should().NotContain("MARKERKEY");
    }

    [Fact]
    public async Task A_start_answer_without_a_job_id_is_refused()
    {
        var handler = new FakeHandler { Respond = (_, _, _) => Task.FromResult(Answer(202, "{\"status\":\"queued\"}")) };
        (await Client(handler).StartExtractAsync(Connection(), Document())).Failure!.Kind.Should().Be(ConverterFailureKind.Invalid);
    }

    [Fact]
    public async Task GetJob_reads_the_status_and_the_pages()
    {
        var handler = new FakeHandler { Respond = (_, _, _) => Task.FromResult(Answer(200,
            "{\"jobId\":\"3f2c\",\"operation\":\"ExtractData\",\"fileName\":\"scan.pdf\",\"status\":\"Running\",\"pagesDone\":12,\"pagesTotal\":40,\"error\":\"\",\"warning\":\"\"}")) };

        var result = await Client(handler).GetJobAsync(Connection(), "3f2c", "ref-1");

        result.Value!.Status.Should().Be("running");
        result.Value.PagesDone.Should().Be(12);
        result.Value.PagesTotal.Should().Be(40);
        result.Value.IsFinished.Should().BeFalse();
        handler.Calls.Single().Uri.Query.Should().Be("?jobId=3f2c");
    }

    [Fact]
    public async Task A_finished_result_keeps_the_models_JSON_as_text_and_reads_missing_fields_as_empty()
    {
        var handler = new FakeHandler { Respond = (_, _, _) => Task.FromResult(Answer(200,
            "{\"fileName\":\"minutes.docx\",\"pageCount\":0,\"outputFormat\":\"json\",\"data\":{\"document_type_id\":2,\"x\":[1,2]},\"model\":\"provider/model\",\"inputTokens\":6817,\"outputTokens\":1357,\"cost\":0.0123,\"usageEstimated\":true,\"durationMs\":22418}")) };

        var result = await Client(handler).GetJobResultAsync(Connection(), "3f2c", "t");

        var value = result.Value!;
        value.DataJson.Should().Be("{\"document_type_id\":2,\"x\":[1,2]}");
        value.InputTokens.Should().Be(6817);
        value.OutputTokens.Should().Be(1357);
        value.Cost.Should().Be(0.0123m);
        value.UsageEstimated.Should().BeTrue();
        value.DurationMs.Should().Be(22418);
        value.Text.Should().BeEmpty();
        value.Warning.Should().BeEmpty();

        var empty = new FakeHandler { Respond = (_, _, _) => Task.FromResult(Answer(200, "{\"data\":null}")) };
        (await Client(empty).ExtractAsync(Connection(), Document())).Value!.DataJson.Should().BeNull();
    }

    // ── Retries, time-outs ───────────────────────────────────────────────────

    [Fact]
    public async Task A_read_is_tried_once_more_after_a_connection_failure()
    {
        var handler = new FakeHandler
        {
            Respond = (_, n, _) => n == 1
                ? throw new HttpRequestException(HttpRequestError.ConnectionError, "refused")
                : Task.FromResult(Answer(200, "{\"jobId\":\"a\",\"status\":\"done\"}")),
        };

        var result = await Client(handler).GetJobAsync(Connection(), "a", "t");

        result.Succeeded.Should().BeTrue();
        handler.Calls.Should().HaveCount(2);
    }

    [Theory]
    [InlineData(ConverterOperation.GetServerTime, 2)]
    [InlineData(ConverterOperation.GetCapabilities, 2)]
    [InlineData(ConverterOperation.GetJob, 2)]
    [InlineData(ConverterOperation.GetJobResult, 2)]
    [InlineData(ConverterOperation.StartExtract, 1)]
    [InlineData(ConverterOperation.Extract, 1)]
    public async Task A_call_that_sends_a_file_is_never_sent_twice(ConverterOperation operation, int calls)
    {
        var handler = new FakeHandler { Respond = (_, _, _) => throw new HttpRequestException(HttpRequestError.NameResolutionError, "no such host") };

        var failure = await FailureOf(Client(handler), operation);

        failure!.Kind.Should().Be(ConverterFailureKind.Unreachable);
        failure.TransportError.Should().Be("NameResolutionError");
        failure.StatusCode.Should().BeNull();
        handler.Calls.Should().HaveCount(calls);
    }

    [Fact]
    public async Task No_answer_within_the_time_out_is_TimedOut_and_not_retried()
    {
        var handler = new FakeHandler
        {
            Respond = async (_, _, ct) => { await Task.Delay(TimeSpan.FromSeconds(30), ct); return Answer(200, "late"); },
        };

        var failure = (await Client(handler, callTimeout: TimeSpan.FromMilliseconds(100)).GetServerTimeAsync(Connection(), "t")).Failure;

        failure!.Kind.Should().Be(ConverterFailureKind.TimedOut);
        handler.Calls.Should().HaveCount(1);
    }

    [Fact]
    public async Task The_direct_extract_has_its_own_longer_time_out()
    {
        var handler = new FakeHandler
        {
            Respond = async (_, _, ct) => { await Task.Delay(TimeSpan.FromMilliseconds(300), ct); return Answer(200, "{\"data\":{}}"); },
        };
        var client = Client(handler, callTimeout: TimeSpan.FromMilliseconds(50), extractTimeout: TimeSpan.FromSeconds(30));

        (await client.ExtractAsync(Connection(), Document())).Succeeded.Should().BeTrue();
        (await client.StartExtractAsync(Connection(), Document())).Failure!.Kind.Should().Be(ConverterFailureKind.TimedOut);
    }

    [Fact]
    public async Task The_callers_own_cancellation_is_not_a_failure_of_the_service()
    {
        var handler = new FakeHandler
        {
            Respond = async (_, _, ct) => { await Task.Delay(TimeSpan.FromSeconds(30), ct); return Answer(200, ""); },
        };
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        var call = () => Client(handler).GetServerTimeAsync(Connection(), "t", cancel.Token);
        await call.Should().ThrowAsync<OperationCanceledException>();
    }

    // ── The registration ─────────────────────────────────────────────────────

    [Fact]
    public void The_registered_client_follows_no_redirect_keeps_no_cookie_and_logs_no_header_value()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddDocumentAiServices();
        using var provider = services.BuildServiceProvider();

        var options = provider.GetRequiredService<IOptionsMonitor<HttpClientFactoryOptions>>().Get(ConverterApiClient.HttpClientName);
        var builder = provider.GetRequiredService<HttpMessageHandlerBuilder>();
        foreach (var configure in options.HttpMessageHandlerBuilderActions) configure(builder);

        var primary = builder.PrimaryHandler.Should().BeOfType<SocketsHttpHandler>().Which;
        primary.AllowAutoRedirect.Should().BeFalse();
        primary.UseCookies.Should().BeFalse();
        options.ShouldRedactHeaderValue("X-API-Key").Should().BeTrue();
        options.ShouldRedactHeaderValue("Authorization").Should().BeTrue();
        options.ShouldRedactHeaderValue("X-OBase-Ref").Should().BeTrue();

        // The key's protector is keyed by its own purpose; without a configured key it says why.
        var protector = provider.GetRequiredKeyedService<ISecretProtector>(SecretPurposes.DocumentAiApiKey);
        protector.UnavailableReason.Should().NotBeNull();
    }

    [Fact]
    public async Task At_Trace_the_registered_client_writes_no_factory_log_line_and_the_key_is_in_no_message_or_property()
    {
        // The factory's header logger hides values only in its text; its state still carries every
        // raw header value. A probe client with the default loggers shows this capture sees that.
        var capture = new CapturingLoggerProvider();
        var handler = new FakeHandler
        {
            Respond = (req, _, _) => Task.FromResult(req.RequestUri!.AbsolutePath.EndsWith("/GetCapabilities")
                ? Answer(401, """{"error":{"message":"Invalid API key","type":"x","code":"y"}}""")
                : Answer(200, "t", "text/plain")),
        };
        var services = new ServiceCollection();
        services.AddLogging(b => b.SetMinimumLevel(LogLevel.Trace).AddProvider(capture));
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddDocumentAiServices();
        services.AddHttpClient(ConverterApiClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => handler);
        services.AddHttpClient("probe").ConfigurePrimaryHttpMessageHandler(() => handler);
        await using var provider = services.BuildServiceProvider();

        using (var scope = provider.CreateScope())
        {
            var client = scope.ServiceProvider.GetRequiredService<IDocumentExtractionClient>();
            (await client.GetServerTimeAsync(Connection(), "trace-test")).Succeeded.Should().BeTrue();
            (await client.GetCapabilitiesAsync(Connection(), "trace-test")).Failure!.Kind.Should().Be(ConverterFailureKind.Unauthorized);
        }
        var probe = provider.GetRequiredService<IHttpClientFactory>().CreateClient("probe");
        using (var request = new HttpRequestMessage(HttpMethod.Get, "https://converter.test/probe"))
        {
            request.Headers.Add("X-Probe", "PROBE-VALUE-1234");
            await probe.SendAsync(request);
        }

        var lines = capture.Lines.ToList();
        lines.Should().Contain(l => l.Category.StartsWith("System.Net.Http.HttpClient.probe") && l.Text.Contains("PROBE-VALUE-1234"),
            "the capture sees the raw header values a default factory logger hands over");
        lines.Should().NotContain(l => l.Category.StartsWith("System.Net.Http.HttpClient." + ConverterApiClient.HttpClientName));
        lines.Should().Contain(l => l.Category == typeof(ConverterApiClient).FullName && l.Text.Contains("Unauthorized"));
        lines.Should().OnlyContain(l => !l.Text.Contains(Key));
        handler.Calls.Should().Contain(c => c.Headers.ContainsKey("X-API-Key"), "the key was sent, in its header");
    }

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        public System.Collections.Concurrent.ConcurrentQueue<(string Category, string Text)> Lines { get; } = new();
        public ILogger CreateLogger(string categoryName) => new Logger(categoryName, Lines);
        public void Dispose() { }

        private sealed class Logger(string category, System.Collections.Concurrent.ConcurrentQueue<(string, string)> lines) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                // Everything a structured logger could keep: the text, each state value (sequences spelled out), the exception.
                var text = new StringBuilder(formatter(state, exception));
                if (state is IEnumerable<KeyValuePair<string, object?>> pairs)
                    foreach (var (name, value) in pairs)
                        text.Append(' ').Append(name).Append('=').Append(Spell(value));
                text.Append(' ').Append(exception);
                lines.Enqueue((category, text.ToString()));
            }

            private static string Spell(object? value) => value switch
            {
                null => "",
                string s => s,
                System.Collections.IEnumerable items => "[" + string.Join(",", items.Cast<object?>().Select(Spell)) + "]",
                _ => value.ToString() ?? "",
            };
        }
    }
}
