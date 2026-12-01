namespace Mallient.Common.Mongo;

public static class MongoAtlasServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="MongoAtlasOptions"/> (from the "MongoAtlas" section), the cached Atlas credentials and the
    /// shared <see cref="MongoAtlasClientProvider"/>.
    /// </summary>
    /// <param name="appName">Atlas appName used when <c>MongoAtlas:AppName</c> is not configured, e.g. the Lambda's name.</param>
    public static IServiceCollection AddMongoAtlas(this IServiceCollection services, IConfiguration configuration, string appName)
    {
        services.Configure<MongoAtlasOptions>(configuration.GetSection(MongoAtlasOptions.SectionName));
        services.PostConfigure<MongoAtlasOptions>(options =>
        {
            if (string.IsNullOrWhiteSpace(options.AppName))
                options.AppName = appName;
        });
        services.AddSingleton<MongoAtlasCredentialsProvider>();
        services.AddSingleton<MongoAtlasClientProvider>();
        return services;
    }
}
