using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using ActionTracker.Application.Common.Interfaces;
using Microsoft.Extensions.Configuration;

namespace ActionTracker.Infrastructure.Security;

/// <summary>
/// <see cref="ISecretProtector"/> over one key the administrator of each server sets in
/// configuration — the same value on every server that uses the database (WO-2026-14 MM-1, owner
/// decision 1, option B). The Data Protection key ring belongs to one machine: a value saved on
/// one server cannot be read on another (the mail password shows it), so a secret every server
/// must read is protected here instead.
/// <para>
/// <b>Configuration</b> (section <c>SecretProtection</c>, e.g. environment variables
/// <c>SecretProtection__Key</c>): <c>Key</c> — 32 random bytes in Base64; <c>KeyVersion</c> — a whole
/// number from 1 (default 1) written in front of every value protected with <c>Key</c>;
/// <c>PreviousKeys:&lt;version&gt;</c> — older keys kept only while values protected with them are
/// re-saved (rotation). A missing or wrong key never stops the API: <see cref="UnavailableReason"/>
/// says why, and <see cref="Protect"/> / <see cref="Unprotect"/> refuse.
/// </para>
/// <para>
/// <b>Format</b>: <c>v&lt;version&gt;:</c> + Base64(nonce 12 | tag 16 | ciphertext), AES-256-GCM.
/// Each purpose encrypts with its own key, derived from the configured one with HKDF-SHA256 (the
/// purpose is the HKDF info), and the version and purpose are the associated data — a value
/// protected for one purpose or version cannot be read as another.
/// </para>
/// The keys are never logged, never put in an exception, and never kept as text.
/// </summary>
public sealed class ConfiguredKeySecretProtector : ISecretProtector
{
    public const string Section = "SecretProtection";

    public const string MissingKeyReason =
        "The server has no secret-protection key. Set SecretProtection:Key (a 256-bit key in Base64, " +
        "the same on every server) and restart the API.";
    public const string NotAKeyReason =
        "The server's secret-protection key (SecretProtection:Key) is not a 256-bit key in Base64.";
    public const string BadVersionReason =
        "SecretProtection:KeyVersion must be a whole number from 1 to 999999.";

    private const int KeyBytes = 32;
    private const int NonceBytes = 12;
    private const int TagBytes = 16;
    private const string HkdfLabel = "KUmmandCenter.SecretProtection|";

    private static readonly Regex StoredForm = new(@"^v([1-9][0-9]{0,5}):([A-Za-z0-9+/]+={0,2})$", RegexOptions.CultureInvariant);

    private readonly string _purpose;
    private readonly int _currentVersion;
    private readonly Dictionary<int, byte[]> _keys = new();

    public string? UnavailableReason { get; }

    public ConfiguredKeySecretProtector(IConfiguration configuration, string purpose)
    {
        if (string.IsNullOrWhiteSpace(purpose))
            throw new ArgumentException("A purpose is required.", nameof(purpose));
        _purpose = purpose;

        var section = configuration.GetSection(Section);
        UnavailableReason = Load(section, out _currentVersion);
        if (UnavailableReason is not null)
            _keys.Clear();
    }

    private string? Load(IConfigurationSection section, out int currentVersion)
    {
        currentVersion = 1;
        var versionText = section["KeyVersion"];
        if (!string.IsNullOrWhiteSpace(versionText)
            && (!int.TryParse(versionText.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out currentVersion)
                || currentVersion < 1 || currentVersion > 999_999))
            return BadVersionReason;

        var keyText = section["Key"];
        if (string.IsNullOrWhiteSpace(keyText))
            return MissingKeyReason;
        if (!TryDerive(keyText, out var current))
            return NotAKeyReason;
        _keys[currentVersion] = current;

        foreach (var previous in section.GetSection("PreviousKeys").GetChildren())
        {
            if (!int.TryParse(previous.Key, NumberStyles.None, CultureInfo.InvariantCulture, out var version)
                || version < 1 || version > 999_999)
                return "SecretProtection:PreviousKeys has an entry that is not a key version (a whole number from 1 to 999999).";
            if (version == currentVersion)
                return $"SecretProtection:PreviousKeys:{version} repeats the current key version; give the new key a new KeyVersion.";
            if (string.IsNullOrWhiteSpace(previous.Value) || !TryDerive(previous.Value, out var older))
                return $"SecretProtection:PreviousKeys:{version} is not a 256-bit key in Base64.";
            _keys[version] = older;
        }
        return null;
    }

    /// <summary>Decodes a configured key and derives this purpose's key from it; the decoded bytes are wiped.</summary>
    private bool TryDerive(string keyText, out byte[] derived)
    {
        derived = Array.Empty<byte>();
        var buffer = new byte[keyText.Length];
        try
        {
            if (!Convert.TryFromBase64String(keyText.Trim(), buffer, out var written) || written != KeyBytes)
                return false;
            derived = new byte[KeyBytes];
            HKDF.DeriveKey(HashAlgorithmName.SHA256, buffer.AsSpan(0, KeyBytes), derived,
                ReadOnlySpan<byte>.Empty, Encoding.UTF8.GetBytes(HkdfLabel + _purpose));
            return true;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(buffer);
        }
    }

    private byte[] AssociatedData(int version) =>
        Encoding.UTF8.GetBytes($"v{version.ToString(CultureInfo.InvariantCulture)}|{_purpose}");

    public string Protect(string plaintext)
    {
        if (UnavailableReason is not null)
            throw new SecretProtectionUnavailableException(UnavailableReason);
        if (string.IsNullOrEmpty(plaintext)) return string.Empty;

        var key = _keys[_currentVersion];
        var clear = Encoding.UTF8.GetBytes(plaintext);
        var payload = new byte[NonceBytes + TagBytes + clear.Length];
        var nonce = payload.AsSpan(0, NonceBytes);
        var tag = payload.AsSpan(NonceBytes, TagBytes);
        var cipher = payload.AsSpan(NonceBytes + TagBytes);
        try
        {
            RandomNumberGenerator.Fill(nonce);
            using var aes = new AesGcm(key, TagBytes);
            aes.Encrypt(nonce, clear, cipher, tag, AssociatedData(_currentVersion));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(clear);
        }
        return $"v{_currentVersion.ToString(CultureInfo.InvariantCulture)}:{Convert.ToBase64String(payload)}";
    }

    public string Unprotect(string ciphertext)
    {
        if (string.IsNullOrEmpty(ciphertext)) return string.Empty;
        if (UnavailableReason is not null)
            throw new SecretProtectionUnavailableException(UnavailableReason);

        var match = StoredForm.Match(ciphertext);
        if (!match.Success)
            throw new SecretUnreadableException("The saved value is not in the expected form (\"v<key version>:…\").");

        var version = int.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
        if (!_keys.TryGetValue(version, out var key))
            throw new SecretUnreadableException(
                $"The saved value was protected with key version {version}, which this server does not have.");

        byte[] payload;
        try { payload = Convert.FromBase64String(match.Groups[2].Value); }
        catch (FormatException) { throw new SecretUnreadableException("The saved value is not in the expected form (\"v<key version>:…\")."); }
        if (payload.Length < NonceBytes + TagBytes)
            throw new SecretUnreadableException("The saved value is not in the expected form (\"v<key version>:…\").");

        var clear = new byte[payload.Length - NonceBytes - TagBytes];
        try
        {
            using var aes = new AesGcm(key, TagBytes);
            aes.Decrypt(payload.AsSpan(0, NonceBytes), payload.AsSpan(NonceBytes + TagBytes),
                payload.AsSpan(NonceBytes, TagBytes), clear, AssociatedData(version));
            return Encoding.UTF8.GetString(clear);
        }
        catch (CryptographicException)
        {
            throw new SecretUnreadableException(
                $"The saved value cannot be read with this server's key version {version}: the key differs from the one that protected it, or the value was changed.");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(clear);
        }
    }
}
