using Mallient.Common.Alpaca;
using Microsoft.Extensions.Options;

namespace AlpacaLambda.Alpaca;

/// <summary>Broker API access tokens. See <see cref="IAlpacaOAuthTokenProvider"/>.</summary>
public interface IAlpacaTokenProvider : IAlpacaOAuthTokenProvider
{
}

/// <summary>
/// Issues Broker API access tokens from <see cref="AlpacaBrokerOptions.AuthUrl"/> with the Broker client credentials.
/// The token flow itself is the shared <see cref="AlpacaOAuthTokenProvider"/>.
/// </summary>
public sealed class AlpacaTokenProvider : AlpacaOAuthTokenProvider, IAlpacaTokenProvider
{
    public AlpacaTokenProvider(
        IAlpacaCredentialsProvider credentials,
        IHttpClientFactory httpClientFactory,
        IOptions<AlpacaBrokerOptions> options,
        ILogger<AlpacaTokenProvider>? logger = null,
        TimeProvider? time = null)
        : base(
            async ct =>
            {
                var creds = await credentials.GetAsync(ct);
                return new AlpacaOAuthClient(creds.ClientId, creds.ClientSecret);
            },
            httpClientFactory, options.Value.AuthUrl, logger, time)
    {
    }
}
