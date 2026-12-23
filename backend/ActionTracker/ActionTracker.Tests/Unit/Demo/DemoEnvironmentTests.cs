using ActionTracker.API.Extensions;
using ActionTracker.Application.Common;
using ActionTracker.Infrastructure.Data;
using FluentAssertions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Xunit;

namespace ActionTracker.Tests.Unit.Demo;

/// <summary>
/// DEMO-1: the Demo environment's guards. It reads only the demo settings file, refuses ActionsCenter and any
/// database not named KUmmandDemo…, any server but LocalDB (or one the file lists), a mail server, Azure AD and
/// the HR source; its e-mail sender records and sends nothing.
/// </summary>
public class DemoEnvironmentTests : IDisposable
{
    private const string Fit = @"Data Source=(localdb)\MSSQLLocalDB;Initial Catalog=KUmmandDemo;Integrated Security=True";
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "demo-env-tests-" + Guid.NewGuid().ToString("N"));

    public DemoEnvironmentTests() => Directory.CreateDirectory(_folder);

    public void Dispose()
    {
        try { Directory.Delete(_folder, recursive: true); } catch (IOException) { }
    }

    private static IConfiguration Config(params (string Key, string? Value)[] values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value)))
            .Build();

    // ── Problems ──────────────────────────────────────────────────────────────

    [Fact]
    public void A_fit_configuration_has_no_problem()
    {
        DemoEnvironment.Problems(Config(("ConnectionStrings:DefaultConnection", Fit), ("Smtp:Host", ""))).Should().BeEmpty();
    }

    [Theory]
    [InlineData(@"Server=PRDSQL16BADBE;Database=ActionsCenter;Integrated Security=True", "ActionsCenter")]
    [InlineData(@"Data Source=(localdb)\MSSQLLocalDB;Initial Catalog=actionscenter", "ActionsCenter")]
    [InlineData(@"Data Source=(localdb)\MSSQLLocalDB;Initial Catalog=KUmmandDemoActionsCenter", "ActionsCenter")]
    [InlineData(@"Data Source=(localdb)\MSSQLLocalDB;Initial Catalog=ActionTrackerDb", "must start with")]
    [InlineData(@"Data Source=PRDSQL16BADBE;Initial Catalog=KUmmandDemo;Integrated Security=True", "LocalDB")]
    [InlineData(@"Data Source=(localdb)\MSSQLLocalDB;Initial Catalog=KUmmandDemo;AttachDbFilename=C:\x\y.mdf", "attach")]
    [InlineData("", "not set")]
    public void The_connection_is_refused(string connection, string reason)
    {
        var problems = DemoEnvironment.Problems(Config(("ConnectionStrings:DefaultConnection", connection)));
        problems.Should().ContainSingle().Which.Should().ContainEquivalentOf(reason);
    }

    [Fact]
    public void A_server_the_settings_list_is_accepted_and_only_that_one()
    {
        var listed = Config(
            ("ConnectionStrings:DefaultConnection", "Data Source=DEMO-SQL;Initial Catalog=KUmmandDemo2;Integrated Security=True"),
            ("Demo:AllowedServers:0", "demo-sql"));
        DemoEnvironment.Problems(listed).Should().BeEmpty();

        var other = Config(
            ("ConnectionStrings:DefaultConnection", "Data Source=OTHER-SQL;Initial Catalog=KUmmandDemo2;Integrated Security=True"),
            ("Demo:AllowedServers:0", "demo-sql"));
        DemoEnvironment.Problems(other).Should().ContainSingle();
    }

    [Theory]
    [InlineData("Smtp:Host", "smtp.example.invalid", "e-mail")]
    [InlineData("AzureAd:TenantId", "tenant", "AzureAd")]
    [InlineData("AzureAd:ClientId", "client", "AzureAd")]
    [InlineData("DataSync:EmployeeInfo:SourceConnectionString", "Server=x;Database=y", "HR")]
    public void A_mail_server_Azure_AD_or_the_HR_source_is_refused(string key, string value, string reason)
    {
        var problems = DemoEnvironment.Problems(Config(("ConnectionStrings:DefaultConnection", Fit), (key, value)));
        problems.Should().ContainSingle().Which.Should().Contain(reason);
    }

    [Theory]
    [InlineData("KUmmandDemo", true)]
    [InlineData("kummanddemo-rehearsal", true)]
    [InlineData("ActionsCenter", false)]
    [InlineData("KUmmandDemo_ActionsCenter", false)]
    [InlineData("Demo", false)]
    [InlineData(null, false)]
    public void Only_KUmmandDemo_names_are_demo_databases(string? name, bool demo) =>
        DemoEnvironment.IsDemoDatabaseName(name).Should().Be(demo);

    // ── The settings file takes the place of the others ─────────────────────

    [Fact]
    public void Only_the_demo_settings_file_is_read_while_variables_still_override_it()
    {
        var normal = Write("appsettings.json", """{ "ConnectionStrings": { "DefaultConnection": "Server=PRDSQL16BADBE;Database=ActionsCenter" }, "OnlyNormal": "x" }""");
        var development = Write("appsettings.Development.json", """{ "Smtp": { "Host": "smtp.example.invalid" } }""");
        var demo = Write("appsettings.Demo.json", $$"""{ "ConnectionStrings": { "DefaultConnection": "{{Fit.Replace(@"\", @"\\")}}" }, "Shared": "file" }""");

        var builder = new ConfigurationBuilder()
            .AddJsonFile(normal)
            .AddInMemoryCollection([new("Shared", "variable")])
            .AddJsonFile(development);
        DemoEnvironment.UseOnlySettingsFile(builder, demo);
        var configuration = builder.Build();

        configuration["OnlyNormal"].Should().BeNull();
        configuration["Smtp:Host"].Should().BeNull();
        configuration.GetConnectionString("DefaultConnection").Should().Be(Fit);
        configuration["Shared"].Should().Be("variable");
    }

    [Fact]
    public void The_Demo_environment_refuses_to_start_on_ActionsCenter()
    {
        var file = Write("appsettings.Demo.json", """{ "ConnectionStrings": { "DefaultConnection": "Server=PRDSQL16BADBE;Database=ActionsCenter" } }""");
        var builder = DemoBuilder(file);

        var start = () => DemoEnvironment.ApplyConfiguration(builder);

        start.Should().Throw<DemoEnvironmentException>().WithMessage("*ActionsCenter*never connects*");
    }

    [Fact]
    public void The_Demo_environment_needs_its_settings_file()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Demo", ContentRootPath = _folder });
        ((Action)(() => DemoEnvironment.ApplyConfiguration(builder)))
            .Should().Throw<DemoEnvironmentException>().WithMessage("*KUMMAND_DEMO_SETTINGS*");

        var missing = DemoBuilder(Path.Combine(_folder, "absent.json"));
        ((Action)(() => DemoEnvironment.ApplyConfiguration(missing)))
            .Should().Throw<DemoEnvironmentException>().WithMessage("*does not exist*");
    }

    [Fact]
    public void A_fit_demo_settings_file_starts_and_replaces_the_normal_settings()
    {
        Write("appsettings.json", """{ "Smtp": { "Host": "smtp.example.invalid" }, "OnlyNormal": "x" }""");
        var file = Write("appsettings.Demo.json", $$"""{ "ConnectionStrings": { "DefaultConnection": "{{Fit.Replace(@"\", @"\\")}}" } }""");
        var builder = DemoBuilder(file);

        DemoEnvironment.ApplyConfiguration(builder);

        builder.Configuration["OnlyNormal"].Should().BeNull();
        builder.Configuration["Smtp:Host"].Should().BeNull();
        builder.Configuration.GetConnectionString("DefaultConnection").Should().Be(Fit);
    }

    [Fact]
    public void Outside_the_Demo_environment_nothing_changes()
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Development", ContentRootPath = _folder });
        var before = builder.Configuration.Sources.ToList();

        DemoEnvironment.ApplyConfiguration(builder);

        builder.Configuration.Sources.Should().Equal(before);
    }

    // ── Services ──────────────────────────────────────────────────────────────

    [Fact]
    public void In_Demo_the_e_mail_sender_is_the_one_that_sends_nothing_and_Azure_AD_signs_nobody_in()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddScoped<IEmailSender>(_ => Mock.Of<IEmailSender>());

        DemoEnvironment.AddDemoServices(services, HostNamed("Demo"));

        services.Where(d => d.ServiceType == typeof(IEmailSender)).Should().ContainSingle()
            .Which.ImplementationType.Should().Be(typeof(DemoEmailSender));
        using var provider = services.BuildServiceProvider();
        var scheme = provider.GetRequiredService<IAuthenticationSchemeProvider>().GetSchemeAsync(DemoEnvironment.AzureAdScheme).Result;
        scheme!.HandlerType.Should().Be(typeof(DemoNoAzureAdHandler));
    }

    [Fact]
    public void Outside_Demo_the_services_stay_as_they_are()
    {
        var services = new ServiceCollection();
        services.AddScoped<IEmailSender>(_ => Mock.Of<IEmailSender>());

        DemoEnvironment.AddDemoServices(services, HostNamed("Production"));

        services.Should().ContainSingle().Which.ImplementationFactory.Should().NotBeNull();
    }

    [Fact]
    public async Task The_demo_e_mail_sender_records_the_e_mail_as_not_sent()
    {
        await using var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>()
            .UseInMemoryDatabase("demo-email-" + Guid.NewGuid()).Options);
        var sender = new DemoEmailSender(db, NullLogger<DemoEmailSender>.Instance);

        await sender.SendEmailAsync("Project.StatusUpdateRequested", new() { ["ProjectName"] = "x" },
            ["demo.pm1@demo.invalid", "demo.pm2@demo.invalid"], "Project", Guid.Empty, "user-1");

        var log = await db.EmailLogs.SingleAsync();
        log.Status.Should().Be(DemoEmailSender.NotSentStatus).And.Be("Not sent (demo)");
        log.ToEmail.Should().Be("demo.pm1@demo.invalid, demo.pm2@demo.invalid");
        log.TemplateKey.Should().Be("Project.StatusUpdateRequested");
        log.SentByUserId.Should().Be("user-1");
    }

    // ── Helpers ───────────────────────────────────────────────────────────────

    private string Write(string name, string json)
    {
        var path = Path.Combine(_folder, name);
        File.WriteAllText(path, json);
        return path;
    }

    private WebApplicationBuilder DemoBuilder(string settingsPath)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Demo", ContentRootPath = _folder });
        builder.Configuration.AddInMemoryCollection([new(DemoEnvironment.SettingsVariable, settingsPath)]);
        return builder;
    }

    private static IHostEnvironment HostNamed(string name) =>
        Mock.Of<IHostEnvironment>(e => e.EnvironmentName == name);
}
