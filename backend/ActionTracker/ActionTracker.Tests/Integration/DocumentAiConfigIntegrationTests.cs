using System.Collections.Concurrent;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.DocumentAi;
using ActionTracker.Application.Permissions;
using ActionTracker.Domain.Constants;
using ActionTracker.Domain.Entities;
using ActionTracker.Infrastructure.Data;
using ActionTracker.Infrastructure.DocumentAi;
using ActionTracker.Infrastructure.Security;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Serilog.Core;
using Serilog.Events;

namespace ActionTracker.Tests.Integration;

/// <summary>
/// The MM-1 test host: the usual one plus a protection key of its own (none, or one that is not
/// 256 bits, for the "cannot be switched on" hosts), the HttpClient's own log lines down to header
/// level, a sink keeping every log event, and a fake ConverterAPI behind the named client — no
/// request ever leaves the process.
/// </summary>
public abstract class DocumentAiFactoryBase : ActionTrackerWebApplicationFactory
{
    protected abstract string ProtectionKeyValue { get; }

    public FakeConverter Converter { get; } = new();
    public ConcurrentQueue<LogEvent> Events { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            [ConfiguredKeySecretProtector.Section + ":Key"] = ProtectionKeyValue,
            // Header lines are written at Trace: let them through, so "no key in any log" means something.
            ["Serilog:MinimumLevel:Override:System.Net.Http.HttpClient"] = "Verbose",
        }));
        builder.ConfigureServices(services =>
        {
            services.AddSingleton<ILogEventSink>(new Sink(Events));
            services.AddHttpClient(ConverterApiClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => Converter);
            services.AddHttpClient(ProbeClient).ConfigurePrimaryHttpMessageHandler(() => Converter);
        });
    }

    /// <summary>A client with the factory's default loggers, to show what this sink would see of a header.</summary>
    public const string ProbeClient = "mm1-log-probe";

    private sealed class Sink(ConcurrentQueue<LogEvent> events) : ILogEventSink
    {
        public void Emit(LogEvent logEvent) => events.Enqueue(logEvent);
    }

    /// <summary>GetServerTime answers text; GetCapabilities answers the document's JSON for <see cref="AcceptedKey"/>, else the bad-key 401.</summary>
    public sealed class FakeConverter : HttpMessageHandler
    {
        public sealed record Seen(HttpMethod Method, Uri Uri, IReadOnlyDictionary<string, string> Headers);

        public ConcurrentQueue<Seen> Requests { get; } = new();
        public string AcceptedKey { get; set; } = string.Empty;

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var headers = request.Headers.ToDictionary(h => h.Key, h => string.Join(",", h.Value), StringComparer.OrdinalIgnoreCase);
            Requests.Enqueue(new Seen(request.Method, request.RequestUri!, headers));

            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/GetServerTime", StringComparison.Ordinal))
                return Answer(HttpStatusCode.OK, "2026-12-10T09:00:00.0000000Z Host: FAKE", "text/plain");
            if (path.EndsWith("/GetCapabilities", StringComparison.Ordinal))
                return headers.TryGetValue("X-API-Key", out var key) && key == AcceptedKey && key.Length > 0
                    ? Answer(HttpStatusCode.OK,
                        """{"pdfExtensions":[".pdf"],"imageExtensions":[".png"],"documentExtensions":[".pdf",".docx",".txt"],"maxPdfSizeMB":50,"maxImageSizeMB":10,"maxPagesLimit":200,"extractModels":["m"]}""",
                        "application/json")
                    : Answer(HttpStatusCode.Unauthorized,
                        """{"error":{"message":"Invalid API key","type":"invalid_request_error","code":"invalid_api_key"}}""",
                        "application/json");
            return Answer(HttpStatusCode.NotFound, "", "text/plain");
        }

        private static Task<HttpResponseMessage> Answer(HttpStatusCode status, string body, string type) =>
            Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, type) });

        // The client factory disposes expired handler chains; this one instance serves the whole host.
        protected override void Dispose(bool disposing) { }
    }
}

public sealed class DocumentAiFactory : DocumentAiFactoryBase
{
    public string ProtectionKey { get; } = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
    protected override string ProtectionKeyValue => ProtectionKey;
}

public sealed class DocumentAiNoKeyFactory : DocumentAiFactoryBase
{
    protected override string ProtectionKeyValue => string.Empty;
}

public sealed class DocumentAiShortKeyFactory : DocumentAiFactoryBase
{
    protected override string ProtectionKeyValue => Convert.ToBase64String(RandomNumberGenerator.GetBytes(16));
}

/// <summary>
/// The API's Serilog logger is the static one of the last host started; the class reading log
/// events runs on its own (see <see cref="OutlookAddinLogCaptureCollection"/>).
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class DocumentAiLogCaptureCollection
{
    public const string Name = "Document AI log capture (not parallel)";
}

/// <summary>
/// WO-2026-14 MM-1 through the real pipeline: who may read, save and test the settings; the status
/// route for everyone signed in; the key protected in the row and absent from every answer, every
/// request address and every log event (the HttpClient's header lines included); the refusals.
/// </summary>
[Collection(DocumentAiLogCaptureCollection.Name)]
public class DocumentAiConfigIntegrationTests : TagsIntegrationTestBase, IClassFixture<DocumentAiFactory>
{
    private const string Url = "https://converter.test/OConverter";
    private const string Marker = "sk-obase-INTEGRATIONMARKER-9f8e7d6c5b4a";

    private readonly DocumentAiFactory _factory;

    public DocumentAiConfigIntegrationTests(DocumentAiFactory factory) : base(factory)
    {
        _factory = factory;
        factory.Converter.AcceptedKey = Marker;
    }

    private async Task<Session> ViewOnlyAsync(string n)
    {
        var s = await SignInAsync($"mm1.viewonly.{n}", AppRoles.Viewer);
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        db.UserPermissionOverrides.Add(new UserPermissionOverride
        {
            Id = Guid.NewGuid(), UserId = s.UserId, UserDisplayName = s.UserId,
            AreaId = PermissionCatalogSeeder.AreaDocumentAi, AreaName = "DocumentAi",
            ActionId = PermissionCatalogSeeder.ActionView, ActionName = "View", IsGranted = true, IsActive = true,
            CreatedBy = "integration-test",
        });
        await db.SaveChangesAsync();
        return s;
    }

    private async Task<DocumentAiConfig?> RowAsync()
    {
        using var scope = Factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        return await db.DocumentAiConfigs.AsNoTracking().SingleOrDefaultAsync();
    }

    private static async Task<JsonNode> DataAsync(HttpResponseMessage r) =>
        JsonNode.Parse(await r.Content.ReadAsStringAsync())!["data"]!;

    [Fact]
    public async Task Reading_needs_View_saving_and_testing_need_Edit_and_the_status_needs_only_sign_in()
    {
        var n = Guid.NewGuid().ToString("N")[..8];
        var admin = await SignInAsync($"mm1.admin.{n}", AppRoles.Admin);
        var viewer = await SignInAsync($"mm1.viewer.{n}", AppRoles.Viewer);
        var viewOnly = await ViewOnlyAsync(n);
        var pmo = await SignInAsync($"mm1.pmo.{n}", AppRoles.PmoHead);

        var put = new { maxWaitMinutes = 30 };
        foreach (var (method, route, body) in new (HttpMethod, string, object?)[]
                 {
                     (HttpMethod.Get, "/api/document-ai-config", null),
                     (HttpMethod.Put, "/api/document-ai-config", put),
                     (HttpMethod.Post, "/api/document-ai-config/test", null),
                     (HttpMethod.Get, "/api/document-ai/status", null),
                 })
            (await StatusAsync(method, route, null, body)).Should().Be(HttpStatusCode.Unauthorized, route);

        foreach (var who in new[] { viewer, pmo })
        {
            (await StatusAsync(HttpMethod.Get, "/api/document-ai-config", who)).Should().Be(HttpStatusCode.Forbidden);
            (await StatusAsync(HttpMethod.Put, "/api/document-ai-config", who, put)).Should().Be(HttpStatusCode.Forbidden);
            (await StatusAsync(HttpMethod.Post, "/api/document-ai-config/test", who)).Should().Be(HttpStatusCode.Forbidden);
            (await StatusAsync(HttpMethod.Get, "/api/document-ai/status", who)).Should().Be(HttpStatusCode.OK);
        }

        (await StatusAsync(HttpMethod.Get, "/api/document-ai-config", viewOnly)).Should().Be(HttpStatusCode.OK);
        (await StatusAsync(HttpMethod.Put, "/api/document-ai-config", viewOnly, put)).Should().Be(HttpStatusCode.Forbidden);
        (await StatusAsync(HttpMethod.Post, "/api/document-ai-config/test", viewOnly)).Should().Be(HttpStatusCode.Forbidden);

        (await StatusAsync(HttpMethod.Get, "/api/document-ai-config", admin)).Should().Be(HttpStatusCode.OK);
        (await StatusAsync(HttpMethod.Put, "/api/document-ai-config", admin, put)).Should().Be(HttpStatusCode.OK);
        (await StatusAsync(HttpMethod.Post, "/api/document-ai-config/test", admin)).Should().Be(HttpStatusCode.OK);
    }

    private async Task<HttpStatusCode> StatusAsync(HttpMethod method, string url, Session? as_, object? body = null) =>
        (await SendAsync(method, url, as_, body)).StatusCode;

    [Fact]
    public async Task The_key_is_saved_protected_used_only_in_its_header_and_never_answered_or_logged()
    {
        var n = Guid.NewGuid().ToString("N")[..8];
        var admin = await SignInAsync($"mm1.flow.{n}", AppRoles.Admin);
        var viewer = await SignInAsync($"mm1.flowviewer.{n}", AppRoles.Viewer);
        var answers = new List<string>();
        async Task<HttpResponseMessage> Send(HttpMethod m, string url, Session s, object? body = null)
        {
            var r = await SendAsync(m, url, s, body);
            answers.Add(await r.Content.ReadAsStringAsync());
            return r;
        }

        // Off until it can work.
        var refused = await Send(HttpMethod.Put, "/api/document-ai-config", admin, new { isEnabled = true, baseUrl = "" });
        refused.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await MessageAsync(refused)).Should().Contain(DocumentAiRules.NoAddressProblem);
        (await DataAsync(await Send(HttpMethod.Get, "/api/document-ai/status", viewer)))["enabled"]!.GetValue<bool>().Should().BeFalse();

        // Saved.
        var saved = await Send(HttpMethod.Put, "/api/document-ai-config", admin, new { baseUrl = Url + "/", apiKey = Marker, maxWaitMinutes = 20 });
        saved.StatusCode.Should().Be(HttpStatusCode.OK);
        var dto = await DataAsync(saved);
        dto["baseUrl"]!.GetValue<string>().Should().Be(Url);
        dto["hasApiKey"]!.GetValue<bool>().Should().BeTrue();
        dto["isEnabled"]!.GetValue<bool>().Should().BeFalse();
        dto["canEnable"]!.GetValue<bool>().Should().BeTrue();
        dto["problems"]!.AsArray().Should().BeEmpty();
        dto.AsObject().Select(p => p.Key).Should().NotContain(k => k.Contains("key", StringComparison.OrdinalIgnoreCase) && k != "hasApiKey");

        var row = (await RowAsync())!;
        row.EncryptedApiKey.Should().StartWith("v1:").And.NotContain("INTEGRATIONMARKER");
        new ConfiguredKeySecretProtector(
                new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["SecretProtection:Key"] = _factory.ProtectionKey }).Build(),
                SecretPurposes.DocumentAiApiKey)
            .Unprotect(row.EncryptedApiKey!).Should().Be(Marker);

        // The test: time without the key, capabilities with it in its header only.
        _factory.Converter.Requests.Clear();
        var test = await Send(HttpMethod.Post, "/api/document-ai-config/test", admin);
        test.StatusCode.Should().Be(HttpStatusCode.OK);
        var result = await DataAsync(test);
        result["ok"]!.GetValue<bool>().Should().BeTrue();
        result["reachable"]!.GetValue<bool>().Should().BeTrue();
        result["keyAccepted"]!.GetValue<bool>().Should().BeTrue();
        result["readsPdfAndDocx"]!.GetValue<bool>().Should().BeTrue();

        var seen = _factory.Converter.Requests.ToList();
        seen.Select(r => r.Uri.AbsolutePath).Should().Equal(
            "/OConverter/api/OBaseConverter/GetServerTime", "/OConverter/api/OBaseConverter/GetCapabilities");
        seen.Should().OnlyContain(r => r.Uri.Host == "converter.test" && !r.Uri.ToString().Contains("INTEGRATIONMARKER"));
        seen[0].Headers.Should().NotContainKey("X-API-Key");
        seen[1].Headers["X-API-Key"].Should().Be(Marker);
        seen.Should().OnlyContain(r => r.Headers["X-OBase-App"] == DocumentAiRules.AppHeaderValue
                                       && r.Headers["X-OBase-Ref"] == DocumentAiRules.ConnectionTestReference);

        // On, then the status says so.
        var on = await Send(HttpMethod.Put, "/api/document-ai-config", admin, new { isEnabled = true });
        on.StatusCode.Should().Be(HttpStatusCode.OK);
        (await DataAsync(on))["isActive"]!.GetValue<bool>().Should().BeTrue();
        (await DataAsync(await Send(HttpMethod.Get, "/api/document-ai/status", viewer)))["enabled"]!.GetValue<bool>().Should().BeTrue();
        (await DataAsync(await Send(HttpMethod.Get, "/api/document-ai-config", admin)))["hasApiKey"]!.GetValue<bool>().Should().BeTrue();

        // A key the service refuses: the answer says so, still without the key.
        await Send(HttpMethod.Put, "/api/document-ai-config", admin, new { apiKey = "sk-obase-WRONG-INTEGRATIONMARKER-x" });
        var wrong = await DataAsync(await Send(HttpMethod.Post, "/api/document-ai-config/test", admin));
        wrong["keyAccepted"]!.GetValue<bool>().Should().BeFalse();
        wrong["failure"]!["step"]!.GetValue<string>().Should().Be("capabilities");
        wrong["failure"]!["statusCode"]!.GetValue<int>().Should().Be(401);
        wrong["failure"]!["serviceMessage"]!.GetValue<string>().Should().Be("Invalid API key");

        // A malformed key: 400 without echoing it.
        var bad = await Send(HttpMethod.Put, "/api/document-ai-config", admin, new { apiKey = "two words INTEGRATIONMARKER" });
        bad.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // Put it back off, the key unchanged.
        (await Send(HttpMethod.Put, "/api/document-ai-config", admin, new { isEnabled = false, apiKey = Marker })).StatusCode.Should().Be(HttpStatusCode.OK);

        answers.Should().OnlyContain(a => !a.Contains("INTEGRATIONMARKER"));
        answers.Should().OnlyContain(a => !a.Contains(_factory.ProtectionKey));

        // A client with the factory's default loggers, through the same fake: its header line reaches
        // this sink at Trace with the raw value as a property — so the sink would have seen the key.
        using (var scope = Factory.Services.CreateScope())
        using (var probe = new HttpRequestMessage(HttpMethod.Get, Url + "/api/OBaseConverter/GetServerTime"))
        {
            probe.Headers.Add("X-Probe", "PROBE-INTEGRATIONPROBE");
            await scope.ServiceProvider.GetRequiredService<IHttpClientFactory>().CreateClient(DocumentAiFactoryBase.ProbeClient).SendAsync(probe);
        }

        // The log: no line of the factory's loggers for the ConverterAPI client, the service's own
        // lines there, and no key anywhere — text, properties (sequences spelled out) or exception.
        var events = _factory.Events.ToList();
        var rendered = events.Select(e => e.RenderMessage() + " " + string.Join(" ", e.Properties.Select(p => p.Key + "=" + p.Value)) + " " + e.Exception).ToList();
        rendered.Should().Contain(l => l.Contains("System.Net.Http.HttpClient." + DocumentAiFactoryBase.ProbeClient) && l.Contains("PROBE-INTEGRATIONPROBE"),
            "header lines at Trace reach this sink with their raw values");
        rendered.Should().NotContain(l => l.Contains("System.Net.Http.HttpClient." + ConverterApiClient.HttpClientName + "."));
        rendered.Should().Contain(l => l.Contains("ConverterAPI GetCapabilities") && l.Contains("Unauthorized"));
        rendered.Should().Contain(l => l.Contains("settings saved by") && l.Contains(admin.UserId));
        rendered.Should().Contain(l => l.Contains("connection test by") && l.Contains(admin.UserId));
        rendered.Should().OnlyContain(l => !l.Contains("INTEGRATIONMARKER") && !l.Contains(_factory.ProtectionKey));
    }

    [Fact]
    public async Task A_value_outside_its_rule_is_400_with_the_reason_and_saves_nothing()
    {
        var n = Guid.NewGuid().ToString("N")[..8];
        var admin = await SignInAsync($"mm1.rules.{n}", AppRoles.Admin);
        var before = await RowAsync();

        foreach (var body in new object[]
                 {
                     new { baseUrl = "http://converter.test/OConverter" },
                     new { baseUrl = "https://user:pw@converter.test/OConverter" },
                     new { baseUrl = "converter.test" },
                     new { maxWaitMinutes = 4 },
                     new { maxWaitMinutes = 121 },
                     new { importsPerUserPerHour = 0 },
                     new { importsPerUserPerHour = 101 },
                 })
        {
            var r = await SendAsync(HttpMethod.Put, "/api/document-ai-config", admin, body);
            r.StatusCode.Should().Be(HttpStatusCode.BadRequest, body.ToString());
        }

        var after = await RowAsync();
        (after?.UpdatedAt).Should().Be(before?.UpdatedAt);
    }
}

/// <summary>Without a protection key, or with one that is not 256 bits, the API starts, says why, and the feature stays off.</summary>
public abstract class DocumentAiWithoutUsableKeyTests<TFactory> : TagsIntegrationTestBase
    where TFactory : DocumentAiFactoryBase
{
    private const string Marker = "sk-obase-NOKEYMARKER-0011223344";

    protected DocumentAiWithoutUsableKeyTests(TFactory factory) : base(factory) { }

    protected abstract string ExpectedReason { get; }

    [Fact]
    public async Task The_API_starts_says_why_and_neither_a_key_nor_switching_on_is_accepted()
    {
        var n = Guid.NewGuid().ToString("N")[..8];
        var admin = await SignInAsync($"mm1.nokey.{n}", AppRoles.Admin);

        var get = await SendAsync(HttpMethod.Get, "/api/document-ai-config", admin);
        get.StatusCode.Should().Be(HttpStatusCode.OK);
        var dto = JsonNode.Parse(await get.Content.ReadAsStringAsync())!["data"]!;
        dto["canEnable"]!.GetValue<bool>().Should().BeFalse();
        dto["problems"]!.AsArray()[0]!.GetValue<string>().Should().Be(ExpectedReason);

        var key = await SendAsync(HttpMethod.Put, "/api/document-ai-config", admin, new { baseUrl = "https://converter.test/OConverter", apiKey = Marker });
        key.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        var keyAnswer = await key.Content.ReadAsStringAsync();
        keyAnswer.Should().Contain("The API key cannot be saved").And.NotContain("NOKEYMARKER");

        (await SendAsync(HttpMethod.Put, "/api/document-ai-config", admin, new { baseUrl = "https://converter.test/OConverter" }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        var on = await SendAsync(HttpMethod.Put, "/api/document-ai-config", admin, new { isEnabled = true });
        on.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        (await MessageAsync(on)).Should().Contain(ExpectedReason);

        var status = await SendAsync(HttpMethod.Get, "/api/document-ai/status", admin);
        JsonNode.Parse(await status.Content.ReadAsStringAsync())!["data"]!["enabled"]!.GetValue<bool>().Should().BeFalse();
    }
}

public class DocumentAiNoProtectionKeyTests(DocumentAiNoKeyFactory factory)
    : DocumentAiWithoutUsableKeyTests<DocumentAiNoKeyFactory>(factory), IClassFixture<DocumentAiNoKeyFactory>
{
    protected override string ExpectedReason => ConfiguredKeySecretProtector.MissingKeyReason;
}

public class DocumentAiShortProtectionKeyTests(DocumentAiShortKeyFactory factory)
    : DocumentAiWithoutUsableKeyTests<DocumentAiShortKeyFactory>(factory), IClassFixture<DocumentAiShortKeyFactory>
{
    protected override string ExpectedReason => ConfiguredKeySecretProtector.NotAKeyReason;
}
