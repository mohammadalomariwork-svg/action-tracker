using System.Text.Encodings.Web;
using ActionTracker.Application.Common;
using ActionTracker.Application.Features.DataSync;
using ActionTracker.Application.Features.DataSync.DTOs;
using ActionTracker.Domain.Entities;
using ActionTracker.Infrastructure.Data;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration.Json;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;

namespace ActionTracker.API.Extensions;

/// <summary>
/// DEMO-1: the Demo environment (<c>ASPNETCORE_ENVIRONMENT=Demo</c>), which runs the API
/// against a demo database only. In it:
/// <list type="bullet">
///   <item>every JSON settings file of the API folder (appsettings.json, appsettings.Demo.json,
///         user secrets) is left out — the one settings file named by the
///         <c>KUMMAND_DEMO_SETTINGS</c> variable takes their place (environment variables and the
///         command line still come after it);</item>
///   <item>the API refuses to start unless the database's name starts with <c>KUmmandDemo</c>,
///         the connection string does not name ActionsCenter, the server is LocalDB (or listed
///         in <c>Demo:AllowedServers</c>), and no mail server, Azure AD tenant or HR source is
///         configured (<see cref="Problems"/>);</item>
///   <item>no e-mail is ever sent: <see cref="DemoEmailSender"/> records each one in EmailLogs
///         as "Not sent (demo)" and opens no connection, whatever the Mail Server page holds;</item>
///   <item>the bootstrap administrator is not seeded (it names a real person), every Data Sync
///         job and AI document parsing are switched off at every start, and Hangfire keeps its
///         schema in the demo database (it uses the same connection string).</item>
/// </list>
/// Nothing here runs in any other environment.
/// </summary>
public static class DemoEnvironment
{
    public const string EnvironmentName   = "Demo";
    public const string SettingsVariable  = "KUMMAND_DEMO_SETTINGS";
    public const string DatabasePrefix    = "KUmmandDemo";
    public const string RefusedDatabase   = "ActionsCenter";
    public const string AllowedServersKey = "Demo:AllowedServers";
    public const string Title             = "DEMO — KUmmand Center API";

    public static bool IsDemo(IHostEnvironment environment) =>
        environment.IsEnvironment(EnvironmentName);

    /// <summary>
    /// Replaces the settings files with the demo settings file and refuses to go on when
    /// <see cref="Problems"/> finds anything. Call it right after <c>CreateBuilder</c>,
    /// before anything reads the configuration. Does nothing outside the Demo environment.
    /// </summary>
    public static void ApplyConfiguration(WebApplicationBuilder builder)
    {
        if (!IsDemo(builder.Environment))
            return;

        var path = builder.Configuration[SettingsVariable];
        if (string.IsNullOrWhiteSpace(path))
            throw new DemoEnvironmentException(
                $"The Demo environment needs the {SettingsVariable} variable: the full path of the demo settings file.");

        path = Path.GetFullPath(path);
        if (!File.Exists(path))
            throw new DemoEnvironmentException($"The demo settings file {path} does not exist.");

        UseOnlySettingsFile(builder.Configuration, path);

        var problems = Problems(builder.Configuration);
        if (problems.Count > 0)
            throw new DemoEnvironmentException(
                "The Demo environment refused to start. " + string.Join(" ", problems));

        TrySetConsoleTitle(Title);
    }

    /// <summary>
    /// Removes every file settings source (JSON files and user secrets) and puts the demo
    /// settings file where the first of them was, so environment variables and the command
    /// line still override it.
    /// </summary>
    public static void UseOnlySettingsFile(IConfigurationBuilder configuration, string fullPath)
    {
        var sources = configuration.Sources;
        var insertAt = -1;
        for (var i = sources.Count - 1; i >= 0; i--)
        {
            if (sources[i] is not FileConfigurationSource)
                continue;
            sources.RemoveAt(i);
            insertAt = i;
        }

        var file = new JsonConfigurationSource
        {
            Path           = Path.GetFileName(fullPath),
            FileProvider   = new PhysicalFileProvider(Path.GetDirectoryName(fullPath)!),
            Optional       = false,
            ReloadOnChange = false,
        };

        if (insertAt < 0)
            sources.Insert(0, file);
        else
            sources.Insert(insertAt, file);
    }

    /// <summary>
    /// What makes a configuration unfit for the Demo environment — one sentence each; empty
    /// when it is fit. Shared with the demo data loader, which checks its own connection the
    /// same way before it opens one.
    /// </summary>
    public static IReadOnlyList<string> Problems(IConfiguration configuration)
    {
        var problems = new List<string>();

        problems.AddRange(ConnectionProblems(
            configuration.GetConnectionString("DefaultConnection"),
            configuration.GetSection(AllowedServersKey).Get<string[]>() ?? []));

        if (!string.IsNullOrWhiteSpace(configuration["Smtp:Host"]))
            problems.Add("Smtp:Host must be empty: the demo sends no e-mail.");
        if (!string.IsNullOrWhiteSpace(configuration["AzureAd:TenantId"])
            || !string.IsNullOrWhiteSpace(configuration["AzureAd:ClientId"]))
            problems.Add("AzureAd:TenantId and AzureAd:ClientId must be empty: the demo signs in demo accounts only.");
        if (!string.IsNullOrWhiteSpace(configuration["DataSync:EmployeeInfo:SourceConnectionString"]))
            problems.Add("DataSync:EmployeeInfo:SourceConnectionString must be empty: the demo reads no HR data.");

        return problems;
    }

    /// <summary>The connection string's own problems (see <see cref="Problems"/>).</summary>
    public static IReadOnlyList<string> ConnectionProblems(string? connectionString, IReadOnlyCollection<string> allowedServers)
    {
        if (string.IsNullOrWhiteSpace(connectionString))
            return ["ConnectionStrings:DefaultConnection is not set."];

        if (connectionString.Contains(RefusedDatabase, StringComparison.OrdinalIgnoreCase))
            return [$"The connection string names {RefusedDatabase}; the demo never connects to it."];

        SqlConnectionStringBuilder parsed;
        try
        {
            parsed = new SqlConnectionStringBuilder(connectionString);
        }
        catch (ArgumentException)
        {
            return ["ConnectionStrings:DefaultConnection is not a valid SQL Server connection string."];
        }

        var problems = new List<string>();
        if (!IsDemoDatabaseName(parsed.InitialCatalog))
            problems.Add($"The database's name must start with \"{DatabasePrefix}\" (it is \"{parsed.InitialCatalog}\").");
        if (!string.IsNullOrWhiteSpace(parsed.AttachDBFilename))
            problems.Add("The connection string must not attach a database file.");
        if (!IsAllowedServer(parsed.DataSource, allowedServers))
            problems.Add($"The demo database must be on LocalDB, or on a server listed in {AllowedServersKey} (\"{parsed.DataSource}\" is not).");

        return problems;
    }

    public static bool IsDemoDatabaseName(string? name) =>
        !string.IsNullOrWhiteSpace(name)
        && name.StartsWith(DatabasePrefix, StringComparison.OrdinalIgnoreCase)
        && !name.Contains(RefusedDatabase, StringComparison.OrdinalIgnoreCase);

    private static bool IsAllowedServer(string? dataSource, IReadOnlyCollection<string> allowedServers)
    {
        if (string.IsNullOrWhiteSpace(dataSource))
            return false;
        var server = dataSource.Trim();
        if (server.StartsWith("np:", StringComparison.OrdinalIgnoreCase))
            server = server[3..];
        return server.StartsWith(@"(localdb)\", StringComparison.OrdinalIgnoreCase)
            || allowedServers.Any(a => string.Equals(a?.Trim(), server, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Registers what only the Demo environment uses. Call after <c>AddEmailServices</c>.</summary>
    public static void AddDemoServices(IServiceCollection services, IHostEnvironment environment)
    {
        if (!IsDemo(environment))
            return;

        foreach (var descriptor in services.Where(d => d.ServiceType == typeof(IEmailSender)).ToList())
            services.Remove(descriptor);
        services.AddScoped<IEmailSender, DemoEmailSender>();

        // Azure AD is never configured in Demo (Problems refuses it), so Program registers no "AzureAD"
        // scheme — yet 27 controllers name it ([Authorize(AuthenticationSchemes = "LocalBearer,AzureAD")]),
        // and ASP.NET Core answers every request to them with an error when a named scheme is missing.
        // Demo registers one that signs nobody in: those routes then accept the local sign-in only.
        services.AddAuthentication().AddScheme<AuthenticationSchemeOptions, DemoNoAzureAdHandler>(AzureAdScheme, _ => { });
    }

    /// <summary>The scheme name the controllers use for Azure AD.</summary>
    public const string AzureAdScheme = "AzureAD";

    /// <summary>
    /// Runs after the seeders on every start of the Demo environment: switches off every
    /// Data Sync job (through the service, so Hangfire's schedule is removed too) and AI
    /// document parsing, and logs the banner.
    /// </summary>
    public static async Task AfterStartupSeedersAsync(IServiceProvider services, IConfiguration configuration, ILogger logger)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        var dataSync = scope.ServiceProvider.GetRequiredService<IDataSyncService>();
        foreach (var job in await db.DataSyncJobs.AsNoTracking().Where(j => j.IsEnabled).ToListAsync())
        {
            await dataSync.UpdateJobAsync(job.Id, new UpdateDataSyncJobDto
            {
                CronExpression = job.CronExpression,
                TimeZoneId     = job.TimeZoneId,
                IsEnabled      = false,
            }, userId: null);
            logger.LogWarning("Demo environment: Data Sync job {JobKey} switched off.", job.JobKey);
        }

        var documentAi = await db.DocumentAiConfigs.FirstOrDefaultAsync();
        if (documentAi is { IsEnabled: true })
        {
            documentAi.IsEnabled = false;
            documentAi.UpdatedAt = DateTime.UtcNow;
            await db.SaveChangesAsync();
            logger.LogWarning("Demo environment: AI document parsing switched off.");
        }

        var parsed = new SqlConnectionStringBuilder(configuration.GetConnectionString("DefaultConnection"));
        logger.LogWarning(
            "DEMO ENVIRONMENT — database {Database} on {Server}. No e-mail is sent; Data Sync jobs and AI document parsing are off.",
            parsed.InitialCatalog, parsed.DataSource);
    }

    private static void TrySetConsoleTitle(string title)
    {
        try
        {
            if (OperatingSystem.IsWindows() && !Console.IsOutputRedirected)
                Console.Title = title;
        }
        catch (IOException)
        {
            // No console window (IIS, a test host): the log banner says it instead.
        }
    }
}

/// <summary>Thrown when the Demo environment refuses to start.</summary>
public sealed class DemoEnvironmentException(string message) : Exception(message);

/// <summary>
/// DEMO-1: the Demo environment's e-mail sender. It sends nothing and opens no connection;
/// each e-mail is recorded in EmailLogs with the status <see cref="NotSentStatus"/>, so a
/// notifying button can be shown to have sent nothing.
/// </summary>
public sealed class DemoEmailSender(AppDbContext db, ILogger<DemoEmailSender> logger) : IEmailSender
{
    public const string NotSentStatus = "Not sent (demo)";
    public const string NotSentReason = "The Demo environment sends no e-mail.";

    public async Task SendEmailAsync(
        string templateKey,
        Dictionary<string, string> placeholders,
        List<string> recipientEmails,
        string? relatedEntityType = null,
        Guid? relatedEntityId = null,
        string? triggeredByUserId = null)
    {
        db.EmailLogs.Add(new EmailLog
        {
            Id                = Guid.NewGuid(),
            TemplateKey       = templateKey,
            ToEmail           = string.Join(", ", recipientEmails),
            Subject           = templateKey,
            SentAt            = DateTime.UtcNow,
            Status            = NotSentStatus,
            ErrorMessage      = NotSentReason,
            RelatedEntityType = relatedEntityType,
            RelatedEntityId   = relatedEntityId,
            SentByUserId      = triggeredByUserId,
        });
        await db.SaveChangesAsync();

        logger.LogInformation("Demo environment: e-mail {TemplateKey} to {Count} recipient(s) not sent.",
            templateKey, recipientEmails.Count);
    }
}

/// <summary>
/// Demo only: stands in for the Azure AD scheme, which the Demo environment never configures. Authenticates
/// nobody (no result), so a route that names it accepts the local sign-in alone.
/// </summary>
public sealed class DemoNoAzureAdHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options, ILoggerFactory logger, UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync() => Task.FromResult(AuthenticateResult.NoResult());
}
