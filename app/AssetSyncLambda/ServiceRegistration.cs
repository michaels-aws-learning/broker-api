using AssetSyncLambda.Alpaca;
using AssetSyncLambda.Mongo;
using AssetSyncLambda.Sync;
using Mallient.Common.Alpaca;
using Mallient.Common.Mongo;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AssetSyncLambda;

public static class ServiceRegistration
{
    /// <summary>
    /// appsettings.json (next to the assembly), then environment variables (set by the CDK stack, e.g.
    /// <c>MongoAtlas__SecretName</c>), which win.
    /// </summary>
    public static IConfiguration BuildConfiguration() =>
        new ConfigurationBuilder()
            .SetBasePath(AppContext.BaseDirectory)
            .AddJsonFile("appsettings.json", optional: false)
            .AddEnvironmentVariables()
            .Build();

    public static ServiceProvider BuildServiceProvider(IConfiguration configuration)
    {
        var services = new ServiceCollection();
        services.AddSingleton(configuration);

        // Written synchronously through the Lambda runtime, so every line reaches CloudWatch before the
        // invocation ends (a buffered console logger could lose the last lines when the container freezes).
        services.AddLogging(logging => logging
            .AddConfiguration(configuration.GetSection("Logging"))
            .AddLambdaLogger(configuration, "Logging"));

        services.Configure<AlpacaBrokerOptions>(configuration.GetSection(AlpacaBrokerOptions.SectionName));

        // Alpaca: OAuth token from the Broker client credentials, added to every request by the shared bearer handler.
        services.AddSingleton<AlpacaCredentialsProvider>();
        services.AddHttpClient(AlpacaOAuthTokenProvider.HttpClientName, http => http.Timeout = TimeSpan.FromSeconds(10));
        services.AddSingleton<IAlpacaOAuthTokenProvider>(sp => new AlpacaOAuthTokenProvider(
            sp.GetRequiredService<AlpacaCredentialsProvider>().GetOAuthClientAsync,
            sp.GetRequiredService<IHttpClientFactory>(),
            sp.GetRequiredService<IOptions<AlpacaBrokerOptions>>().Value.AuthUrl,
            sp.GetRequiredService<ILogger<AlpacaOAuthTokenProvider>>()));
        services.AddTransient<AlpacaBearerAuthHandler>();
        services.AddHttpClient<IAlpacaAssetsClient, AlpacaAssetsClient>((sp, http) =>
            {
                var options = sp.GetRequiredService<IOptions<AlpacaBrokerOptions>>().Value;
                http.BaseAddress = new Uri(options.BaseUrl.TrimEnd('/') + "/");
                http.Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds);
            })
            .AddHttpMessageHandler<AlpacaBearerAuthHandler>();

        // MongoDB Atlas: the shared client from Mallient.Common, same settings and secret as MarketSearchLambda.
        services.AddMongoAtlas(configuration, appName: "AssetSyncLambda");
        services.AddSingleton<IAssetStore, MongoAssetStore>();

        services.AddTransient<AssetSyncService>();

        return services.BuildServiceProvider();
    }
}
