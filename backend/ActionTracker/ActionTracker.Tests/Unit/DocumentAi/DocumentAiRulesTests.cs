using ActionTracker.Application.Features.DocumentAi;
using ActionTracker.Application.Features.DocumentAi.DTOs;
using ActionTracker.Application.Features.DocumentAi.Validators;
using FluentAssertions;

namespace ActionTracker.Tests.Unit.DocumentAi;

/// <summary>WO-2026-14 MM-1 — the settings' rules: the address, the key's form, the limits, when the feature can be on.</summary>
public class DocumentAiRulesTests
{
    [Theory]
    [InlineData("")]
    [InlineData("https://devbot.ku.ac.ae/OConverter")]
    [InlineData("https://devbot.ku.ac.ae/oconverter/")]
    [InlineData("  https://devbot.ku.ac.ae:8443/OConverter  ")]
    public void These_addresses_may_be_saved(string url) =>
        DocumentAiRules.BaseUrlProblem(url).Should().BeNull();

    [Theory]
    [InlineData("http://devbot.ku.ac.ae/OConverter", "https://")]
    [InlineData("ftp://devbot.ku.ac.ae/OConverter", "https://")]
    [InlineData("/OConverter", "absolute")]
    [InlineData("devbot.ku.ac.ae/OConverter", "absolute")]
    [InlineData("https://user:secret@devbot.ku.ac.ae/OConverter", "user name or password")]
    [InlineData("https://devbot.ku.ac.ae/OConverter?key=1", "query")]
    [InlineData("https://devbot.ku.ac.ae/OConverter#x", "fragment")]
    public void These_addresses_are_refused(string url, string reason) =>
        DocumentAiRules.BaseUrlProblem(url).Should().Contain(reason);

    [Fact]
    public void An_address_longer_than_500_characters_is_refused()
    {
        var url = "https://devbot.ku.ac.ae/" + new string('a', 477);
        url.Length.Should().Be(501);
        DocumentAiRules.BaseUrlProblem(url).Should().Contain("500");
        DocumentAiRules.BaseUrlProblem(url[..500]).Should().BeNull();
    }

    [Fact]
    public void The_address_is_kept_without_spaces_or_trailing_slashes() =>
        DocumentAiRules.NormalizeBaseUrl(" https://h/OConverter// ").Should().Be("https://h/OConverter");

    [Theory]
    [InlineData("sk-obase-0123456789abcdef")]
    [InlineData("A!#$%&'()*+,-./:;<=>?@[]^_`{|}~")]
    public void These_keys_have_an_acceptable_form(string key) =>
        DocumentAiRules.ApiKeyProblem(key).Should().BeNull();

    [Theory]
    [InlineData("has space")]
    [InlineData("tab\tkey")]
    [InlineData("line\nbreak")]
    [InlineData(" leading")]
    [InlineData("non-ascii-é")]
    [InlineData("del\u007f")]
    public void These_keys_are_refused_without_repeating_them(string key)
    {
        var problem = DocumentAiRules.ApiKeyProblem(key);
        problem.Should().NotBeNull();
        problem.Should().NotContain(key.Trim());
    }

    [Fact]
    public void A_key_longer_than_500_characters_is_refused()
    {
        DocumentAiRules.ApiKeyProblem(new string('k', 501)).Should().Contain("500");
        DocumentAiRules.ApiKeyProblem(new string('k', 500)).Should().BeNull();
    }

    [Theory]
    [InlineData(4, false)]
    [InlineData(5, true)]
    [InlineData(30, true)]
    [InlineData(120, true)]
    [InlineData(121, false)]
    public void The_longest_wait_is_5_to_120_minutes(int minutes, bool ok) =>
        (DocumentAiRules.MaxWaitMinutesProblem(minutes) is null).Should().Be(ok);

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    [InlineData(100, true)]
    [InlineData(101, false)]
    public void Imports_per_user_per_hour_are_1_to_100(int imports, bool ok) =>
        (DocumentAiRules.ImportsPerHourProblem(imports) is null).Should().Be(ok);

    [Fact]
    public void The_problems_come_in_the_order_they_are_fixed()
    {
        DocumentAiRules.Problems("", false, "no protection key", null)
            .Should().Equal("no protection key", DocumentAiRules.NoAddressProblem, DocumentAiRules.NoKeyProblem);
        DocumentAiRules.Problems("https://h", true, null, "version 3 missing.")
            .Should().ContainSingle().Which.Should().Contain("cannot be read on this server: version 3 missing.");
        DocumentAiRules.Problems("https://h", true, null, null).Should().BeEmpty();
    }

    [Fact]
    public void The_feature_is_active_only_when_on_and_nothing_is_in_the_way()
    {
        DocumentAiRules.IsActive(true, Array.Empty<string>()).Should().BeTrue();
        DocumentAiRules.IsActive(false, Array.Empty<string>()).Should().BeFalse();
        DocumentAiRules.IsActive(true, new[] { DocumentAiRules.NoKeyProblem }).Should().BeFalse();
    }

    [Fact]
    public void The_validator_answers_each_rule_and_never_repeats_the_key()
    {
        var validator = new UpdateDocumentAiConfigValidator();
        validator.Validate(new UpdateDocumentAiConfigDto()).IsValid.Should().BeTrue("every field may be missing");
        validator.Validate(new UpdateDocumentAiConfigDto { ApiKey = "   " }).IsValid.Should().BeTrue("a blank key keeps the saved one");

        var result = validator.Validate(new UpdateDocumentAiConfigDto
        {
            BaseUrl = "http://h/OConverter",
            ApiKey = "bad key MARKER-1234",
            MaxWaitMinutes = 1,
            ImportsPerUserPerHour = 0,
        });
        result.Errors.Select(e => e.PropertyName).Should().BeEquivalentTo(
            nameof(UpdateDocumentAiConfigDto.BaseUrl), nameof(UpdateDocumentAiConfigDto.ApiKey),
            nameof(UpdateDocumentAiConfigDto.MaxWaitMinutes), nameof(UpdateDocumentAiConfigDto.ImportsPerUserPerHour));
        foreach (var e in result.Errors)
        {
            e.ErrorMessage.Should().NotContain("MARKER-1234");
            (e.AttemptedValue?.ToString() ?? string.Empty).Should().NotContain("MARKER-1234");
        }
    }
}
