using System.Text.Json;
using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.DocumentAi;
using ActionTracker.Application.Features.DocumentAi.DTOs;
using ActionTracker.Application.Features.DocumentAi.Interfaces;
using ActionTracker.Application.Features.DocumentAi.Services;
using ActionTracker.Domain.Entities;
using ActionTracker.Infrastructure.Data;
using ActionTracker.Infrastructure.Security;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ActionTracker.Tests.Unit.DocumentAi;

/// <summary>
/// WO-2026-14 MM-1 — the settings service: a blank key keeps the saved one, missing fields keep
/// theirs, the feature cannot be on without an address, a key and a working protector (each refusal
/// saves nothing), a key saved on another server is reported, the test call's steps, and the key in
/// no answer and no log line.
/// </summary>
public class DocumentAiConfigServiceTests : IDisposable
{
    private const string Url = "https://converter.test/OConverter";
    private const string Marker = "sk-obase-SERVICEMARKER-0123456789";

    private readonly string _dbName = Guid.NewGuid().ToString();
    private readonly List<AppDbContext> _contexts = new();
    private readonly string _protectionKey = ConfiguredKeySecretProtectorTests.NewKey();
    private readonly FakeClient _client = new();
    private readonly ListLogger _log = new();

    public void Dispose() { foreach (var c in _contexts) c.Dispose(); }

    private AppDbContext NewDb()
    {
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseInMemoryDatabase(_dbName).Options);
        _contexts.Add(db);
        return db;
    }

    private ISecretProtector Protector(string? key) =>
        new ConfiguredKeySecretProtector(ConfiguredKeySecretProtectorTests.Config(("Key", key)), SecretPurposes.DocumentAiApiKey);

    private DocumentAiConfigService Service(string? protectionKey = "default") =>
        new(NewDb(), Protector(protectionKey == "default" ? _protectionKey : protectionKey), _client, _log);

    private DocumentAiConfig? Row() => NewDb().DocumentAiConfigs.AsNoTracking().SingleOrDefault();

    // ── Reading ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task With_nothing_saved_the_defaults_are_answered_and_say_what_is_missing()
    {
        var dto = await Service().GetAsync();

        dto.BaseUrl.Should().BeEmpty();
        dto.IsEnabled.Should().BeFalse();
        dto.IsActive.Should().BeFalse();
        dto.MaxWaitMinutes.Should().Be(30);
        dto.ImportsPerUserPerHour.Should().Be(10);
        dto.HasApiKey.Should().BeFalse();
        dto.CanEnable.Should().BeFalse();
        dto.Problems.Should().Equal(DocumentAiRules.NoAddressProblem, DocumentAiRules.NoKeyProblem);
        (await Service().IsActiveAsync()).Should().BeFalse();
    }

    // ── Saving ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task The_key_is_saved_protected_and_never_answered()
    {
        var dto = await Service().UpdateAsync(new UpdateDocumentAiConfigDto { BaseUrl = Url + "/", ApiKey = Marker }, "admin-1");

        dto.HasApiKey.Should().BeTrue();
        dto.BaseUrl.Should().Be(Url);
        dto.CanEnable.Should().BeTrue();
        JsonSerializer.Serialize(dto).Should().NotContain("SERVICEMARKER");

        var row = Row()!;
        row.Id.Should().Be(DocumentAiConfig.SingletonId);
        row.EncryptedApiKey.Should().StartWith("v1:").And.NotContain("SERVICEMARKER");
        row.CreatedBy.Should().Be("admin-1");
        row.UpdatedBy.Should().Be("admin-1");
        Protector(_protectionKey).Unprotect(row.EncryptedApiKey!).Should().Be(Marker);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task A_missing_or_blank_key_keeps_the_saved_key(string? key)
    {
        await Service().UpdateAsync(new UpdateDocumentAiConfigDto { BaseUrl = Url, ApiKey = Marker }, "a");
        var before = Row()!.EncryptedApiKey;

        await Service().UpdateAsync(new UpdateDocumentAiConfigDto { ApiKey = key, MaxWaitMinutes = 45 }, "b");

        Row()!.EncryptedApiKey.Should().Be(before);
        Row()!.MaxWaitMinutes.Should().Be(45);
    }

    [Fact]
    public async Task Every_missing_field_keeps_its_value()
    {
        await Service().UpdateAsync(new UpdateDocumentAiConfigDto
        {
            BaseUrl = Url, ApiKey = Marker, IsEnabled = true, MaxWaitMinutes = 60, ImportsPerUserPerHour = 5,
        }, "a");

        var dto = await Service().UpdateAsync(new UpdateDocumentAiConfigDto { ImportsPerUserPerHour = 7 }, "b");

        dto.BaseUrl.Should().Be(Url);
        dto.IsEnabled.Should().BeTrue();
        dto.IsActive.Should().BeTrue();
        dto.MaxWaitMinutes.Should().Be(60);
        dto.ImportsPerUserPerHour.Should().Be(7);
        dto.HasApiKey.Should().BeTrue();
        dto.UpdatedBy.Should().Be("b");
    }

    [Fact]
    public async Task Switching_on_without_a_key_or_an_address_is_refused_and_saves_nothing()
    {
        var noKey = () => Service().UpdateAsync(new UpdateDocumentAiConfigDto { BaseUrl = Url, IsEnabled = true }, "a");
        (await noKey.Should().ThrowAsync<DocumentAiConfigRefusedException>()).Which.Message.Should().Contain(DocumentAiRules.NoKeyProblem);
        Row().Should().BeNull();

        var noAddress = () => Service().UpdateAsync(new UpdateDocumentAiConfigDto { ApiKey = Marker, IsEnabled = true }, "a");
        (await noAddress.Should().ThrowAsync<DocumentAiConfigRefusedException>()).Which.Message.Should().Contain(DocumentAiRules.NoAddressProblem);
        Row().Should().BeNull();

        await Service().UpdateAsync(new UpdateDocumentAiConfigDto { BaseUrl = Url, ApiKey = Marker }, "a");
        var removeAddress = () => Service().UpdateAsync(new UpdateDocumentAiConfigDto { BaseUrl = "", IsEnabled = true }, "a");
        await removeAddress.Should().ThrowAsync<DocumentAiConfigRefusedException>();
        Row()!.BaseUrl.Should().Be(Url);
        Row()!.IsEnabled.Should().BeFalse();
    }

    [Fact]
    public async Task Without_a_protection_key_no_key_is_saved_the_feature_cannot_be_on_and_the_reason_is_given()
    {
        var service = Service(protectionKey: null);

        var save = () => service.UpdateAsync(new UpdateDocumentAiConfigDto { BaseUrl = Url, ApiKey = Marker }, "a");
        var refused = (await save.Should().ThrowAsync<DocumentAiConfigRefusedException>()).Which;
        refused.Message.Should().Contain(ConfiguredKeySecretProtector.MissingKeyReason).And.NotContain("SERVICEMARKER");
        Row().Should().BeNull();

        await Service(protectionKey: null).UpdateAsync(new UpdateDocumentAiConfigDto { BaseUrl = Url }, "a");
        var dto = await Service(protectionKey: null).GetAsync();
        dto.CanEnable.Should().BeFalse();
        dto.Problems.First().Should().Be(ConfiguredKeySecretProtector.MissingKeyReason);

        var enable = () => Service(protectionKey: null).UpdateAsync(new UpdateDocumentAiConfigDto { IsEnabled = true }, "a");
        (await enable.Should().ThrowAsync<DocumentAiConfigRefusedException>()).Which.Message.Should().Contain(ConfiguredKeySecretProtector.MissingKeyReason);
    }

    [Fact]
    public async Task A_key_saved_with_another_servers_protection_key_is_reported_and_turns_the_feature_off()
    {
        await Service().UpdateAsync(new UpdateDocumentAiConfigDto { BaseUrl = Url, ApiKey = Marker, IsEnabled = true }, "a");
        (await Service().IsActiveAsync()).Should().BeTrue();

        var otherServer = ConfiguredKeySecretProtectorTests.NewKey();
        var dto = await Service(otherServer).GetAsync();

        dto.IsEnabled.Should().BeTrue();
        dto.IsActive.Should().BeFalse();
        dto.HasApiKey.Should().BeTrue();
        dto.Problems.Should().ContainSingle().Which.Should().Contain("cannot be read on this server").And.Contain("Enter the API key again");
        (await Service(otherServer).IsActiveAsync()).Should().BeFalse();

        var keepOn = () => Service(otherServer).UpdateAsync(new UpdateDocumentAiConfigDto { MaxWaitMinutes = 40 }, "a");
        await keepOn.Should().ThrowAsync<DocumentAiConfigRefusedException>();
        Row()!.MaxWaitMinutes.Should().Be(30);

        // Entering the key again on this server repairs it.
        (await Service(otherServer).UpdateAsync(new UpdateDocumentAiConfigDto { ApiKey = Marker }, "a")).IsActive.Should().BeTrue();
    }

    [Fact]
    public async Task A_value_outside_its_rule_is_refused_by_the_service_too()
    {
        var http = () => Service().UpdateAsync(new UpdateDocumentAiConfigDto { BaseUrl = "http://h/OConverter" }, "a");
        await http.Should().ThrowAsync<ArgumentException>();
        var wait = () => Service().UpdateAsync(new UpdateDocumentAiConfigDto { MaxWaitMinutes = 121 }, "a");
        await wait.Should().ThrowAsync<ArgumentException>();
        var imports = () => Service().UpdateAsync(new UpdateDocumentAiConfigDto { ImportsPerUserPerHour = 0 }, "a");
        await imports.Should().ThrowAsync<ArgumentException>();
        var key = () => Service().UpdateAsync(new UpdateDocumentAiConfigDto { ApiKey = "two words" }, "a");
        (await key.Should().ThrowAsync<ArgumentException>()).Which.Message.Should().NotContain("two words");
        Row().Should().BeNull();
    }

    // ── For an import (MM-2) ─────────────────────────────────────────────────

    [Fact]
    public async Task An_import_gets_503_while_the_feature_is_off_or_cannot_work_and_the_connection_when_it_can()
    {
        var none = () => Service().EnsureAvailableAsync();
        (await none.Should().ThrowAsync<DocumentAiUnavailableException>()).Which.Message.Should().Be(DocumentAiUnavailableException.DefaultMessage);

        await Service().UpdateAsync(new UpdateDocumentAiConfigDto { BaseUrl = Url, ApiKey = Marker }, "a");
        var off = () => Service().EnsureAvailableAsync();
        await off.Should().ThrowAsync<DocumentAiUnavailableException>();

        await Service().UpdateAsync(new UpdateDocumentAiConfigDto { IsEnabled = true, MaxWaitMinutes = 20, ImportsPerUserPerHour = 3 }, "a");
        var settings = await Service().EnsureAvailableAsync();
        settings.Connection.BaseUrl.Should().Be(Url);
        settings.Connection.ApiKey.Should().Be(Marker);
        settings.MaxWaitMinutes.Should().Be(20);
        settings.ImportsPerUserPerHour.Should().Be(3);
        settings.ToString().Should().NotContain("SERVICEMARKER");

        var otherServer = () => Service(ConfiguredKeySecretProtectorTests.NewKey()).EnsureAvailableAsync();
        await otherServer.Should().ThrowAsync<DocumentAiUnavailableException>();
        var noProtection = () => Service(protectionKey: null).EnsureAvailableAsync();
        await noProtection.Should().ThrowAsync<DocumentAiUnavailableException>();
    }

    // ── The connection test ──────────────────────────────────────────────────

    [Fact]
    public async Task The_test_without_an_address_calls_nothing()
    {
        var result = await Service().TestAsync("a");

        result.Ok.Should().BeFalse();
        result.Failure!.Step.Should().Be("address");
        result.Reachable.Should().BeNull();
        _client.Calls.Should().BeEmpty();

        // A saved row without an address: the same.
        await Service().UpdateAsync(new UpdateDocumentAiConfigDto { MaxWaitMinutes = 40, ApiKey = Marker }, "a");
        var saved = await Service().TestAsync("a");
        saved.Failure!.Step.Should().Be("address");
        _client.Calls.Should().BeEmpty();
    }

    [Fact]
    public async Task The_test_asks_the_time_without_the_key_then_the_capabilities_with_the_saved_key()
    {
        await Service().UpdateAsync(new UpdateDocumentAiConfigDto { BaseUrl = Url, ApiKey = Marker }, "a");

        var result = await Service().TestAsync("a");

        result.Ok.Should().BeTrue();
        result.Reachable.Should().BeTrue();
        result.ServerTime.Should().Be("2026-12-10T09:00:00 Host: TEST");
        result.KeyAccepted.Should().BeTrue();
        result.ReadsPdfAndDocx.Should().BeTrue();
        result.MaxPdfSizeMB.Should().Be(50);
        result.MaxPagesLimit.Should().Be(200);
        result.JobsNote.Should().Be(DocumentAiTestNotes.Jobs);
        result.Failure.Should().BeNull();
        _client.Calls.Should().Equal(
            ("GetServerTime", DocumentAiRules.ConnectionTestReference),
            ("GetCapabilities", DocumentAiRules.ConnectionTestReference));
        _client.KeysSeen.Should().OnlyContain(k => k == Marker);
        JsonSerializer.Serialize(result).Should().NotContain("SERVICEMARKER");
    }

    [Fact]
    public async Task The_test_stops_at_the_first_step_that_fails()
    {
        await Service().UpdateAsync(new UpdateDocumentAiConfigDto { BaseUrl = Url }, "a");
        _client.Time = Fail<string>(ConverterFailureKind.Unreachable, ConverterOperation.GetServerTime);
        var unreachable = await Service().TestAsync("a");
        unreachable.Reachable.Should().BeFalse();
        unreachable.Failure!.Step.Should().Be("serverTime");
        unreachable.Failure.Kind.Should().Be("Unreachable");
        unreachable.Failure.Message.Should().Be(ConverterMessages.For(ConverterFailureKind.Unreachable));
        _client.Calls.Should().ContainSingle();

        _client.Time = ConverterResult<string>.Ok("t");
        var noKey = await Service().TestAsync("a");
        noKey.Reachable.Should().BeTrue();
        noKey.Failure!.Step.Should().Be("apiKey");
        noKey.Failure.Message.Should().Be(DocumentAiRules.NoKeyProblem);
        noKey.KeyAccepted.Should().BeNull();

        await Service().UpdateAsync(new UpdateDocumentAiConfigDto { ApiKey = Marker }, "a");
        var unreadable = await Service(ConfiguredKeySecretProtectorTests.NewKey()).TestAsync("a");
        unreadable.Failure!.Step.Should().Be("apiKey");
        unreadable.Failure.Message.Should().Contain("cannot be read on this server");

        _client.Capabilities = Fail<ConverterCapabilities>(ConverterFailureKind.Unauthorized, ConverterOperation.GetCapabilities, 401, "Invalid API key");
        var refused = await Service().TestAsync("a");
        refused.KeyAccepted.Should().BeFalse();
        refused.Failure!.Step.Should().Be("capabilities");
        refused.Failure.StatusCode.Should().Be(401);
        refused.Failure.ServiceMessage.Should().Be("Invalid API key");

        _client.Capabilities = Fail<ConverterCapabilities>(ConverterFailureKind.Unavailable, ConverterOperation.GetCapabilities, 503);
        (await Service().TestAsync("a")).KeyAccepted.Should().BeNull("a 503 says nothing about the key");
    }

    [Fact]
    public async Task No_log_line_carries_the_key()
    {
        await Service().UpdateAsync(new UpdateDocumentAiConfigDto { BaseUrl = Url, ApiKey = Marker, IsEnabled = true }, "admin-1");
        await Service().TestAsync("admin-1");
        var refused = () => Service(protectionKey: null).UpdateAsync(new UpdateDocumentAiConfigDto { ApiKey = Marker }, "admin-1");
        await refused.Should().ThrowAsync<DocumentAiConfigRefusedException>();

        _log.Lines.Should().Contain(l => l.Contains("settings saved by admin-1"));
        _log.Lines.Should().Contain(l => l.Contains("connection test by admin-1"));
        _log.Lines.Should().OnlyContain(l => !l.Contains("SERVICEMARKER") && !l.Contains(_protectionKey));
    }

    // ── Fakes ────────────────────────────────────────────────────────────────

    private static ConverterResult<T> Fail<T>(ConverterFailureKind kind, ConverterOperation op, int? status = null, string? message = null) =>
        ConverterResult<T>.Fail(new ConverterFailure { Kind = kind, Operation = op, StatusCode = status, ServiceMessage = message });

    private sealed class FakeClient : IDocumentExtractionClient
    {
        public List<(string Call, string Reference)> Calls { get; } = new();
        public List<string> KeysSeen { get; } = new();
        public ConverterResult<string> Time { get; set; } = ConverterResult<string>.Ok("2026-12-10T09:00:00 Host: TEST");
        public ConverterResult<ConverterCapabilities> Capabilities { get; set; } = ConverterResult<ConverterCapabilities>.Ok(new(
            new[] { ".pdf" }, Array.Empty<string>(), new[] { ".pdf", ".docx", ".txt" }, 50, 10, 200, Array.Empty<string>()));

        public Task<ConverterResult<string>> GetServerTimeAsync(DocumentAiConnection connection, string reference, CancellationToken ct = default)
        {
            Calls.Add(("GetServerTime", reference));
            return Task.FromResult(Time);
        }

        public Task<ConverterResult<ConverterCapabilities>> GetCapabilitiesAsync(DocumentAiConnection connection, string reference, CancellationToken ct = default)
        {
            Calls.Add(("GetCapabilities", reference));
            KeysSeen.Add(connection.ApiKey);
            return Task.FromResult(Capabilities);
        }

        public Task<ConverterResult<string>> StartExtractAsync(DocumentAiConnection c, ExtractionRequest r, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<ConverterResult<ConverterJob>> GetJobAsync(DocumentAiConnection c, string j, string r, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<ConverterResult<ExtractionResult>> GetJobResultAsync(DocumentAiConnection c, string j, string r, CancellationToken ct = default) => throw new NotSupportedException();
        public Task<ConverterResult<ExtractionResult>> ExtractAsync(DocumentAiConnection c, ExtractionRequest r, CancellationToken ct = default) => throw new NotSupportedException();
    }

    private sealed class ListLogger : ILogger<DocumentAiConfigService>
    {
        public List<string> Lines { get; } = new();
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            Lines.Add(formatter(state, exception) + " " + state + " " + exception);
    }
}
