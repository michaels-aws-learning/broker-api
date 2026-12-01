using Mallient.Common.Mongo;

namespace MarketSearchLambda.Mongo;

public static class MongoServiceCollectionExtensions
{
    /// <summary>Registers the shared Atlas client (Mallient.Common), the asset collection and the asset search store.</summary>
    public static IServiceCollection AddMongoAssetSearch(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddMongoAtlas(configuration, appName: "MarketSearchLambda");
        services.AddSingleton<IMongoAssetCollection, MongoAssetCollection>();
        services.AddSingleton<IAssetSearchStore, MongoAssetSearchStore>();
        return services;
    }
}
