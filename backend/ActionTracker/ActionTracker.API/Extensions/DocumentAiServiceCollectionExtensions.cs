using System.Net;
using ActionTracker.Application.Common.Interfaces;
using ActionTracker.Application.Features.DocumentAi.Interfaces;
using ActionTracker.Application.Features.DocumentAi.Services;
using ActionTracker.Infrastructure.DocumentAi;
using ActionTracker.Infrastructure.Security;

namespace ActionTracker.API.Extensions;

/// <summary>AI document parsing (WO-2026-14 MM-1): the keyed secret protector, the ConverterAPI client, the settings service.</summary>
public static class DocumentAiServiceCollectionExtensions
{
    public static IServiceCollection AddDocumentAiServices(this IServiceCollection services)
    {
        // Owner decision 1 (option B): the API key is protected with the server's SecretProtection
        // key — the same on every server — under a purpose of its own. A missing or wrong key does
        // not stop the start: the protector says why and the settings cannot be switched on.
        services.AddKeyedSingleton<ISecretProtector>(SecretPurposes.DocumentAiApiKey,
            (sp, key) => new ConfiguredKeySecretProtector(sp.GetRequiredService<IConfiguration>(), (string)key!));

        services.AddOptions<ConverterApiClientOptions>();
        services.AddHttpClient(ConverterApiClient.HttpClientName, client =>
            {
                // Each call sets its own time-out (100 s; 15 min for the direct Extract).
                client.Timeout = Timeout.InfiniteTimeSpan;
            })
            .ConfigurePrimaryHttpMessageHandler(() => new SocketsHttpHandler
            {
                AllowAutoRedirect = false,     // never to another host — a redirect is a WrongAddress
                UseCookies = false,
                AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate,
            })
            // The key travels in X-API-Key. The factory's own request / header loggers are removed:
            // their header line hides the values only in its text and still hands every raw value to
            // a structured logger (Serilog) as a property — the key would be written at Trace. The
            // client logs its failures itself, without headers. Redaction stays in case a logger is
            // ever added back.
            .RemoveAllLoggers()
            .RedactLoggedHeaders(_ => true);

        services.AddScoped<IDocumentExtractionClient, ConverterApiClient>();
        services.AddScoped<IDocumentAiConfigService, DocumentAiConfigService>();
        return services;
    }
}
