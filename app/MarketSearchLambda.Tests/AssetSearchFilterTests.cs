using MarketSearchLambda.Models;
using MarketSearchLambda.Mongo;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;
using Xunit;

namespace MarketSearchLambda.Tests;

public class AssetSearchFilterTests
{
    private static BsonDocument Render(FilterDefinition<Asset> filter)
    {
        var registry = BsonSerializer.SerializerRegistry;
        return filter.Render(new RenderArgs<Asset>(registry.GetSerializer<Asset>(), registry));
    }

    [Fact]
    public void SymbolMatchIsAnUpperCaseAnchoredPrefix()
    {
        var rendered = Render(AssetSearchFilters.SymbolMatch(new AssetSearchQuery("aap", 20)));

        Assert.Equal(new BsonRegularExpression("^AAP"), rendered["symbol"]);
    }

    [Fact]
    public void NameMatchIsCaseInsensitiveAndExcludesSymbolMatches()
    {
        var rendered = Render(AssetSearchFilters.NameMatch(new AssetSearchQuery("apple", 20)));

        Assert.Equal(new BsonRegularExpression("apple", "i"), rendered["name"]);
        Assert.Equal(new BsonRegularExpression("^APPLE"), rendered["symbol"]["$not"]);
    }

    [Fact]
    public void RegexCharactersInTheQueryAreMatchedLiterally()
    {
        var symbol = Render(AssetSearchFilters.SymbolMatch(new AssetSearchQuery("brk.b", 20)));
        var name = Render(AssetSearchFilters.NameMatch(new AssetSearchQuery("a.*(", 20)));

        Assert.Equal(new BsonRegularExpression(@"^BRK\.B"), symbol["symbol"]);
        Assert.Equal(new BsonRegularExpression(@"a\.\*\(", "i"), name["name"]);
    }

    [Fact]
    public void OptionalFiltersApplyToBothQueries()
    {
        var query = new AssetSearchQuery("a", 20, AssetClass: "us_equity", Exchange: "NASDAQ", Status: "active", Tradable: true);

        foreach (var rendered in new[] { Render(AssetSearchFilters.SymbolMatch(query)), Render(AssetSearchFilters.NameMatch(query)) })
        {
            Assert.Equal("us_equity", rendered["class"]);
            Assert.Equal("NASDAQ", rendered["exchange"]);
            Assert.Equal("active", rendered["status"]);
            Assert.True(rendered["tradable"].AsBoolean);
        }
    }

    [Fact]
    public void FiltersAreLeftOutWhenNotGiven()
    {
        var rendered = Render(AssetSearchFilters.SymbolMatch(new AssetSearchQuery("a", 20)));

        Assert.Equal(new[] { "symbol" }, rendered.Names);
    }

    [Fact]
    public void AssetReadsAlpacaFieldNamesAndIgnoresUnknownFields()
    {
        var doc = new BsonDocument
        {
            ["_id"] = ObjectId.GenerateNewId(),
            ["id"] = "b0b6dd9d-8b9b-48a9-ba46-b9d54906e415",
            ["class"] = "us_equity",
            ["exchange"] = "NASDAQ",
            ["symbol"] = "AAPL",
            ["name"] = "Apple Inc. Common Stock",
            ["status"] = "active",
            ["tradable"] = true,
            ["borrow_status"] = "easy_to_borrow",
            ["attributes"] = new BsonArray { "fractional_eh_enabled" },
            ["easy_to_borrow"] = true, // legacy field from older imports: ignored
            ["created_at"] = DateTime.UtcNow,
        };

        var asset = BsonSerializer.Deserialize<Asset>(doc);

        Assert.Equal("b0b6dd9d-8b9b-48a9-ba46-b9d54906e415", asset.AssetId);
        Assert.Equal("us_equity", asset.AssetClass);
        Assert.Equal("AAPL", asset.Symbol);
        Assert.Equal("easy_to_borrow", asset.BorrowStatus);
        Assert.Null(asset.Marginable);
        Assert.Equal(new[] { "fractional_eh_enabled" }, asset.Attributes);
    }
}
