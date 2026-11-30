using Mallient.Common.Alpaca;
using Microsoft.Extensions.Options;

namespace MarketDataLambda.Alpaca;

public interface IAlpacaMarketDataClient
{
    /// <summary>
    /// Sends a request to the Market Data API. The request URI is relative to the configured base URL,
    /// e.g. "v2/stocks/bars?symbols=AAPL". The caller owns (and must dispose) the returned response.
    /// </summary>
    Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct = default);
}

/// <summary>Typed HttpClient for the Alpaca Market Data API. Authentication is applied by <see cref="AlpacaMarketDataAuthHandler"/>.</summary>
public sealed class AlpacaMarketDataClient : IAlpacaMarketDataClient
{
    private readonly HttpClient _http;

    public AlpacaMarketDataClient(HttpClient http)
    {
        _http = http;
    }

    public Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct = default)
        => _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
}

public static class AlpacaMarketDataServiceCollectionExtensions
{
    public static IServiceCollection AddAlpacaMarketData(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<AlpacaMarketDataOptions>(configuration.GetSection(AlpacaMarketDataOptions.SectionName));
        services.AddSingleton<IAlpacaMarketDataCredentialsProvider, AlpacaMarketDataCredentialsProvider>();
        services.AddTransient<AlpacaMarketDataAuthHandler>();

        // OAuth (Broker API client credentials): one cached access token per container, from the shared token flow.
        services.AddSingleton<IAlpacaOAuthTokenProvider>(sp =>
        {
            var credentials = sp.GetRequiredService<IAlpacaMarketDataCredentialsProvider>();
            return new AlpacaOAuthTokenProvider(
                async ct =>
                {
                    var creds = await credentials.GetAsync(ct);
                    return new AlpacaOAuthClient(creds.ClientId!, creds.ClientSecret!);
                },
                sp.GetRequiredService<IHttpClientFactory>(),
                sp.GetRequiredService<IOptions<AlpacaMarketDataOptions>>().Value.AuthUrl,
                sp.GetRequiredService<ILogger<AlpacaOAuthTokenProvider>>());
        });
        // Token requests go out on their own client (no auth handler, short timeout).
        services.AddHttpClient(AlpacaOAuthTokenProvider.HttpClientName, http => http.Timeout = TimeSpan.FromSeconds(10));

        services.AddHttpClient<IAlpacaMarketDataClient, AlpacaMarketDataClient>((sp, http) =>
            {
                var options = sp.GetRequiredService<IOptions<AlpacaMarketDataOptions>>().Value;
                http.BaseAddress = new Uri(options.BaseUrl.TrimEnd('/') + "/");
                http.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
            })
            // Never follow a redirect: it would send our credentials to whatever host it points at.
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false })
            .AddHttpMessageHandler(CreateAuthHandler);

        return services;
    }

    /// <summary>The handler that authenticates each Market Data request, chosen by <see cref="AlpacaMarketDataOptions.AuthScheme"/>.</summary>
    public static DelegatingHandler CreateAuthHandler(IServiceProvider sp) =>
        sp.GetRequiredService<IOptions<AlpacaMarketDataOptions>>().Value.AuthScheme == AlpacaAuthScheme.OAuth
            ? new AlpacaBearerAuthHandler(sp.GetRequiredService<IAlpacaOAuthTokenProvider>())
            : sp.GetRequiredService<AlpacaMarketDataAuthHandler>();
}
