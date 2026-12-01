using System.Text.Json;
using AssetSyncLambda.Alpaca;
using AssetSyncLambda.Mongo;
using AssetSyncLambda.Sync;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using MongoDB.Bson;
using Xunit;

namespace AssetSyncLambda.Tests;

public class AssetSyncServiceTests
{
    private sealed class FakeAlpaca(Dictionary<string, IReadOnlyList<BsonDocument>> byClass) : IAlpacaAssetsClient
    {
        public Task<IReadOnlyList<BsonDocument>> GetAssetsAsync(string assetClass, CancellationToken ct) =>
            byClass.TryGetValue(assetClass, out var assets)
                ? Task.FromResult(assets)
                : throw new HttpRequestException($"{assetClass} unavailable");
    }

    private sealed class FakeStore(List<BsonDocument> stored, Func<AssetChange, string?>? fail = null) : IAssetStore
    {
        public List<AssetChange> Written { get; } = [];

        public Task<IReadOnlyList<BsonDocument>> LoadAllAsync(CancellationToken ct) => Task.FromResult<IReadOnlyList<BsonDocument>>(stored);

        public Task<IReadOnlyDictionary<int, string>> WriteAsync(IReadOnlyList<AssetChange> batch, CancellationToken ct)
        {
            var failures = new Dictionary<int, string>();
            for (var i = 0; i < batch.Count; i++)
            {
                if (fail?.Invoke(batch[i]) is { } error)
                    failures[i] = error;
                else
                    Written.Add(batch[i]);
            }
            return Task.FromResult<IReadOnlyDictionary<int, string>>(failures);
        }
    }

    private sealed class ListLogger : ILogger<AssetSyncService>
    {
        public List<string> Lines { get; } = [];
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Lines.Add(formatter(state, exception));
    }

    private static AssetSyncService Service(IAlpacaAssetsClient alpaca, IAssetStore store, ILogger<AssetSyncService>? logger = null) =>
        new(alpaca, store,
            Options.Create(new AlpacaBrokerOptions { AssetClasses = ["us_equity", "crypto"] }),
            logger ?? NullLogger<AssetSyncService>.Instance);

    private static BsonDocument StoredCopy(BsonDocument asset)
    {
        var doc = asset.DeepClone().AsBsonDocument;
        doc["_id"] = ObjectId.GenerateNewId();
        return doc;
    }

    [Fact]
    public async Task AddsNewUpdatesChangedSkipsUnchangedAndLogsEachChange()
    {
        var unchanged = AssetDiffTests.Alpaca("a1", "AAPL");
        var changed = AssetDiffTests.Alpaca("a2", "MSFT", tradable: false);
        var added = AssetDiffTests.Alpaca("a3", "BTC/USD");
        var alpaca = new FakeAlpaca(new()
        {
            ["us_equity"] = [unchanged, changed],
            ["crypto"] = [added],
        });
        var store = new FakeStore([StoredCopy(unchanged), StoredCopy(AssetDiffTests.Alpaca("a2", "MSFT", tradable: true))]);
        var logger = new ListLogger();

        var result = await Service(alpaca, store, logger).RunAsync(CancellationToken.None);

        Assert.Equal(new[] { 3, 1, 1, 1, 0 }, new[] { result.Fetched, result.Added, result.Updated, result.Unchanged, result.Failed });
        Assert.Equal(["a2", "a3"], store.Written.Select(c => c.AssetId).Order());
        Assert.Contains("Asset added: BTC/USD (a3) class=us_equity exchange=NASDAQ status=active tradable=true", logger.Lines);
        Assert.Contains("Asset updated: MSFT (a2): tradable: true -> false", logger.Lines);
        Assert.DoesNotContain(logger.Lines, l => l.Contains("AAPL"));
    }

    [Fact]
    public async Task FailedWritesAreLoggedAndFailTheRun()
    {
        var alpaca = new FakeAlpaca(new()
        {
            ["us_equity"] = [AssetDiffTests.Alpaca("a1", "AAPL"), AssetDiffTests.Alpaca("a2", "MSFT")],
            ["crypto"] = [],
        });
        var store = new FakeStore([], fail: c => c.AssetId == "a2" ? "boom" : null);
        var logger = new ListLogger();

        var ex = await Assert.ThrowsAsync<AssetSyncException>(() => Service(alpaca, store, logger).RunAsync(CancellationToken.None));

        Assert.Contains("1 writes failed", ex.Message);
        Assert.Equal("a1", Assert.Single(store.Written).AssetId);
        Assert.Contains("Asset add failed: MSFT (a2): boom", logger.Lines);
        Assert.Contains(logger.Lines, l => l.StartsWith("Asset added: AAPL (a1)"));
    }

    [Fact]
    public async Task AFailedAssetClassStillSyncsTheOthersThenFailsTheRun()
    {
        var alpaca = new FakeAlpaca(new() { ["us_equity"] = [AssetDiffTests.Alpaca("a1", "AAPL")] });
        var store = new FakeStore([]);

        var ex = await Assert.ThrowsAsync<AssetSyncException>(() => Service(alpaca, store).RunAsync(CancellationToken.None));

        Assert.Contains("could not fetch crypto", ex.Message);
        Assert.Equal("a1", Assert.Single(store.Written).AssetId);
    }

    [Fact]
    public void ParseAssetsKeepsAlpacaFieldsAndSkipsEntriesWithoutAnId()
    {
        using var json = JsonDocument.Parse("""
            [
              { "id": "904837e3-3b76-47ec-b432-046db621571b", "symbol": "AAPL", "tradable": true,
                "margin_requirement_long": "100", "maintenance_margin_requirement": 30, "attributes": ["has_options"] },
              { "symbol": "NOID" },
              { "id": "", "symbol": "EMPTYID" }
            ]
            """);

        var asset = Assert.Single(AlpacaAssetsClient.ParseAssets(json.RootElement, "us_equity", NullLogger.Instance));

        Assert.Equal("AAPL", asset["symbol"].AsString);
        Assert.Equal("100", asset["margin_requirement_long"].AsString);
        Assert.Equal(30, asset["maintenance_margin_requirement"].ToInt32());
        Assert.Equal(new BsonArray { "has_options" }, asset["attributes"]);
    }

    [Theory]
    [InlineData("us_equity,crypto", new[] { "us_equity", "crypto" })]
    [InlineData(" crypto , crypto ,", new[] { "crypto" })]
    [InlineData("", new[] { "us_equity", "crypto" })]
    public void AssetClassesFallBackToTheDefaults(string configured, string[] expected)
    {
        var options = new AlpacaBrokerOptions { AssetClasses = configured.Length == 0 ? null : configured.Split(',') };

        Assert.Equal(expected, options.ResolvedAssetClasses);
    }
}
