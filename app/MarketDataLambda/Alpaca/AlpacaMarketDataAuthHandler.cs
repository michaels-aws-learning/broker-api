namespace MarketDataLambda.Alpaca;

/// <summary>
/// Adds the Market Data API key pair to every request:
/// <code>
/// APCA-API-KEY-ID: {ApiKeyId}
/// APCA-API-SECRET-KEY: {ApiSecretKey}
/// </code>
/// Any Authorization header is removed, so a caller's token can never reach Alpaca.
/// </summary>
public sealed class AlpacaMarketDataAuthHandler : DelegatingHandler
{
    public const string KeyIdHeader = "APCA-API-KEY-ID";
    public const string SecretKeyHeader = "APCA-API-SECRET-KEY";

    private readonly IAlpacaMarketDataCredentialsProvider _credentials;

    public AlpacaMarketDataAuthHandler(IAlpacaMarketDataCredentialsProvider credentials)
    {
        _credentials = credentials;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var creds = await _credentials.GetAsync(cancellationToken);

        request.Headers.Authorization = null;
        request.Headers.Remove(KeyIdHeader);
        request.Headers.Remove(SecretKeyHeader);
        request.Headers.TryAddWithoutValidation(KeyIdHeader, creds.ApiKeyId);
        request.Headers.TryAddWithoutValidation(SecretKeyHeader, creds.ApiSecretKey);

        return await base.SendAsync(request, cancellationToken);
    }
}
