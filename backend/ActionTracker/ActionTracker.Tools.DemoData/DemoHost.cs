using System.Net;
using System.Net.Http.Headers;
using System.Reflection;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using ActionTracker.API.Converters;
using ActionTracker.API.Extensions;
using ActionTracker.Application.Common;
using ActionTracker.Application.Features.Notifications;
using ActionTracker.Domain.Entities;
using ActionTracker.Infrastructure.Helpers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace ActionTracker.Tools.DemoData;

/// <summary>
/// The API, hosted in the loader's own process in the Demo environment — the same
/// <c>Program</c>, settings checks, migrations, seeders, routes, policies and services as
/// <c>dotnet run</c> in that environment. Only two things differ: e-mail and in-app
/// notifications are counted and dropped (<see cref="Suppressed"/>), so loading sends nothing
/// and leaves no notification behind.
/// </summary>
public sealed class DemoApiFactory : WebApplicationFactory<Program>
{
    public DemoApiFactory(DemoSettings settings)
    {
        // Read by DemoEnvironment.ApplyConfiguration inside Program — the only settings file used.
        Environment.SetEnvironmentVariable(DemoEnvironment.SettingsVariable, settings.FilePath);
        // The API's own log lines stay quiet while loading; refusals reach the loader as answers.
        Environment.SetEnvironmentVariable("Serilog__MinimumLevel__Default", "Warning");
        Environment.SetEnvironmentVariable("Serilog__MinimumLevel__Override__Microsoft.EntityFrameworkCore", "Error");
        // The API's content root (WebApplicationFactory reads ASPNETCORE_TEST_CONTENTROOT_<assembly>). Its
        // appsettings files there are never read: DemoEnvironment keeps only the demo settings file.
        Environment.SetEnvironmentVariable("ASPNETCORE_TEST_CONTENTROOT_ACTIONTRACKER_API", ApiContentRoot());
    }

    private static string ApiContentRoot()
    {
        var built = typeof(DemoApiFactory).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == "ApiContentRoot")?.Value;
        return built is not null && Directory.Exists(built) ? built : AppContext.BaseDirectory;
    }

    public SuppressedCounter Suppressed { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(DemoEnvironment.EnvironmentName);
        builder.ConfigureTestServices(services =>
        {
            foreach (var d in services.Where(d => d.ServiceType == typeof(IEmailSender)).ToList())
                services.Remove(d);
            services.AddSingleton<IEmailSender>(new SuppressedEmailSender(Suppressed));

            foreach (var d in services.Where(d => d.ServiceType == typeof(INotificationService)).ToList())
                services.Remove(d);
            services.AddSingleton(SuppressingProxy<INotificationService>.Create(Suppressed));
        });
    }
}

/// <summary>What the load would have sent: counted, never sent.</summary>
public sealed class SuppressedCounter
{
    private int _emails;
    private int _notifications;
    public int Emails => _emails;
    public int Notifications => _notifications;
    public void Email() => Interlocked.Increment(ref _emails);
    public void Notification() => Interlocked.Increment(ref _notifications);
}

internal sealed class SuppressedEmailSender(SuppressedCounter counter) : IEmailSender
{
    public Task SendEmailAsync(string templateKey, Dictionary<string, string> placeholders, List<string> recipientEmails,
        string? relatedEntityType = null, Guid? relatedEntityId = null, string? triggeredByUserId = null)
    {
        counter.Email();
        return Task.CompletedTask;
    }
}

/// <summary>Answers every call of an interface with nothing (a finished task, a default value) and counts it.</summary>
public class SuppressingProxy<T> : DispatchProxy where T : class
{
    private SuppressedCounter _counter = null!;

    public static T Create(SuppressedCounter counter)
    {
        var proxy = Create<T, SuppressingProxy<T>>();
        ((SuppressingProxy<T>)(object)proxy)._counter = counter;
        return proxy;
    }

    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
        _counter.Notification();
        var type = targetMethod!.ReturnType;
        if (type == typeof(Task)) return Task.CompletedTask;
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Task<>))
        {
            var result = type.GetGenericArguments()[0];
            var value = result.IsValueType ? Activator.CreateInstance(result) : null;
            return typeof(Task).GetMethod(nameof(Task.FromResult))!.MakeGenericMethod(result).Invoke(null, [value]);
        }
        return type == typeof(void) ? null : type.IsValueType ? Activator.CreateInstance(type) : null;
    }
}

/// <summary>A demo account as the story uses it.</summary>
public sealed class DemoUser(string key, string fullName, string email, string role)
{
    public string Key { get; } = key;
    public string FullName { get; } = fullName;
    public string Email { get; } = email;
    public string Role { get; } = role;
    public string Id { get; set; } = string.Empty;
    public override string ToString() => FullName;
}

/// <summary>A refused or failed API call of the load, with what the API answered.</summary>
public sealed class DemoStepException(string message) : Exception(message);

/// <summary>
/// The story's way into the API: HTTP calls through the hosted pipeline, each as one demo
/// account (a token signed by the API's own <see cref="JwtTokenHelper"/>), bodies written with
/// the API's JSON settings. Answers are unwrapped from <c>ApiResponse&lt;T&gt;.data</c>.
/// </summary>
public sealed class DemoApi
{
    private readonly DemoApiFactory _factory;
    private readonly HttpClient _http;
    private readonly Dictionary<string, string> _tokens = new();

    public static readonly JsonSerializerOptions Json = CreateJsonOptions();

    public DemoApi(DemoApiFactory factory)
    {
        _factory = factory;
        _http = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        _http.Timeout = TimeSpan.FromMinutes(5);
    }

    public int Calls { get; private set; }

    private static JsonSerializerOptions CreateJsonOptions()
    {
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            PropertyNameCaseInsensitive = true,
        };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
        options.Converters.Add(new UtcDateTimeJsonConverter());
        options.Converters.Add(new UtcNullableDateTimeJsonConverter());
        return options;
    }

    /// <summary>Forgets the tokens (after role changes, so the next call carries the new roles).</summary>
    public void ForgetTokens() => _tokens.Clear();

    private async Task<string> TokenAsync(DemoUser user)
    {
        if (_tokens.TryGetValue(user.Id, out var token)) return token;
        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var account = await users.FindByIdAsync(user.Id) ?? throw new DemoStepException($"{user} does not exist.");
        var roles = await users.GetRolesAsync(account);
        token = scope.ServiceProvider.GetRequiredService<JwtTokenHelper>().GenerateAccessToken(account, roles);
        _tokens[user.Id] = token;
        return token;
    }

    public Task<JsonNode?> GetAsync(DemoUser user, string url) => SendAsync(user, HttpMethod.Get, url, null);
    public Task<JsonNode?> PostAsync(DemoUser user, string url, object? body = null) => SendAsync(user, HttpMethod.Post, url, body);
    public Task<JsonNode?> PutAsync(DemoUser user, string url, object? body = null) => SendAsync(user, HttpMethod.Put, url, body);
    public Task<JsonNode?> PatchAsync(DemoUser user, string url, object? body = null) => SendAsync(user, HttpMethod.Patch, url, body);
    public Task<JsonNode?> DeleteAsync(DemoUser user, string url) => SendAsync(user, HttpMethod.Delete, url, null);

    public async Task<JsonNode?> SendAsync(DemoUser user, HttpMethod method, string url, object? body)
    {
        using var request = new HttpRequestMessage(method, url);
        if (body is not null)
            request.Content = new StringContent(JsonSerializer.Serialize(body, body.GetType(), Json), Encoding.UTF8, "application/json");
        return await SendRawAsync(user, request);
    }

    /// <summary>A multipart form of text parts only (the Outlook add-in's convert routes).</summary>
    public async Task<JsonNode?> PostFormAsync(DemoUser user, string url, IReadOnlyDictionary<string, string> fields)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, url);
        var form = new MultipartFormDataContent();
        foreach (var (name, value) in fields)
            form.Add(new StringContent(value, Encoding.UTF8), name);
        request.Content = form;
        return await SendRawAsync(user, request);
    }

    private async Task<JsonNode?> SendRawAsync(DemoUser user, HttpRequestMessage request)
    {
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", await TokenAsync(user));
        Calls++;
        using var response = await _http.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode)
            throw new DemoStepException(
                $"{request.Method} {request.RequestUri} as {user} → {(int)response.StatusCode} {response.StatusCode}: {Cut(text)}");
        if (response.StatusCode == HttpStatusCode.NoContent || string.IsNullOrWhiteSpace(text))
            return null;
        var node = JsonNode.Parse(text);
        return node is JsonObject o && o.ContainsKey("success") && o.ContainsKey("data") ? o["data"] : node;
    }

    private static string Cut(string text) => text.Length > 1200 ? text[..1200] + "…" : text;

    /// <summary>Runs <paramref name="work"/> in a service scope that acts as <paramref name="user"/> (read-only use).</summary>
    public async Task<T> AsUserAsync<T>(DemoUser user, Func<IServiceProvider, Task<T>> work)
    {
        using var scope = _factory.Services.CreateScope();
        var accessor = scope.ServiceProvider.GetRequiredService<IHttpContextAccessor>();
        var previous = accessor.HttpContext;
        accessor.HttpContext = new DefaultHttpContext
        {
            RequestServices = scope.ServiceProvider,
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, user.Id), new Claim(ClaimTypes.Email, user.Email)], "Demo")),
        };
        try { return await work(scope.ServiceProvider); }
        finally { accessor.HttpContext = previous; }
    }
}

public static class JsonNodeExtensions
{
    public static Guid Id(this JsonNode? node, string name = "id") =>
        Guid.Parse(node?[name]?.GetValue<string>() ?? throw new DemoStepException($"The answer has no {name}: {node?.ToJsonString()}"));

    public static string Str(this JsonNode? node, string name) => node?[name]?.ToString() ?? string.Empty;
}
