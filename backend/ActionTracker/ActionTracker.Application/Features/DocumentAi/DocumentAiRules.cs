namespace ActionTracker.Application.Features.DocumentAi;

/// <summary>
/// The rules of the AI document parsing settings (WO-2026-14 MM-1): the address, the key's form,
/// the two limits, and when the feature may be — and is — on. Pure; used by the validator and by
/// <c>DocumentAiConfigService</c>.
/// </summary>
public static class DocumentAiRules
{
    public const int BaseUrlMaxLength = 500;
    public const int ApiKeyMaxLength = 500;
    public const int MaxWaitMinutesMin = 5;
    public const int MaxWaitMinutesMax = 120;
    public const int ImportsPerHourMin = 1;
    public const int ImportsPerHourMax = 100;

    /// <summary>The value of <c>X-OBase-App</c> on every call.</summary>
    public const string AppHeaderValue = "KUmmandCenter";

    /// <summary>The <c>X-OBase-Ref</c> of the administrator's connection test.</summary>
    public const string ConnectionTestReference = "connection-test";

    public const string NoAddressProblem = "The document service's address is not set.";
    public const string NoKeyProblem = "No API key is saved.";

    /// <summary>Trimmed, without trailing slashes; null → "".</summary>
    public static string NormalizeBaseUrl(string? url) => (url ?? string.Empty).Trim().TrimEnd('/');

    /// <summary>Null when <paramref name="url"/> (normalised) may be saved. "" is allowed: the address is not set.</summary>
    public static string? BaseUrlProblem(string? url)
    {
        var value = NormalizeBaseUrl(url);
        if (value.Length == 0) return null;
        if (value.Length > BaseUrlMaxLength)
            return $"The address may be at most {BaseUrlMaxLength} characters.";
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) || string.IsNullOrEmpty(uri.Host))
            return "The address must be an absolute address, such as https://server/OConverter.";
        if (uri.Scheme != Uri.UriSchemeHttps)
            return "The address must start with https://.";
        if (!string.IsNullOrEmpty(uri.UserInfo))
            return "The address must not hold a user name or password.";
        if (!string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment))
            return "The address must not hold a query (?…) or a fragment (#…).";
        return null;
    }

    /// <summary>Null when a new key has an acceptable form: 1–500 visible ASCII characters, no spaces. Never repeats the key.</summary>
    public static string? ApiKeyProblem(string key)
    {
        if (key.Length > ApiKeyMaxLength)
            return $"The API key may be at most {ApiKeyMaxLength} characters.";
        foreach (var c in key)
            if (c <= ' ' || c >= '\u007f')
                return "The API key may hold only visible ASCII characters, without spaces.";
        return null;
    }

    public static string? MaxWaitMinutesProblem(int minutes) =>
        minutes is < MaxWaitMinutesMin or > MaxWaitMinutesMax
            ? $"The longest wait must be from {MaxWaitMinutesMin} to {MaxWaitMinutesMax} minutes."
            : null;

    public static string? ImportsPerHourProblem(int imports) =>
        imports is < ImportsPerHourMin or > ImportsPerHourMax
            ? $"Imports per user per hour must be from {ImportsPerHourMin} to {ImportsPerHourMax}."
            : null;

    /// <summary>
    /// Why the settings cannot be on, in the order an administrator fixes them; empty = they can.
    /// <paramref name="protectorProblem"/> = the protector's <c>UnavailableReason</c>;
    /// <paramref name="keyReadProblem"/> = why the saved key cannot be read on this server.
    /// </summary>
    public static IReadOnlyList<string> Problems(string? baseUrl, bool hasApiKey, string? protectorProblem, string? keyReadProblem)
    {
        var problems = new List<string>();
        if (protectorProblem is not null) problems.Add(protectorProblem);
        if (NormalizeBaseUrl(baseUrl).Length == 0) problems.Add(NoAddressProblem);
        if (!hasApiKey) problems.Add(NoKeyProblem);
        else if (keyReadProblem is not null && protectorProblem is null)
            problems.Add($"The saved API key cannot be read on this server: {keyReadProblem} Enter the API key again.");
        return problems;
    }

    /// <summary>What users get: switched on and nothing in the way.</summary>
    public static bool IsActive(bool isEnabled, IReadOnlyList<string> problems) => isEnabled && problems.Count == 0;
}
