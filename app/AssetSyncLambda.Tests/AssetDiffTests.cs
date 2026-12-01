using AssetSyncLambda.Sync;
using MongoDB.Bson;
using Xunit;

namespace AssetSyncLambda.Tests;

public class AssetDiffTests
{
    private static readonly DateTime Now = new(2026, 11, 30, 8, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Earlier = new(2026, 1, 1, 8, 0, 0, DateTimeKind.Utc);

    internal static BsonDocument Alpaca(string id = "a1", string symbol = "AAPL", bool tradable = true) => new()
    {
        { "id", id },
        { "class", "us_equity" },
        { "exchange", "NASDAQ" },
        { "symbol", symbol },
        { "name", "Apple Inc. Common Stock" },
        { "status", "active" },
        { "tradable", tradable },
        { "attributes", new BsonArray { "has_options" } },
    };

    private static BsonDocument Stored(BsonDocument alpaca)
    {
        var doc = alpaca.DeepClone().AsBsonDocument;
        doc.InsertAt(0, new BsonElement("_id", ObjectId.GenerateNewId()));
        doc["created_at"] = Earlier;
        doc["updated_at"] = Earlier;
        return doc;
    }

    [Fact]
    public void NewAssetIsAddedWithTimestamps()
    {
        var plan = AssetDiff.Plan([Alpaca()], [], Now);

        var change = Assert.Single(plan.Changes);
        Assert.Equal(AssetChangeKind.Added, change.Kind);
        Assert.Equal("a1", change.AssetId);
        Assert.Equal("AAPL", change.Symbol);
        Assert.Equal(Now, change.Document["created_at"].ToUniversalTime());
        Assert.Equal(Now, change.Document["updated_at"].ToUniversalTime());
        Assert.False(change.Document.Contains("_id"));
    }

    [Fact]
    public void IdenticalAssetIsLeftAlone()
    {
        var plan = AssetDiff.Plan([Alpaca()], [Stored(Alpaca())], Now);

        Assert.Empty(plan.Changes);
        Assert.Equal(1, plan.Unchanged);
    }

    [Fact]
    public void ChangedFieldReplacesTheStoredDocumentAndKeepsCreatedAt()
    {
        var stored = Stored(Alpaca(tradable: true));

        var plan = AssetDiff.Plan([Alpaca(tradable: false)], [stored], Now);

        var change = Assert.Single(plan.Changes);
        Assert.Equal(AssetChangeKind.Updated, change.Kind);
        Assert.Equal(stored["_id"], change.ExistingMongoId);
        Assert.Equal(Earlier, change.Document["created_at"].ToUniversalTime());
        Assert.Equal(Now, change.Document["updated_at"].ToUniversalTime());
        Assert.False(change.Document["tradable"].AsBoolean);

        var field = Assert.Single(change.Changes);
        Assert.Equal(new FieldChange("tradable", true, false), field);
    }

    [Fact]
    public void FieldsAddedOrRemovedByAlpacaAreUpdates()
    {
        var stored = Stored(Alpaca());
        stored["easy_to_borrow"] = true;
        var incoming = Alpaca();
        incoming["borrow_status"] = "easy_to_borrow";

        var change = Assert.Single(AssetDiff.Plan([incoming], [stored], Now).Changes);

        Assert.Equal(
            [new FieldChange("borrow_status", null, "easy_to_borrow"), new FieldChange("easy_to_borrow", true, null)],
            change.Changes);
        Assert.False(change.Document.Contains("easy_to_borrow"));
    }

    [Fact]
    public void ArrayChangesAreDetected()
    {
        var incoming = Alpaca();
        incoming["attributes"] = new BsonArray { "has_options", "fractional_eh_enabled" };

        var change = Assert.Single(AssetDiff.Plan([incoming], [Stored(Alpaca())], Now).Changes);

        Assert.Equal("attributes", Assert.Single(change.Changes).Field);
    }

    [Fact]
    public void StoredDocumentWithoutCreatedAtGetsOneOnUpdate()
    {
        var stored = Stored(Alpaca(tradable: true));
        stored.Remove("created_at");

        var change = Assert.Single(AssetDiff.Plan([Alpaca(tradable: false)], [stored], Now).Changes);

        Assert.Equal(Now, change.Document["created_at"].ToUniversalTime());
    }

    [Fact]
    public void DuplicatesAreCountedAndOnlyTheFirstIsUsed()
    {
        var plan = AssetDiff.Plan(
            [Alpaca(symbol: "FIRST"), Alpaca(symbol: "SECOND")],
            [Stored(Alpaca(symbol: "FIRST")), Stored(Alpaca(symbol: "OTHER"))],
            Now);

        Assert.Empty(plan.Changes);
        Assert.Equal(1, plan.Unchanged);
        Assert.Equal(1, plan.DuplicateIncoming);
        Assert.Equal(1, plan.DuplicateStored);
    }

    [Fact]
    public void StoredAssetsMissingFromAlpacaAreNotTouched()
    {
        var plan = AssetDiff.Plan([], [Stored(Alpaca())], Now);

        Assert.Empty(plan.Changes);
        Assert.Equal(0, plan.Unchanged);
    }

    [Fact]
    public void IncomingDocumentIsNotModified()
    {
        var incoming = Alpaca();
        var before = incoming.DeepClone();

        AssetDiff.Plan([incoming], [], Now);

        Assert.Equal(before, incoming);
    }
}
