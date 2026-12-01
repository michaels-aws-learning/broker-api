using System.Text.RegularExpressions;
using Mallient.Common.Mongo;
using MarketSearchLambda.Models;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using MongoDB.Driver;

namespace MarketSearchLambda.Mongo;

/// <summary>A validated search request. Optional filters are null when not given.</summary>
public sealed record AssetSearchQuery(
    string Text, int Limit, string? AssetClass = null, string? Exchange = null, string? Status = null, bool? Tradable = null);

public interface IAssetSearchStore
{
    Task<IReadOnlyList<Asset>> SearchAsync(AssetSearchQuery query, CancellationToken ct);
}

/// <summary>
/// Searches the AssetList collection. Ranking: symbols starting with the text first (so an exact symbol is
/// always the first result), then assets whose name contains the text. The symbol query is a case-sensitive
/// anchored prefix, which an index on <c>symbol</c> serves; the name query is a case-insensitive scan.
/// </summary>
public sealed class MongoAssetSearchStore : IAssetSearchStore
{
    private readonly IMongoAssetCollection _collection;
    private readonly TimeSpan _maxTime;

    public MongoAssetSearchStore(IMongoAssetCollection collection, IOptions<MongoAtlasOptions> options)
    {
        _collection = collection;
        _maxTime = TimeSpan.FromSeconds(options.Value.TimeoutSeconds);
    }

    public async Task<IReadOnlyList<Asset>> SearchAsync(AssetSearchQuery query, CancellationToken ct)
    {
        var collection = await _collection.GetAsync(ct);
        var findOptions = new FindOptions { MaxTime = _maxTime };

        var results = await collection.Find(AssetSearchFilters.SymbolMatch(query), findOptions)
            .Sort(Builders<Asset>.Sort.Ascending(a => a.Symbol))
            .Limit(query.Limit)
            .ToListAsync(ct);

        if (results.Count < query.Limit)
        {
            results.AddRange(await collection.Find(AssetSearchFilters.NameMatch(query), findOptions)
                .Sort(Builders<Asset>.Sort.Ascending(a => a.Name))
                .Limit(query.Limit - results.Count)
                .ToListAsync(ct));
        }

        return results;
    }
}

/// <summary>The Mongo filters behind <see cref="MongoAssetSearchStore"/>; separate so tests can check the rendered queries.</summary>
internal static class AssetSearchFilters
{
    private static FilterDefinitionBuilder<Asset> F => Builders<Asset>.Filter;

    /// <summary>Symbol starts with the text. Symbols are stored upper case (AAPL, BRK.B, BTC/USD).</summary>
    public static FilterDefinition<Asset> SymbolMatch(AssetSearchQuery query)
        => F.And(Common(query), SymbolPrefix(query.Text));

    /// <summary>Name contains the text (any case), excluding the symbol matches already returned.</summary>
    public static FilterDefinition<Asset> NameMatch(AssetSearchQuery query)
        => F.And(
            Common(query),
            F.Regex(a => a.Name, new BsonRegularExpression(Regex.Escape(query.Text), "i")),
            F.Not(SymbolPrefix(query.Text)));

    // Regex.Escape neutralises user input, so the text is always matched literally.
    private static FilterDefinition<Asset> SymbolPrefix(string text)
        => F.Regex(a => a.Symbol, new BsonRegularExpression("^" + Regex.Escape(text.ToUpperInvariant())));

    private static FilterDefinition<Asset> Common(AssetSearchQuery query)
    {
        var filters = new List<FilterDefinition<Asset>>();
        if (query.AssetClass != null) filters.Add(F.Eq(a => a.AssetClass, query.AssetClass));
        if (query.Exchange != null) filters.Add(F.Eq(a => a.Exchange, query.Exchange));
        if (query.Status != null) filters.Add(F.Eq(a => a.Status, query.Status));
        if (query.Tradable != null) filters.Add(F.Eq(a => a.Tradable, query.Tradable));
        return filters.Count == 0 ? F.Empty : F.And(filters);
    }
}
