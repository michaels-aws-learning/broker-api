using System.Text.Json;
using Microsoft.Extensions.Logging;
using MongoDB.Bson;

namespace AssetSyncLambda.Alpaca;

public interface IAlpacaAssetsClient
{
    /// <summary>All assets of one class, active and inactive, each as Alpaca returned it.</summary>
    Task<IReadOnlyList<BsonDocument>> GetAssetsAsync(string assetClass, CancellationToken ct);
}

/// <summary>
/// Calls the Broker API <c>GET /v1/assets?status=all&amp;asset_class={class}</c>. The bearer token is added by
/// <see cref="Mallient.Common.Alpaca.AlpacaBearerAuthHandler"/>.
/// <para>
/// Each asset is kept as a <see cref="BsonDocument"/> with exactly the fields Alpaca sent, so the stored record
/// always matches the API (new or renamed fields come through without a code change).
/// </para>
/// </summary>
public sealed class AlpacaAssetsClient : IAlpacaAssetsClient
{
    private const int MaxLoggedBodyLength = 500;

    private readonly HttpClient _http;
    private readonly ILogger<AlpacaAssetsClient> _logger;

    public AlpacaAssetsClient(HttpClient http, ILogger<AlpacaAssetsClient> logger)
    {
        _http = http;
        _logger = logger;
    }

    public async Task<IReadOnlyList<BsonDocument>> GetAssetsAsync(string assetClass, CancellationToken ct)
    {
        // status=all: inactive (e.g. delisted) assets are included, so a status change is synced as an update.
        var path = $"v1/assets?status=all&asset_class={Uri.EscapeDataString(assetClass)}";

        using var response = await _http.GetAsync(path, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(ct);
            if (body.Length > MaxLoggedBodyLength)
                body = body[..MaxLoggedBodyLength] + "...";
            _logger.LogError("Alpaca GET /v1/assets ({AssetClass}) returned {StatusCode}: {Body}",
                assetClass, (int)response.StatusCode, body);
            throw new HttpRequestException(
                $"Alpaca GET /v1/assets ({assetClass}) returned {(int)response.StatusCode}.", null, response.StatusCode);
        }

        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var json = await JsonDocument.ParseAsync(stream, cancellationToken: ct);
        return ParseAssets(json.RootElement, assetClass, _logger);
    }

    /// <summary>Converts the response array to documents, skipping (and logging) entries without an asset <c>id</c>.</summary>
    internal static IReadOnlyList<BsonDocument> ParseAssets(JsonElement root, string assetClass, ILogger logger)
    {
        if (root.ValueKind != JsonValueKind.Array)
            throw new HttpRequestException($"Alpaca GET /v1/assets ({assetClass}) did not return a JSON array.");

        var assets = new List<BsonDocument>(root.GetArrayLength());
        var skipped = 0;
        foreach (var element in root.EnumerateArray())
        {
            if (element.ValueKind != JsonValueKind.Object
                || !element.TryGetProperty(AssetFields.Id, out var id)
                || id.ValueKind != JsonValueKind.String
                || string.IsNullOrWhiteSpace(id.GetString()))
            {
                skipped++;
                continue;
            }

            assets.Add(BsonDocument.Parse(element.GetRawText()));
        }

        if (skipped > 0)
            logger.LogWarning("Skipped {Skipped} {AssetClass} assets from Alpaca that have no id", skipped, assetClass);

        return assets;
    }
}
