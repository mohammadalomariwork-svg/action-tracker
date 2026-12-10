using System.Diagnostics;
using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.DocumentAi.DTOs;
using ActionTracker.Application.Features.DocumentAi.Interfaces;
using ActionTracker.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace ActionTracker.Application.Features.DocumentAi.Services;

/// <summary>
/// The AI document parsing settings (WO-2026-14 MM-1): one row, the key protected by the keyed
/// <see cref="ISecretProtector"/> of <see cref="SecretPurposes.DocumentAiApiKey"/>. The key is
/// read only to make a call or to tell whether it can be read on this server; it is never
/// returned, logged or put in an exception.
/// </summary>
public sealed class DocumentAiConfigService : IDocumentAiConfigService
{
    private readonly IAppDbContext _db;
    private readonly ISecretProtector _protector;
    private readonly IDocumentExtractionClient _client;
    private readonly ILogger<DocumentAiConfigService> _logger;

    public DocumentAiConfigService(
        IAppDbContext db,
        [FromKeyedServices(SecretPurposes.DocumentAiApiKey)] ISecretProtector protector,
        IDocumentExtractionClient client,
        ILogger<DocumentAiConfigService> logger)
    {
        _db = db;
        _protector = protector;
        _client = client;
        _logger = logger;
    }

    private Task<DocumentAiConfig?> LoadAsync(bool tracked, CancellationToken ct)
    {
        var rows = tracked ? _db.DocumentAiConfigs : _db.DocumentAiConfigs.AsNoTracking();
        return rows.FirstOrDefaultAsync(c => c.Id == DocumentAiConfig.SingletonId, ct);
    }

    private static bool HasKey(DocumentAiConfig? row) => !string.IsNullOrEmpty(row?.EncryptedApiKey);

    /// <summary>Why the saved key cannot be read here (null = it can, or none is saved); <paramref name="key"/> = the key when it can.</summary>
    private string? KeyReadProblem(DocumentAiConfig? row, out string key)
    {
        key = string.Empty;
        if (!HasKey(row)) return null;
        if (_protector.UnavailableReason is { } reason) return reason;
        try
        {
            key = _protector.Unprotect(row!.EncryptedApiKey!);
            return key.Length == 0 ? "The saved value is empty." : null;
        }
        catch (SecretUnreadableException ex) { return ex.Message; }
        catch (SecretProtectionUnavailableException ex) { return ex.Message; }
    }

    private IReadOnlyList<string> ProblemsOf(DocumentAiConfig? row, string? keyReadProblem) =>
        DocumentAiRules.Problems(row?.BaseUrl, HasKey(row), _protector.UnavailableReason, keyReadProblem);

    private DocumentAiConfigDto ToDto(DocumentAiConfig? row)
    {
        var problems = ProblemsOf(row, KeyReadProblem(row, out _));
        var defaults = new DocumentAiConfig();
        return new DocumentAiConfigDto
        {
            BaseUrl               = row?.BaseUrl ?? string.Empty,
            IsEnabled             = row?.IsEnabled ?? false,
            IsActive              = DocumentAiRules.IsActive(row?.IsEnabled ?? false, problems),
            MaxWaitMinutes        = row?.MaxWaitMinutes ?? defaults.MaxWaitMinutes,
            ImportsPerUserPerHour = row?.ImportsPerUserPerHour ?? defaults.ImportsPerUserPerHour,
            HasApiKey             = HasKey(row),
            CanEnable             = problems.Count == 0,
            Problems              = problems,
            UpdatedAt             = row?.UpdatedAt ?? row?.CreatedAt,
            UpdatedBy             = row?.UpdatedBy ?? row?.CreatedBy,
        };
    }

    public async Task<DocumentAiConfigDto> GetAsync(CancellationToken ct = default) =>
        ToDto(await LoadAsync(tracked: false, ct));

    public async Task<DocumentAiConfigDto> UpdateAsync(UpdateDocumentAiConfigDto dto, string? userId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(dto);

        // The validator answers these first (400); checked again here so no other caller can save them.
        if (dto.BaseUrl is not null && DocumentAiRules.BaseUrlProblem(dto.BaseUrl) is { } urlProblem)
            throw new ArgumentException(urlProblem);
        if (!string.IsNullOrWhiteSpace(dto.ApiKey) && DocumentAiRules.ApiKeyProblem(dto.ApiKey) is { } keyProblem)
            throw new ArgumentException(keyProblem);
        if (dto.MaxWaitMinutes is int wait && DocumentAiRules.MaxWaitMinutesProblem(wait) is { } waitProblem)
            throw new ArgumentException(waitProblem);
        if (dto.ImportsPerUserPerHour is int imports && DocumentAiRules.ImportsPerHourProblem(imports) is { } importsProblem)
            throw new ArgumentException(importsProblem);

        var now = DateTime.UtcNow;
        var row = await LoadAsync(tracked: true, ct);
        var isNew = row is null;
        row ??= new DocumentAiConfig { Id = DocumentAiConfig.SingletonId, CreatedAt = now, CreatedBy = userId };

        if (dto.BaseUrl is not null) row.BaseUrl = DocumentAiRules.NormalizeBaseUrl(dto.BaseUrl);
        if (dto.MaxWaitMinutes is int w) row.MaxWaitMinutes = w;
        if (dto.ImportsPerUserPerHour is int i) row.ImportsPerUserPerHour = i;
        if (dto.IsEnabled is bool enabled) row.IsEnabled = enabled;

        var keyReplaced = false;
        if (!string.IsNullOrWhiteSpace(dto.ApiKey))
        {
            if (_protector.UnavailableReason is { } reason)
                throw new DocumentAiConfigRefusedException("The API key cannot be saved: " + reason);
            row.EncryptedApiKey = _protector.Protect(dto.ApiKey);
            keyReplaced = true;
        }

        if (row.IsEnabled)
        {
            var problems = ProblemsOf(row, keyReplaced ? null : KeyReadProblem(row, out _));
            if (problems.Count > 0)
                throw new DocumentAiConfigRefusedException(
                    "AI document parsing cannot be switched on: " + string.Join(" ", problems));
        }

        row.UpdatedAt = now;
        row.UpdatedBy = userId;
        if (isNew) _db.DocumentAiConfigs.Add(row);

        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException) when (isNew)
        {
            // Two first saves at the same moment: the single row's key lets one of them in.
            throw new DocumentAiConfigConflictException();
        }

        _logger.LogInformation(
            "AI document parsing settings saved by {UserId}: enabled {IsEnabled}, key replaced {KeyReplaced}",
            userId ?? "(unknown)", row.IsEnabled, keyReplaced);

        return ToDto(row);
    }

    public async Task<DocumentAiTestResultDto> TestAsync(string? userId, CancellationToken ct = default)
    {
        var row = await LoadAsync(tracked: false, ct);
        var result = new DocumentAiTestResultDto { TestedAt = DateTime.UtcNow, BaseUrl = row?.BaseUrl ?? string.Empty };
        var watch = Stopwatch.StartNew();

        try
        {
            if (row is null || DocumentAiRules.NormalizeBaseUrl(row.BaseUrl).Length == 0)
            {
                result.Failure = new DocumentAiTestFailureDto { Step = "address", Message = DocumentAiRules.NoAddressProblem + " Save the address first." };
                return result;
            }

            var keyProblem = KeyReadProblem(row, out var key);
            var connection = new DocumentAiConnection(row.BaseUrl, key);

            var time = await _client.GetServerTimeAsync(connection, DocumentAiRules.ConnectionTestReference, ct);
            if (!time.Succeeded)
            {
                result.Reachable = false;
                result.Failure = FailureOf("serverTime", time.Failure!);
                return result;
            }
            result.Reachable = true;
            result.ServerTime = time.Value;

            if (!HasKey(row))
            {
                result.Failure = new DocumentAiTestFailureDto { Step = "apiKey", Message = DocumentAiRules.NoKeyProblem };
                return result;
            }
            if (keyProblem is not null)
            {
                result.Failure = new DocumentAiTestFailureDto
                {
                    Step = "apiKey",
                    Message = $"The saved API key cannot be read on this server: {keyProblem} Enter the API key again.",
                };
                return result;
            }

            var capabilities = await _client.GetCapabilitiesAsync(connection, DocumentAiRules.ConnectionTestReference, ct);
            if (!capabilities.Succeeded)
            {
                result.KeyAccepted = capabilities.Failure!.Kind == ConverterFailureKind.Unauthorized ? false : null;
                result.Failure = FailureOf("capabilities", capabilities.Failure);
                return result;
            }

            var found = capabilities.Value!;
            result.KeyAccepted = true;
            result.DocumentExtensions = found.DocumentExtensions;
            result.MaxPdfSizeMB = found.MaxPdfSizeMB;
            result.MaxPagesLimit = found.MaxPagesLimit;
            result.ReadsPdfAndDocx =
                found.DocumentExtensions.Contains(".pdf", StringComparer.OrdinalIgnoreCase)
                && found.DocumentExtensions.Contains(".docx", StringComparer.OrdinalIgnoreCase);
            result.Ok = true;
            return result;
        }
        finally
        {
            _logger.LogInformation(
                "AI document parsing connection test by {UserId}: ok {Ok}, reachable {Reachable}, key accepted {KeyAccepted}, failed step {Step}, kind {Kind}, {ElapsedMs} ms",
                userId ?? "(unknown)", result.Ok, result.Reachable, result.KeyAccepted, result.Failure?.Step, result.Failure?.Kind, watch.ElapsedMilliseconds);
        }
    }

    private static DocumentAiTestFailureDto FailureOf(string step, ConverterFailure failure) => new()
    {
        Step = step,
        Kind = failure.Kind.ToString(),
        StatusCode = failure.StatusCode,
        Message = failure.Sentence,
        ServiceMessage = failure.ServiceMessage,
    };

    public async Task<bool> IsActiveAsync(CancellationToken ct = default)
    {
        var row = await LoadAsync(tracked: false, ct);
        return DocumentAiRules.IsActive(row?.IsEnabled ?? false, ProblemsOf(row, KeyReadProblem(row, out _)));
    }

    public async Task<DocumentAiSettings> EnsureAvailableAsync(CancellationToken ct = default)
    {
        var row = await LoadAsync(tracked: false, ct);
        var keyProblem = KeyReadProblem(row, out var key);
        if (row is null || !DocumentAiRules.IsActive(row.IsEnabled, ProblemsOf(row, keyProblem)))
            throw new DocumentAiUnavailableException();
        return new DocumentAiSettings(new DocumentAiConnection(row.BaseUrl, key), row.MaxWaitMinutes, row.ImportsPerUserPerHour);
    }
}
