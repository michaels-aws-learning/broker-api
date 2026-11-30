using System.Net.Http.Headers;
using System.Text;
using Microsoft.Extensions.Options;

namespace MarketDataLambda.Alpaca;

/// <summary>
/// Adds the Market Data API key pair to every request, in the configured <see cref="AlpacaMarketDataOptions.AuthScheme"/>:
/// <code>
/// Basic:   Authorization: Basic base64({ApiKeyId}:{ApiSecretKey})      (Broker API keys)
/// Headers: APCA-API-KEY-ID: {ApiKeyId}                               (Trading API keys)
///          APCA-API-SECRET-KEY: {ApiSecretKey}
/// </code>
/// Any Authorization or APCA-* header already on the request is replaced first, so a caller's token or spoofed keys
/// can never reach Alpaca.
/// </summary>
public sealed class AlpacaMarketDataAuthHandler : DelegatingHandler
{
    public const string KeyIdHeader = "APCA-API-KEY-ID";
    public const string SecretKeyHeader = "APCA-API-SECRET-KEY";

    private readonly IAlpacaMarketDataCredentialsProvider _credentials;
    private readonly AlpacaAuthScheme _scheme;

    public AlpacaMarketDataAuthHandler(IAlpacaMarketDataCredentialsProvider credentials, IOptions<AlpacaMarketDataOptions> options)
    {
        _credentials = credentials;
        _scheme = options.Value.AuthScheme;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var creds = await _credentials.GetAsync(cancellationToken);

        request.Headers.Authorization = null;
        request.Headers.Remove(KeyIdHeader);
        request.Headers.Remove(SecretKeyHeader);

        if (_scheme == AlpacaAuthScheme.Basic)
        {
            var token = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{creds.ApiKeyId}:{creds.ApiSecretKey}"));
            request.Headers.Authorization = new AuthenticationHeaderValue("Basic", token);
        }
        else
        {
            request.Headers.TryAddWithoutValidation(KeyIdHeader, creds.ApiKeyId);
            request.Headers.TryAddWithoutValidation(SecretKeyHeader, creds.ApiSecretKey);
        }

        return await base.SendAsync(request, cancellationToken);
    }
}
