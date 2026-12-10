using System.Security.Cryptography;
using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Infrastructure.Security;
using FluentAssertions;
using Microsoft.Extensions.Configuration;

namespace ActionTracker.Tests.Unit.DocumentAi;

/// <summary>
/// WO-2026-14 MM-1, owner decision 1 (option B): the keyed <see cref="ISecretProtector"/> over the
/// server's <c>SecretProtection</c> key — its own key per purpose, a version in front of every
/// value (rotation), a missing or wrong key that never stops the start and is never repeated.
/// </summary>
public class ConfiguredKeySecretProtectorTests
{
    private const string Purpose = SecretPurposes.DocumentAiApiKey;

    internal static string NewKey() => Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    internal static IConfiguration Config(params (string Key, string? Value)[] pairs) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(pairs.Select(p => new KeyValuePair<string, string?>("SecretProtection:" + p.Key, p.Value)))
            .Build();

    private static ConfiguredKeySecretProtector With(string key, string purpose = Purpose) =>
        new(Config(("Key", key)), purpose);

    [Fact]
    public void A_value_comes_back_and_is_stored_with_its_key_version_and_without_the_plain_text()
    {
        var protector = With(NewKey());
        var stored = protector.Protect("sk-obase-secret-value");

        stored.Should().StartWith("v1:");
        stored.Should().NotContain("sk-obase-secret-value");
        protector.Unprotect(stored).Should().Be("sk-obase-secret-value");
        protector.UnavailableReason.Should().BeNull();
    }

    [Fact]
    public void The_configured_key_version_is_written_in_front()
    {
        var protector = new ConfiguredKeySecretProtector(Config(("Key", NewKey()), ("KeyVersion", "7")), Purpose);
        protector.Protect("x").Should().StartWith("v7:");
    }

    [Fact]
    public void Two_protections_of_the_same_value_differ()
    {
        var protector = With(NewKey());
        protector.Protect("same").Should().NotBe(protector.Protect("same"));
    }

    [Fact]
    public void An_empty_value_stays_empty() =>
        With(NewKey()).Protect(string.Empty).Should().BeEmpty();

    [Fact]
    public void A_value_of_one_purpose_cannot_be_read_as_another()
    {
        var key = NewKey();
        var stored = With(key, "purpose.one").Protect("secret");

        var read = () => With(key, "purpose.two").Unprotect(stored);
        read.Should().Throw<SecretUnreadableException>();
    }

    [Fact]
    public void Another_servers_key_cannot_read_the_value_and_the_reason_names_no_key()
    {
        var mine = NewKey();
        var theirs = NewKey();
        var stored = With(theirs).Protect("secret");

        var read = () => With(mine).Unprotect(stored);
        var ex = read.Should().Throw<SecretUnreadableException>().Which;
        ex.Message.Should().Contain("key version 1");
        NothingOf(ex.Message, mine, theirs);
    }

    [Fact]
    public void Rotation_reads_old_values_with_the_previous_key_and_protects_new_ones_with_the_new()
    {
        var oldKey = NewKey();
        var newKey = NewKey();
        var before = With(oldKey).Protect("secret");

        var rotated = new ConfiguredKeySecretProtector(
            Config(("Key", newKey), ("KeyVersion", "2"), ("PreviousKeys:1", oldKey)), Purpose);
        rotated.UnavailableReason.Should().BeNull();
        rotated.Unprotect(before).Should().Be("secret");
        rotated.Protect("secret").Should().StartWith("v2:");

        var withoutOld = new ConfiguredKeySecretProtector(Config(("Key", newKey), ("KeyVersion", "2")), Purpose);
        var read = () => withoutOld.Unprotect(before);
        read.Should().Throw<SecretUnreadableException>().WithMessage("*key version 1, which this server does not have*");
    }

    [Fact]
    public void The_version_in_front_is_bound_to_the_value()
    {
        // The same key under two versions: changing the prefix still fails (the version is associated data).
        var key = NewKey();
        var protector = new ConfiguredKeySecretProtector(Config(("Key", key), ("KeyVersion", "2"), ("PreviousKeys:1", key)), Purpose);
        var stored = protector.Protect("secret");

        var read = () => protector.Unprotect("v1:" + stored["v2:".Length..]);
        read.Should().Throw<SecretUnreadableException>();
    }

    [Fact]
    public void A_changed_value_is_refused()
    {
        var protector = With(NewKey());
        var stored = protector.Protect("secret");
        var bytes = Convert.FromBase64String(stored[3..]);
        bytes[^1] ^= 0x01;

        var read = () => protector.Unprotect("v1:" + Convert.ToBase64String(bytes));
        read.Should().Throw<SecretUnreadableException>();
    }

    [Theory]
    [InlineData("plain-text")]
    [InlineData("v1:")]
    [InlineData("v0:AAAA")]
    [InlineData("v1:!!!!")]
    [InlineData("v1:AAAA")]
    [InlineData("CfDJ8AAAAAAAAAAAAAAAAAAAAAA")]
    public void A_value_not_in_the_form_is_refused(string stored)
    {
        var read = () => With(NewKey()).Unprotect(stored);
        read.Should().Throw<SecretUnreadableException>();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void A_missing_key_does_not_stop_the_start_and_says_why(string? key)
    {
        var protector = new ConfiguredKeySecretProtector(Config(("Key", key)), Purpose);

        protector.UnavailableReason.Should().Be(ConfiguredKeySecretProtector.MissingKeyReason);
        var protect = () => protector.Protect("secret");
        protect.Should().Throw<SecretProtectionUnavailableException>().WithMessage(ConfiguredKeySecretProtector.MissingKeyReason);
        var unprotect = () => protector.Unprotect("v1:AAAA");
        unprotect.Should().Throw<SecretProtectionUnavailableException>();
    }

    public static IEnumerable<object[]> NotAKey()
    {
        yield return new object[] { Convert.ToBase64String(RandomNumberGenerator.GetBytes(16)) };   // 128 bits
        yield return new object[] { Convert.ToBase64String(RandomNumberGenerator.GetBytes(31)) };
        yield return new object[] { Convert.ToBase64String(RandomNumberGenerator.GetBytes(33)) };
        yield return new object[] { Convert.ToBase64String(RandomNumberGenerator.GetBytes(64)) };   // 512 bits
        yield return new object[] { "not base64 at all!" };
        yield return new object[] { new string('A', 43) };                                          // 43 chars, not a whole Base64 text
    }

    [Theory]
    [MemberData(nameof(NotAKey))]
    public void A_key_that_is_not_256_bits_does_not_stop_the_start_and_is_not_repeated(string key)
    {
        var protector = new ConfiguredKeySecretProtector(Config(("Key", key)), Purpose);

        protector.UnavailableReason.Should().Be(ConfiguredKeySecretProtector.NotAKeyReason);
        var protect = () => protector.Protect("secret");
        protect.Should().Throw<SecretProtectionUnavailableException>().Which.Message.Should().NotContain(key);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("one")]
    [InlineData("1000000")]
    public void A_key_version_that_is_not_a_whole_number_from_1_is_refused(string version)
    {
        var protector = new ConfiguredKeySecretProtector(Config(("Key", NewKey()), ("KeyVersion", version)), Purpose);
        protector.UnavailableReason.Should().Be(ConfiguredKeySecretProtector.BadVersionReason);
    }

    [Fact]
    public void A_previous_key_that_is_wrong_or_repeats_the_current_version_is_refused()
    {
        var key = NewKey();
        var wrong = new ConfiguredKeySecretProtector(Config(("Key", key), ("KeyVersion", "2"), ("PreviousKeys:1", "short")), Purpose);
        wrong.UnavailableReason.Should().Contain("PreviousKeys:1").And.NotContain(key);

        var repeated = new ConfiguredKeySecretProtector(Config(("Key", key), ("KeyVersion", "2"), ("PreviousKeys:2", NewKey())), Purpose);
        repeated.UnavailableReason.Should().Contain("repeats the current key version");

        var notAVersion = new ConfiguredKeySecretProtector(Config(("Key", key), ("PreviousKeys:old", NewKey())), Purpose);
        notAVersion.UnavailableReason.Should().Contain("not a key version");
    }

    /// <summary>No reason or message carries a key or any 8-character piece of one.</summary>
    internal static void NothingOf(string text, params string[] keys)
    {
        foreach (var key in keys)
            for (var i = 0; i + 8 <= key.Length; i++)
                text.Should().NotContain(key.Substring(i, 8));
    }
}
