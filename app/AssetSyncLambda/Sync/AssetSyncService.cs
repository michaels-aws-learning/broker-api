using System.Diagnostics;
using AssetSyncLambda.Alpaca;
using AssetSyncLambda.Mongo;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using MongoDB.Bson;

namespace AssetSyncLambda.Sync;

/// <summary>What one run did. Returned as the Lambda's result and logged as the final summary line.</summary>
public sealed record AssetSyncResult(
    int Fetched, int Added, int Updated, int Unchanged, int Failed, IReadOnlyList<string> FailedAssetClasses, double ElapsedSeconds);

/// <summary>A run that finished but could not fetch an asset class or write some assets. Fails the invocation.</summary>
public sealed class AssetSyncException(string message) : Exception(message);

/// <summary>
/// Fetches every asset from Alpaca, compares it with the AssetList collection and writes only what is new or
/// changed (see <see cref="AssetDiff.Plan"/>). Each insert and update is logged on its own line, so CloudWatch has a
/// record of every change:
/// <code>
/// Asset added: AAPL (b0b6dd9d-...) class=us_equity exchange=NASDAQ status=active tradable=true
/// Asset updated: AAPL (b0b6dd9d-...): tradable: true -> false; attributes: [] -> [has_options]
/// </code>
/// </summary>
public sealed class AssetSyncService
{
    /// <summary>Changes per bulk write.</summary>
    internal const int BatchSize = 500;

    private readonly IAlpacaAssetsClient _alpaca;
    private readonly IAssetStore _store;
    private readonly AlpacaBrokerOptions _options;
    private readonly ILogger<AssetSyncService> _logger;
    private readonly TimeProvider _time;

    public AssetSyncService(
        IAlpacaAssetsClient alpaca,
        IAssetStore store,
        IOptions<AlpacaBrokerOptions> options,
        ILogger<AssetSyncService> logger,
        TimeProvider? time = null)
    {
        _alpaca = alpaca;
        _store = store;
        _options = options.Value;
        _logger = logger;
        _time = time ?? TimeProvider.System;
    }

    public async Task<AssetSyncResult> RunAsync(CancellationToken ct)
    {
        var stopwatch = Stopwatch.StartNew();
        var assetClasses = _options.ResolvedAssetClasses;
        _logger.LogInformation("Asset sync started for asset classes {AssetClasses}", string.Join(", ", assetClasses));

        // 1. Alpaca. A failed class is logged and skipped; the others are still synced and the run fails at the end.
        var incoming = new List<BsonDocument>();
        var failedClasses = new List<string>();
        foreach (var assetClass in assetClasses)
        {
            try
            {
                var assets = await _alpaca.GetAssetsAsync(assetClass, ct);
                _logger.LogInformation("Fetched {Count} {AssetClass} assets from Alpaca", assets.Count, assetClass);
                incoming.AddRange(assets);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested)
            {
                _logger.LogError(ex, "Could not fetch {AssetClass} assets from Alpaca; they are skipped this run", assetClass);
                failedClasses.Add(assetClass);
            }
        }

        // 2. What's stored, and what has to change.
        var stored = await _store.LoadAllAsync(ct);
        _logger.LogInformation("Loaded {Count} stored assets", stored.Count);

        var plan = AssetDiff.Plan(incoming, stored, _time.GetUtcNow().UtcDateTime);
        if (plan.DuplicateIncoming > 0)
            _logger.LogWarning("Alpaca returned {Count} duplicate asset ids; only the first of each was used", plan.DuplicateIncoming);
        if (plan.DuplicateStored > 0)
            _logger.LogWarning("The collection holds {Count} extra documents with an asset id already seen; only the first of each is kept in sync", plan.DuplicateStored);

        var toAdd = plan.Changes.Count(c => c.Kind == AssetChangeKind.Added);
        _logger.LogInformation("{ToAdd} assets to add, {ToUpdate} to update, {Unchanged} unchanged",
            toAdd, plan.Changes.Count - toAdd, plan.Unchanged);

        // 3. Write in batches; log each record once its write is confirmed.
        int added = 0, updated = 0, failed = 0;
        foreach (var batch in plan.Changes.Chunk(BatchSize))
        {
            var failures = await _store.WriteAsync(batch, ct);
            for (var i = 0; i < batch.Length; i++)
            {
                var change = batch[i];
                if (failures.TryGetValue(i, out var error))
                {
                    failed++;
                    _logger.LogError("Asset {Action} failed: {Symbol} ({AssetId}): {Error}",
                        change.Kind == AssetChangeKind.Added ? "add" : "update", change.Symbol, change.AssetId, error);
                }
                else if (change.Kind == AssetChangeKind.Added)
                {
                    added++;
                    LogAdded(change);
                }
                else
                {
                    updated++;
                    LogUpdated(change);
                }
            }
        }

        var result = new AssetSyncResult(
            incoming.Count, added, updated, plan.Unchanged, failed, failedClasses, Math.Round(stopwatch.Elapsed.TotalSeconds, 1));
        _logger.LogInformation(
            "Asset sync finished in {ElapsedSeconds}s: {Fetched} fetched, {Added} added, {Updated} updated, {Unchanged} unchanged, {Failed} failed",
            result.ElapsedSeconds, result.Fetched, result.Added, result.Updated, result.Unchanged, result.Failed);

        // Fail the invocation so the Lambda Errors metric (and any alarm on it) reflects a partial run.
        if (failed > 0 || failedClasses.Count > 0)
        {
            throw new AssetSyncException(
                $"Asset sync incomplete: {failed} writes failed" +
                (failedClasses.Count > 0 ? $"; could not fetch {string.Join(", ", failedClasses)}" : "") + ".");
        }

        return result;
    }

    private void LogAdded(AssetChange change)
    {
        var doc = change.Document;
        _logger.LogInformation(
            "Asset added: {Symbol} ({AssetId}) class={AssetClass} exchange={Exchange} status={Status} tradable={Tradable}",
            change.Symbol, change.AssetId,
            Format(doc.GetValue(AssetFields.Class, null)), Format(doc.GetValue(AssetFields.Exchange, null)),
            Format(doc.GetValue(AssetFields.Status, null)), Format(doc.GetValue(AssetFields.Tradable, null)));
    }

    private void LogUpdated(AssetChange change)
    {
        var changes = string.Join("; ", change.Changes.Select(c => $"{c.Field}: {Format(c.Before)} -> {Format(c.After)}"));
        _logger.LogInformation("Asset updated: {Symbol} ({AssetId}): {Changes}", change.Symbol, change.AssetId, changes);
    }

    internal static string Format(BsonValue? value) => value switch
    {
        null => "(none)",
        { IsBsonNull: true } => "null",
        { IsString: true } => value.AsString,
        { IsBoolean: true } => value.AsBoolean ? "true" : "false",
        _ => value.ToString() ?? "",
    };
}
