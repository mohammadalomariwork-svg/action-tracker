namespace ActionTracker.Application.Common.Interfaces;

/// <summary>
/// The purposes of the keyed <see cref="ISecretProtector"/> (WO-2026-14 MM-1, owner decision 1:
/// option B). Each purpose gets a key of its own, derived from the server's
/// <c>SecretProtection:Key</c>, so a value protected for one purpose can never be read as another.
/// Resolve with <c>[FromKeyedServices(SecretPurposes.X)] ISecretProtector</c>.
/// </summary>
public static class SecretPurposes
{
    /// <summary>The ConverterAPI key of AI document parsing (<c>DocumentAiConfigs.EncryptedApiKey</c>).</summary>
    public const string DocumentAiApiKey = "ActionTracker.DocumentAiConfig.ApiKey.v1";
}

/// <summary>
/// The protector cannot work on this server (no key, or not a 256-bit key). The message is
/// <see cref="ISecretProtector.UnavailableReason"/> — never a key.
/// </summary>
public sealed class SecretProtectionUnavailableException : InvalidOperationException
{
    public SecretProtectionUnavailableException(string reason) : base(reason) { }
}

/// <summary>
/// A stored value cannot be read with this server's key: protected with a key version this server
/// does not have, changed, or not a protected value at all. The message says which — never a key.
/// </summary>
public sealed class SecretUnreadableException : InvalidOperationException
{
    public SecretUnreadableException(string reason) : base(reason) { }
}
