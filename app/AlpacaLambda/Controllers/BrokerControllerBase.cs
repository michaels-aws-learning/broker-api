using AlpacaLambda.Alpaca;
using Mallient.Common.Proxy;

namespace AlpacaLambda.Controllers;

/// <summary>
/// Base for controllers that expose Alpaca Broker API operations. Forwarding, error mapping and
/// authorization live in <see cref="AlpacaProxyControllerBase"/>; this class supplies the Broker API client.
/// </summary>
public abstract class BrokerControllerBase : AlpacaProxyControllerBase
{
    private static readonly string[] RequestHeaders = { "Idempotency-Key", "Accept" };

    private readonly IAlpacaBrokerClient _client;

    protected BrokerControllerBase(IAlpacaBrokerClient client, ILogger logger)
        : base(logger)
    {
        _client = client;
    }

    protected override string UpstreamName => "Alpaca Broker API";

    protected override IReadOnlyList<string> ForwardedRequestHeaders => RequestHeaders;

    protected override Task<HttpResponseMessage> SendUpstreamAsync(HttpRequestMessage request, CancellationToken ct)
        => _client.SendAsync(request, ct);
}
