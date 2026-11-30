using Mallient.Common.Proxy;
using MarketDataLambda.Alpaca;

namespace MarketDataLambda.Controllers;

/// <summary>
/// Base for controllers that expose Alpaca Market Data API operations. Each route is "api/" + the exact
/// Alpaca path (an allowlist); forwarding, error mapping and authorization live in
/// <see cref="AlpacaProxyControllerBase"/>. The API key headers are added by the Market Data client.
/// </summary>
public abstract class MarketDataControllerBase : AlpacaProxyControllerBase
{
    private readonly IAlpacaMarketDataClient _client;

    protected MarketDataControllerBase(IAlpacaMarketDataClient client, ILogger logger)
        : base(logger)
    {
        _client = client;
    }

    protected override string UpstreamName => "Alpaca Market Data API";

    /// <summary>
    /// End-User-Id (optional UUID) lets Alpaca report usage per end user for Broker API partners.
    /// It is not used for authentication; Alpaca rejects a malformed value with 400.
    /// </summary>
    protected override IReadOnlyList<string> ForwardedRequestHeaders { get; } = new[] { "Accept", EndUserIdHeader };

    public const string EndUserIdHeader = "End-User-Id";

    protected override Task<HttpResponseMessage> SendUpstreamAsync(HttpRequestMessage request, CancellationToken ct)
        => _client.SendAsync(request, ct);
}
