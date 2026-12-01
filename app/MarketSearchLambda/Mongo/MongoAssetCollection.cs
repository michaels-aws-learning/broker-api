using Mallient.Common.Mongo;
using MarketSearchLambda.Models;
using MongoDB.Driver;

namespace MarketSearchLambda.Mongo;

public interface IMongoAssetCollection
{
    ValueTask<IMongoCollection<Asset>> GetAsync(CancellationToken ct = default);
}

/// <summary>The AssetList collection as <see cref="Asset"/>s, from the shared <see cref="MongoAtlasClientProvider"/>.</summary>
public sealed class MongoAssetCollection : IMongoAssetCollection
{
    private readonly MongoAtlasClientProvider _client;

    public MongoAssetCollection(MongoAtlasClientProvider client)
    {
        _client = client;
    }

    public ValueTask<IMongoCollection<Asset>> GetAsync(CancellationToken ct = default) => _client.GetCollectionAsync<Asset>(ct);
}
