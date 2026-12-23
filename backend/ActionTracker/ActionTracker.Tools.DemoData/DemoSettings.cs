using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using ActionTracker.API.Extensions;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace ActionTracker.Tools.DemoData;

/// <summary>
/// The demo settings file (outside the repository) and what is derived from it. Every command
/// loads it first; nothing opens a connection before <see cref="Load"/> has passed
/// <see cref="DemoEnvironment.Problems"/> — the same checks the API makes in the Demo environment.
/// </summary>
public sealed class DemoSettings
{
    public const string ManifestFileName = "demo-manifest.json";
    public const string DefaultDatabaseName = "KUmmandDemo";
    public const int ApiPort = 5390;
    public const int WebPort = 4390;

    private DemoSettings(string path, string connectionString)
    {
        FilePath = path;
        ConnectionString = connectionString;
        var parsed = new SqlConnectionStringBuilder(connectionString);
        DatabaseName = parsed.InitialCatalog;
        DataSource = parsed.DataSource;
    }

    public string FilePath { get; }
    public string ConnectionString { get; }
    public string DatabaseName { get; }
    public string DataSource { get; }
    public string Folder => Path.GetDirectoryName(FilePath)!;
    public string ManifestPath => Path.Combine(Folder, ManifestFileName);

    /// <summary>The master database of the same server — used only to create and drop the demo database.</summary>
    public string MasterConnectionString => new SqlConnectionStringBuilder(ConnectionString) { InitialCatalog = "master" }.ConnectionString;

    public static string DefaultPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "KUmmandDemo", "appsettings.Demo.json");

    /// <summary>Reads and checks the settings file. Throws <see cref="DemoRefusedException"/> when it is unfit.</summary>
    public static DemoSettings Load(string path)
    {
        path = Path.GetFullPath(path);
        RefuseInsideRepository(path);
        if (!File.Exists(path))
            throw new DemoRefusedException($"The demo settings file {path} does not exist. Run the create command first.");

        var configuration = new ConfigurationBuilder()
            .AddJsonFile(path, optional: false, reloadOnChange: false)
            .Build();

        var problems = DemoEnvironment.Problems(configuration);
        if (problems.Count > 0)
            throw new DemoRefusedException("The demo settings are refused. " + string.Join(" ", problems));

        return new DemoSettings(path, configuration.GetConnectionString("DefaultConnection")!);
    }

    /// <summary>
    /// Writes a new settings file for a LocalDB demo database, with a signing key of its own.
    /// Holds no password and nothing of the normal settings.
    /// </summary>
    public static void WriteDefault(string path, string databaseName)
    {
        path = Path.GetFullPath(path);
        RefuseInsideRepository(path);
        if (!DemoEnvironment.IsDemoDatabaseName(databaseName))
            throw new DemoRefusedException($"The database's name must start with \"{DemoEnvironment.DatabasePrefix}\".");
        if (File.Exists(path))
            throw new DemoRefusedException($"{path} exists already; it is kept as it is.");

        var key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(48));
        var connection = new SqlConnectionStringBuilder
        {
            DataSource = @"(localdb)\MSSQLLocalDB",
            InitialCatalog = databaseName,
            IntegratedSecurity = true,
            TrustServerCertificate = true,
        }.ConnectionString;

        var settings = new JsonObject
        {
            ["_comment"] = "DEMO-1: settings of the Demo environment (ASPNETCORE_ENVIRONMENT=Demo). Keep this file outside the repository. It holds no password.",
            ["ConnectionStrings"] = new JsonObject { ["DefaultConnection"] = connection },
            ["Database"] = new JsonObject { ["MigrateOnStartup"] = true },
            ["Jwt"] = new JsonObject
            {
                ["Key"] = key, ["Issuer"] = "KUmmandDemo", ["Audience"] = "KUmmandDemo",
                ["ExpiryMinutes"] = 600, ["RefreshTokenExpiryDays"] = 1,
            },
            ["JwtSettings"] = new JsonObject
            {
                ["SecretKey"] = key, ["Issuer"] = "KUmmandDemo", ["Audience"] = "KUmmandDemo",
                ["AccessTokenExpiryMinutes"] = 600, ["RefreshTokenExpiryDays"] = 1,
            },
            ["AllowedHosts"] = "*",
            ["AllowedOrigins"] = new JsonArray($"http://localhost:{WebPort}"),
            ["App"] = new JsonObject { ["FrontendBaseUrl"] = $"http://localhost:{WebPort}" },
            ["Smtp"] = new JsonObject { ["Host"] = "" },
            ["AzureAd"] = new JsonObject { ["TenantId"] = "", ["ClientId"] = "" },
            ["DataSync"] = new JsonObject { ["EmployeeInfo"] = new JsonObject { ["SourceConnectionString"] = "" } },
            // In the demo database every actual end date is a real one (no A-1 backfill), so all are judged.
            ["Dashboards"] = new JsonObject { ["StaffPerformance"] = new JsonObject { ["ActualDatesReliableFrom"] = "2025-01-01" } },
            ["Demo"] = new JsonObject { ["AllowedServers"] = new JsonArray() },
            ["Serilog"] = new JsonObject
            {
                ["MinimumLevel"] = new JsonObject
                {
                    ["Default"] = "Information",
                    ["Override"] = new JsonObject
                    {
                        ["Microsoft"] = "Warning", ["System"] = "Warning", ["Hangfire"] = "Warning",
                        ["Microsoft.EntityFrameworkCore"] = "Warning",
                    },
                },
                ["WriteTo"] = new JsonArray(new JsonObject { ["Name"] = "Console" }),
            },
        };

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, settings.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
    }

    /// <summary>The settings file (and so the manifest next to it) must never be inside a git working tree.</summary>
    private static void RefuseInsideRepository(string path)
    {
        for (var dir = new DirectoryInfo(Path.GetDirectoryName(path)!); dir is not null; dir = dir.Parent)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, ".git")) || File.Exists(Path.Combine(dir.FullName, ".git")))
                throw new DemoRefusedException(
                    $"{path} is inside the git repository at {dir.FullName}. Keep the demo settings and manifest outside it.");
        }
    }
}

/// <summary>A command refused before it changed anything.</summary>
public sealed class DemoRefusedException(string message) : Exception(message);
