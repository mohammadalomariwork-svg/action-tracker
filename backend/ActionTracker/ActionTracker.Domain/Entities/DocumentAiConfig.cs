namespace ActionTracker.Domain.Entities;

/// <summary>
/// AI document parsing settings — the connection to the ConverterAPI (WO-2026-14 MM-1). One row
/// only: its id is <see cref="SingletonId"/> (a check constraint holds every other id out).
/// <see cref="EncryptedApiKey"/> is protected by the keyed <c>ISecretProtector</c> of purpose
/// <c>SecretPurposes.DocumentAiApiKey</c> and is never returned, logged or put in an address.
/// </summary>
public class DocumentAiConfig
{
    /// <summary>The only id this table accepts.</summary>
    public static readonly Guid SingletonId = new("6d0c7a10-0000-4000-8000-000000000001");

    public Guid Id { get; set; } = SingletonId;

    /// <summary>The ConverterAPI's address, absolute <c>https://</c>, without a trailing slash; "" = not set.</summary>
    public string BaseUrl { get; set; } = string.Empty;

    /// <summary>"v&lt;key version&gt;:…" — null or "" = no key saved.</summary>
    public string? EncryptedApiKey { get; set; }

    public bool IsEnabled { get; set; }

    /// <summary>Minutes an extraction may take before it is called failed (5–120, default 30; MM-2).</summary>
    public int MaxWaitMinutes { get; set; } = 30;

    /// <summary>Imports one user may start in a rolling hour (1–100, default 10; MM-2).</summary>
    public int ImportsPerUserPerHour { get; set; } = 10;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string? CreatedBy { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public string? UpdatedBy { get; set; }
}
