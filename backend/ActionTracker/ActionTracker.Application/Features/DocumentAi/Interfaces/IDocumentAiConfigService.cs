using ActionTracker.Application.Features.DocumentAi.DTOs;

namespace ActionTracker.Application.Features.DocumentAi.Interfaces;

/// <summary>The AI document parsing settings (WO-2026-14 MM-1).</summary>
public interface IDocumentAiConfigService
{
    /// <summary>The settings as saved (defaults when none are), with why the feature cannot be on. Never the key.</summary>
    Task<DocumentAiConfigDto> GetAsync(CancellationToken ct = default);

    /// <summary>
    /// Saves; every missing field keeps its value, a blank key keeps the saved key. Refusals:
    /// <see cref="DocumentAiConfigRefusedException"/> (422) — a new key while the server cannot
    /// protect it, or a save that leaves the feature on while it cannot be.
    /// </summary>
    Task<DocumentAiConfigDto> UpdateAsync(UpdateDocumentAiConfigDto dto, string? userId, CancellationToken ct = default);

    /// <summary>GetServerTime, then GetCapabilities with the saved key. Sends no document.</summary>
    Task<DocumentAiTestResultDto> TestAsync(string? userId, CancellationToken ct = default);

    /// <summary>On and usable — what any signed-in user may know.</summary>
    Task<bool> IsActiveAsync(CancellationToken ct = default);

    /// <summary>
    /// For an import (MM-2): the connection and the limits, or <see cref="DocumentAiUnavailableException"/>
    /// (503 with a plain sentence) while the feature is off or cannot work.
    /// </summary>
    Task<DocumentAiSettings> EnsureAvailableAsync(CancellationToken ct = default);
}

/// <summary>What an import needs. Hold it for one use only; <see cref="ToString"/> never shows the key.</summary>
public sealed record DocumentAiSettings(DocumentAiConnection Connection, int MaxWaitMinutes, int ImportsPerUserPerHour)
{
    public override string ToString() => $"DocumentAiSettings({Connection}, wait {MaxWaitMinutes} min, {ImportsPerUserPerHour}/h)";
}
