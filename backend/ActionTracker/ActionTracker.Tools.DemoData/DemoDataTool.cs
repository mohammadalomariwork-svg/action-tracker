using System.Diagnostics;
using System.Text;
using ActionTracker.API.Extensions;
using Microsoft.Extensions.DependencyInjection;

namespace ActionTracker.Tools.DemoData;

/// <summary>
/// DEMO-1: the demo database's loader. Commands:
/// <list type="bullet">
/// <item><c>create</c> — writes the demo settings file when missing, creates the database, migrates and seeds it.</item>
/// <item><c>load [--replace]</c> — fills it with the story (a new, empty database each time with --replace).</item>
/// <item><c>check</c> — the widget check, as the demo VP (and the Admin's Overview).</item>
/// <item><c>drop</c> — removes the database and the manifest.</item>
/// </list>
/// Every command takes <c>--settings &lt;file&gt;</c> (default <see cref="DemoSettings.DefaultPath"/>). The database
/// must be named KUmmandDemo… and the connection must stay on LocalDB (or a server listed in the settings); the
/// name ActionsCenter is refused wherever it appears, and no connection to it is ever opened.
/// </summary>
public static class DemoDataTool
{
    public static async Task<int> Main(string[] args)
    {
        Console.OutputEncoding = Encoding.UTF8;
        if (args.Length == 0 || args[0] is "-h" or "--help" or "help")
        {
            Usage();
            return args.Length == 0 ? 1 : 0;
        }

        var command = args[0].ToLowerInvariant();
        var settingsPath = Option(args, "--settings") ?? DemoSettings.DefaultPath;
        var replace = args.Contains("--replace");
        try
        {
            switch (command)
            {
                case "create": await CreateAsync(settingsPath, Option(args, "--database") ?? DemoSettings.DefaultDatabaseName, replace); break;
                case "load": await LoadAsync(settingsPath, replace); break;
                case "check": return await CheckAsync(settingsPath, Option(args, "--dump")) ? 0 : 2;
                case "drop": await DropAsync(settingsPath); break;
                default: Usage(); return 1;
            }
            return 0;
        }
        catch (DemoRefusedException e)
        {
            Console.Error.WriteLine("Refused: " + e.Message);
            return 3;
        }
        catch (DemoEnvironmentException e)
        {
            Console.Error.WriteLine("Refused: " + e.Message);
            return 3;
        }
        catch (DemoStepException e)
        {
            Console.Error.WriteLine("A load step was refused by the API: " + e.Message);
            return 4;
        }
    }

    private static void Usage() => Console.WriteLine("""
        KUmmand Center demo data (DEMO-1)

          create [--settings <file>] [--database <KUmmandDemo…>] [--replace]
          load   [--settings <file>] [--replace]
          check  [--settings <file>] [--dump <folder>]   (--dump writes each dashboard's answer as JSON)
          drop   [--settings <file>]

        The settings file defaults to %USERPROFILE%\KUmmandDemo\appsettings.Demo.json; the manifest is written
        beside it. Passwords: KUMMAND_DEMO_VP_PASSWORD / KUMMAND_DEMO_ADMIN_PASSWORD, else generated and shown once.
        """);

    private static string? Option(string[] args, string name)
    {
        var i = Array.IndexOf(args, name);
        return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    }

    private static async Task CreateAsync(string settingsPath, string databaseName, bool replace)
    {
        if (!File.Exists(Path.GetFullPath(settingsPath)))
        {
            DemoSettings.WriteDefault(settingsPath, databaseName);
            Console.WriteLine($"Wrote the demo settings file {Path.GetFullPath(settingsPath)} (git-ignored location, outside the repository).");
        }
        var settings = DemoSettings.Load(settingsPath);
        if (await DemoDatabase.ExistsAsync(settings))
        {
            if (!replace) throw new DemoRefusedException($"{settings.DatabaseName} already exists. Use --replace to start again.");
            await DemoDatabase.DropAsync(settings);
            if (File.Exists(settings.ManifestPath)) File.Delete(settings.ManifestPath);
        }
        await DemoDatabase.CreateAsync(settings);
        await DemoDatabase.CreateOutsideTablesAsync(settings);
        Console.WriteLine($"Created {settings.DatabaseName} on {settings.DataSource}; migrating and seeding it …");
        await using (var factory = new DemoApiFactory(settings))
        {
            _ = factory.Services;   // starts the host: migrations to the end, the normal seeders, the Demo switches
        }
        Console.WriteLine($"{settings.DatabaseName} is migrated and seeded.");
    }

    private static async Task LoadAsync(string settingsPath, bool replace)
    {
        var watch = Stopwatch.StartNew();   // the whole load, the new database included
        var settings = DemoSettings.Load(settingsPath);
        var exists = await DemoDatabase.ExistsAsync(settings);
        if (exists && File.Exists(settings.ManifestPath) && !replace)
            throw new DemoRefusedException(
                $"{settings.DatabaseName} already holds demo data (manifest {settings.ManifestPath}). Use load --replace.");
        if (exists && (replace || File.Exists(settings.ManifestPath)))
        {
            await DemoDatabase.DropAsync(settings);
            exists = false;
        }
        if (File.Exists(settings.ManifestPath)) File.Delete(settings.ManifestPath);
        if (!exists)
        {
            await DemoDatabase.CreateAsync(settings);
            await DemoDatabase.CreateOutsideTablesAsync(settings);
        }

        await using var factory = new DemoApiFactory(settings);
        _ = factory.Services;
        var api = new DemoApi(factory);
        var clock = await DemoLoader.ClockAsync(factory);
        Console.WriteLine($"Loading {settings.DatabaseName} on {settings.DataSource} — load day {DemoClock.S(clock.Today)}");
        var loader = new DemoLoader(factory, api, clock, Console.WriteLine);
        var started = DateTime.UtcNow;
        await loader.LoadAsync(settings);
        await loader.BackdateAsync(settings, started);
        await loader.SnapshotsAsync();

        var manifest = await loader.ManifestAsync(settings);
        manifest.Save(settings.ManifestPath);

        Console.WriteLine();
        Console.WriteLine($"Done in {watch.Elapsed.TotalMinutes:0.0} min: {api.Calls} API calls. " +
                          $"Suppressed while loading: {factory.Suppressed.Emails} e-mails, {factory.Suppressed.Notifications} notifications (none sent).");
        if (loader.KpiRaceRetries > 0)
            Console.WriteLine($"Objective / KPI creates answered with the pre-existing background race (saved, found again): {loader.KpiRaceRetries}");
        foreach (var (name, count) in manifest.Counts) Console.WriteLine($"  {name,-28} {count,6}");
        Console.WriteLine($"Manifest: {settings.ManifestPath}");
        Console.WriteLine();
        Console.WriteLine("Sign-in (local accounts) — shown once, stored nowhere:");
        Console.WriteLine($"  {loader.Vp.FullName,-22} {loader.Vp.Email,-30} {loader.VpPassword}");
        Console.WriteLine($"  {loader.Admin.FullName,-22} {loader.Admin.Email,-30} {loader.AdminPassword}");
    }

    private static async Task<bool> CheckAsync(string settingsPath, string? dumpFolder)
    {
        var settings = DemoSettings.Load(settingsPath);
        var manifest = DemoManifest.Load(settings.ManifestPath);
        if (!await DemoDatabase.ExistsAsync(settings))
            throw new DemoRefusedException($"{settings.DatabaseName} does not exist.");
        await using var factory = new DemoApiFactory(settings);
        _ = factory.Services;
        var api = new DemoApi(factory);
        var rows = await DemoCheck.RunAsync(api, manifest, dumpFolder);

        Console.WriteLine($"Widget check of {settings.DatabaseName} (loaded {DemoClock.S(manifest.LoadDay)}), as the demo VP (the Admin where named):");
        foreach (var group in rows.GroupBy(r => r.Dashboard))
        {
            Console.WriteLine($"  {group.Key}");
            foreach (var row in group)
                Console.WriteLine($"    {(row.IsEmpty ? "!!" : "  ")} {row.Widget,-34} {row.Result,-8} {row.Detail}");
        }
        var empty = rows.Where(r => r.IsEmpty).ToList();
        Console.WriteLine();
        Console.WriteLine(empty.Count == 0
            ? $"All {rows.Count} widgets and screens show figures."
            : $"{rows.Count - empty.Count} of {rows.Count} widgets and screens show figures; {empty.Count} empty, failed or not drawn (marked !!).");
        return empty.Count == 0;
    }

    private static async Task DropAsync(string settingsPath)
    {
        var settings = DemoSettings.Load(settingsPath);
        await DemoDatabase.DropAsync(settings);
        if (File.Exists(settings.ManifestPath)) File.Delete(settings.ManifestPath);
        Console.WriteLine($"Dropped {settings.DatabaseName} and removed the manifest. The settings file stays: {settings.FilePath}");
    }
}
