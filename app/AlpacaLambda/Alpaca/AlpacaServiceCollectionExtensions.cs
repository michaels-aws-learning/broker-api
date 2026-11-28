using Microsoft.Extensions.Options;

namespace AlpacaLambda.Alpaca;

public static class AlpacaServiceCollectionExtensions
{
    public static IServiceCollection AddAlpacaBroker(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<AlpacaBrokerOptions>(configuration.GetSection(AlpacaBrokerOptions.SectionName));
        services.AddSingleton<IAlpacaCredentialsProvider, AlpacaCredentialsProvider>();
        services.AddSingleton<IAlpacaTokenProvider, AlpacaTokenProvider>();
        services.AddTransient<AlpacaAuthHandler>();

        // Token requests go out on their own client (no auth handler, short timeout).
        services.AddHttpClient(AlpacaTokenProvider.HttpClientName, http => http.Timeout = TimeSpan.FromSeconds(10));

        services.AddHttpClient<IAlpacaBrokerClient, AlpacaBrokerClient>((sp, http) =>
            {
                var options = sp.GetRequiredService<IOptions<AlpacaBrokerOptions>>().Value;
                http.BaseAddress = new Uri(options.BaseUrl.TrimEnd('/') + "/");
                http.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
            })
            // Document downloads answer with a 301 to a presigned URL; pass the redirect to our caller
            // instead of following it (which would also leak the bearer token to another host).
            .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false })
            .AddHttpMessageHandler<AlpacaAuthHandler>();

        return services;
    }
}
