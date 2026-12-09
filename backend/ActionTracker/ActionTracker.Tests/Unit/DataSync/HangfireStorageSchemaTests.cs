using System.Text.RegularExpressions;
using ActionTracker.Infrastructure.DataSync;
using FluentAssertions;
using Microsoft.Extensions.Configuration;

namespace ActionTracker.Tests.Unit.DataSync;

/// <summary>
/// KUmmand Center's Hangfire storage lives in its own schema (2026-12-09): config <c>Hangfire:SchemaName</c>,
/// default <c>HangFireKUmmand</c>, never the <c>HangFire</c> schema shared with KU.AlumniAwards.
/// </summary>
public class HangfireStorageSchemaTests
{
    private static IConfiguration Config(string? schemaName) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(schemaName is null
                ? new Dictionary<string, string?>()
                : new Dictionary<string, string?> { [HangfireStorageSchema.ConfigKey] = schemaName })
            .Build();

    [Fact]
    public void The_key_and_the_default_are_the_agreed_ones()
    {
        HangfireStorageSchema.ConfigKey.Should().Be("Hangfire:SchemaName");
        HangfireStorageSchema.DefaultName.Should().Be("HangFireKUmmand");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Missing_or_blank_is_our_own_schema_never_the_shared_one(string? configured)
    {
        HangfireStorageSchema.Resolve(Config(configured)).Should().Be("HangFireKUmmand");
    }

    [Theory]
    [InlineData("HangFireKUmmand", "HangFireKUmmand")]
    [InlineData("  KUmmand_Jobs ", "KUmmand_Jobs")]
    [InlineData("_jobs2", "_jobs2")]
    public void A_usable_name_is_taken_as_configured(string configured, string expected)
    {
        HangfireStorageSchema.Resolve(Config(configured)).Should().Be(expected);
    }

    [Fact]
    public void A_name_of_128_characters_is_accepted_and_129_refused()
    {
        var ok = "a" + new string('b', 127);
        HangfireStorageSchema.Resolve(Config(ok)).Should().Be(ok);

        var act = () => HangfireStorageSchema.Resolve(Config(ok + "c"));
        act.Should().Throw<InvalidOperationException>().WithMessage("*Hangfire:SchemaName*not a usable schema name*");
    }

    [Theory]
    [InlineData("HangFire")]
    [InlineData("hangfire")]
    [InlineData("HANGFIRE")]
    [InlineData(" HangFire ")]
    public void The_schema_shared_with_AlumniAwards_is_refused_in_any_case(string configured)
    {
        var act = () => HangfireStorageSchema.Resolve(Config(configured));
        act.Should().Throw<InvalidOperationException>()
            .WithMessage("*must not be \"HangFire\"*shared with KU.AlumniAwards*HangFireKUmmand*");
    }

    [Theory]
    [InlineData("Hang Fire")]
    [InlineData("1jobs")]
    [InlineData("dbo.HangFire")]
    [InlineData("[HangFire]")]
    [InlineData("HangFire]; DROP SCHEMA x; --")]
    [InlineData("Jobs-KU")]
    [InlineData("jo\nbs")]
    [InlineData("Jöbs")]
    public void An_unusable_name_is_refused(string configured)
    {
        var act = () => HangfireStorageSchema.Resolve(Config(configured));
        act.Should().Throw<InvalidOperationException>().WithMessage("*Hangfire:SchemaName*not a usable schema name*");
    }

    [Fact]
    public void The_storage_options_take_the_schema_from_config_and_keep_every_other_setting()
    {
        var options = HangfireStorageSchema.CreateStorageOptions(Config("HangFireKUmmand"));

        options.SchemaName.Should().Be("HangFireKUmmand");
        options.PrepareSchemaIfNecessary.Should().BeTrue("the first start creates the schema and its tables");
        options.QueuePollInterval.Should().Be(TimeSpan.FromSeconds(15));
        options.SlidingInvisibilityTimeout.Should().Be(TimeSpan.FromMinutes(5));
        options.UseRecommendedIsolationLevel.Should().BeTrue();
        options.DisableGlobalLocks.Should().BeTrue();

        HangfireStorageSchema.CreateStorageOptions(Config(null)).SchemaName.Should().Be("HangFireKUmmand");
    }

    [Fact]
    public void The_API_registers_Hangfire_with_these_options_and_no_code_names_the_shared_schema()
    {
        var root = BackendRoot();
        var registration = File.ReadAllText(Path.Combine(root,
            "ActionTracker.API", "Extensions", "DataSyncServiceCollectionExtensions.cs"));
        Regex.IsMatch(registration,
                @"\.UseSqlServerStorage\(\s*connectionString\s*,\s*HangfireStorageSchema\.CreateStorageOptions\(\s*configuration\s*\)\s*\)")
            .Should().BeTrue("the storage options, schema included, come from HangfireStorageSchema");

        // No other source file sets a schema name or spells the shared schema.
        var offenders = new[] { "ActionTracker.API", "ActionTracker.Infrastructure", "ActionTracker.Application", "ActionTracker.Domain" }
            .SelectMany(p => Directory.EnumerateFiles(Path.Combine(root, p), "*.cs", SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                     && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}")
                     && !f.Contains($"{Path.DirectorySeparatorChar}Migrations{Path.DirectorySeparatorChar}")
                     && !f.EndsWith("HangfireStorageSchema.cs", StringComparison.Ordinal))
            .Where(f =>
            {
                var text = File.ReadAllText(f);
                return Regex.IsMatch(text, "\"HangFire\"", RegexOptions.IgnoreCase)
                    || Regex.IsMatch(text, @"\bSchemaName\s*=");
            })
            .Select(f => Path.GetRelativePath(root, f))
            .ToList();
        offenders.Should().BeEmpty();
    }

    private static string BackendRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "ActionTracker.sln"))) return dir.FullName;
        throw new InvalidOperationException("ActionTracker.sln not found above the test output.");
    }
}
