namespace ActionTracker.Application.Common.Interfaces;

/// <summary>
/// Symmetric encryption helper for secrets at rest (e.g. SMTP password).
/// Implementations should be keyed to a stable purpose so values stay
/// decryptable across app restarts.
/// </summary>
/// <remarks>
/// Two implementations (WO-2026-14 MM-1): the default one over ASP.NET Core Data Protection
/// (the mail password — that key ring belongs to one machine), and one keyed per purpose over
/// the server's <c>SecretProtection</c> key, the same on every server
/// (<see cref="SecretPurposes"/>; resolve it as a keyed service with the purpose as the key).
/// </remarks>
public interface ISecretProtector
{
    string Protect(string plaintext);
    string Unprotect(string ciphertext);

    /// <summary>
    /// Null when the protector can protect and unprotect; otherwise why not, in words an
    /// administrator can act on. Never carries a key or any part of one.
    /// </summary>
    string? UnavailableReason => null;
}
