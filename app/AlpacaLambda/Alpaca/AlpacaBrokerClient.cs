namespace AlpacaLambda.Alpaca;

public interface IAlpacaBrokerClient
{
    /// <summary>
    /// Sends a request to the Broker API. <paramref name="pathAndQuery"/> is relative to the configured base URL,
    /// e.g. "/v1/accounts?status=ACTIVE". The caller owns (and must dispose) the returned response.
    /// </summary>
    Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct = default);
}

/// <summary>Typed HttpClient for the Alpaca Broker API. Authentication is applied by <see cref="AlpacaAuthHandler"/>.</summary>
public sealed class AlpacaBrokerClient : IAlpacaBrokerClient
{
    private readonly HttpClient _http;

    public AlpacaBrokerClient(HttpClient http)
    {
        _http = http;
    }

    public Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct = default)
        => _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
}
