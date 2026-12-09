using System.Text.RegularExpressions;
using Hangfire.SqlServer;
using Microsoft.Extensions.Configuration;

namespace ActionTracker.Infrastructure.DataSync;

/// <summary>
/// The SQL Server schema that holds KUmmand Center's Hangfire storage — config <c>Hangfire:SchemaName</c>,
/// <c>HangFireKUmmand</c> when the key is missing or blank.
/// Until 2026-12-09 the API used the schema <c>HangFire</c>, which KU.AlumniAwards uses in the same
/// database. Hangfire's recurring and delayed-job schedulers work over the whole storage whatever the
/// queue, so a server of one application handled jobs of the other (our server failed their job 952 —
/// <c>Docs/Hangfire-Separation-Note.md</c>). The shared name is therefore refused at start-up.
/// </summary>
public static class HangfireStorageSchema
{
    public const string ConfigKey   = "Hangfire:SchemaName";
    public const string DefaultName = "HangFireKUmmand";

    /// <summary>The schema shared with KU.AlumniAwards — never ours again.</summary>
    public const string SharedName = "HangFire";

    // Hangfire puts the name into its install script and queries as [name]; keep it a plain identifier.
    private static readonly Regex Identifier =
        new(@"^[A-Za-z_][A-Za-z0-9_]{0,127}\z", RegexOptions.CultureInvariant);

    /// <summary>The configured schema name, or <see cref="DefaultName"/>; throws for an unusable or the shared name.</summary>
    public static string Resolve(IConfiguration configuration)
    {
        var configured = configuration[ConfigKey]?.Trim();
        if (string.IsNullOrEmpty(configured))
            return DefaultName;

        if (!Identifier.IsMatch(configured))
            throw new InvalidOperationException(
                $"{ConfigKey} \"{configured}\" is not a usable schema name: letters, digits and underscores only, " +
                "starting with a letter or an underscore, at most 128 characters.");

        // SQL Server compares schema names by the database collation (case-insensitive in ActionsCenter).
        if (string.Equals(configured, SharedName, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException(
                $"{ConfigKey} must not be \"{SharedName}\": that schema is shared with KU.AlumniAwards " +
                $"(Docs/Hangfire-Separation-Note.md). Use \"{DefaultName}\".");

        return configured;
    }

    /// <summary>The storage options of the API's Hangfire server; only the schema name comes from config.</summary>
    public static SqlServerStorageOptions CreateStorageOptions(IConfiguration configuration) => new()
    {
        SchemaName                   = Resolve(configuration),
        PrepareSchemaIfNecessary     = true,
        QueuePollInterval            = TimeSpan.FromSeconds(15),
        SlidingInvisibilityTimeout   = TimeSpan.FromMinutes(5),
        UseRecommendedIsolationLevel = true,
        DisableGlobalLocks           = true,
    };
}
