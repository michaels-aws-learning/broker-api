using AssetSyncLambda.Sync;
using Mallient.Common.Mongo;
using MongoDB.Bson;
using MongoDB.Driver;

namespace AssetSyncLambda.Mongo;

public interface IAssetStore
{
    /// <summary>Every document in the AssetList collection.</summary>
    Task<IReadOnlyList<BsonDocument>> LoadAllAsync(CancellationToken ct);

    /// <summary>
    /// Inserts/replaces the given changes in one unordered bulk write. Returns the changes that failed, by their index
    /// in <paramref name="batch"/>, with the server's error message; every other change was written.
    /// </summary>
    Task<IReadOnlyDictionary<int, string>> WriteAsync(IReadOnlyList<AssetChange> batch, CancellationToken ct);
}

/// <summary>
/// The AssetList collection, read and written as raw <see cref="BsonDocument"/>s so stored records keep exactly the
/// fields Alpaca returns. The connection comes from the shared <see cref="MongoAtlasClientProvider"/>.
/// </summary>
public sealed class MongoAssetStore : IAssetStore
{
    private readonly MongoAtlasClientProvider _client;

    public MongoAssetStore(MongoAtlasClientProvider client)
    {
        _client = client;
    }

    public async Task<IReadOnlyList<BsonDocument>> LoadAllAsync(CancellationToken ct)
    {
        var collection = await _client.GetCollectionAsync<BsonDocument>(ct);
        return await collection.Find(FilterDefinition<BsonDocument>.Empty).ToListAsync(ct);
    }

    public async Task<IReadOnlyDictionary<int, string>> WriteAsync(IReadOnlyList<AssetChange> batch, CancellationToken ct)
    {
        if (batch.Count == 0)
            return new Dictionary<int, string>();

        var collection = await _client.GetCollectionAsync<BsonDocument>(ct);
        var models = batch.Select(ToWriteModel).ToList();

        try
        {
            // Unordered: one bad record doesn't stop the rest of the batch.
            await collection.BulkWriteAsync(models, new BulkWriteOptions { IsOrdered = false }, ct);
            return new Dictionary<int, string>();
        }
        catch (MongoBulkWriteException<BsonDocument> ex) when (ex.WriteConcernError == null)
        {
            // Per-record failures only: everything not listed was written.
            return ex.WriteErrors.ToDictionary(e => e.Index, e => e.Message);
        }
    }

    private static WriteModel<BsonDocument> ToWriteModel(AssetChange change) => change.Kind switch
    {
        AssetChangeKind.Added => new InsertOneModel<BsonDocument>(change.Document),
        // Matched on the stored _id (always indexed), and a full replace so fields Alpaca dropped are removed too.
        AssetChangeKind.Updated => new ReplaceOneModel<BsonDocument>(
            Builders<BsonDocument>.Filter.Eq(AssetFields.MongoId, change.ExistingMongoId), change.Document),
        _ => throw new ArgumentOutOfRangeException(nameof(change), change.Kind, "Unknown change kind"),
    };
}
