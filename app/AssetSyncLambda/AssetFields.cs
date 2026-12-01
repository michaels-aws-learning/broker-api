namespace AssetSyncLambda;

/// <summary>Field names in the AssetList documents.</summary>
public static class AssetFields
{
    // From Alpaca (stored with Alpaca's own names; see the Asset model in MarketSearchLambda).
    public const string Id = "id";
    public const string Symbol = "symbol";
    public const string Class = "class";
    public const string Exchange = "exchange";
    public const string Status = "status";
    public const string Tradable = "tradable";

    // Added by the sync. Not compared, so they never cause an update by themselves.
    public const string MongoId = "_id";

    /// <summary>When the sync first inserted the asset (UTC).</summary>
    public const string CreatedAt = "created_at";

    /// <summary>When the sync last inserted or changed the asset (UTC).</summary>
    public const string UpdatedAt = "updated_at";

    public static readonly IReadOnlySet<string> NotFromAlpaca = new HashSet<string>(StringComparer.Ordinal)
    {
        MongoId, CreatedAt, UpdatedAt,
    };
}
