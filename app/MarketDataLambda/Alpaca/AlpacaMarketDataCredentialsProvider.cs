using Mallient.Common.Secrets;
using Microsoft.Extensions.Options;

namespace MarketDataLambda.Alpaca;

public interface IAlpacaMarketDataCredentialsProvider
{
    ValueTask<AlpacaMarketDataSecrets> GetAsync(CancellationToken ct = default);
}

/// <summary>
/// Resolves the Market Data credentials once per Lambda container and caches them: the OAuth client ID/secret for
/// <see cref="AlpacaAuthScheme.OAuth"/>, otherwise the API key pair. Configuration values take precedence over Secrets Manager.
/// </summary>
public sealed class AlpacaMarketDataCredentialsProvider
    : CachedCredentialsProvider<AlpacaMarketDataSecrets>, IAlpacaMarketDataCredentialsProvider
{
    private readonly AlpacaMarketDataOptions _options;

    // Logger is optional so tests can construct the provider with options only; DI always supplies one.
    public AlpacaMarketDataCredentialsProvider(
        IOptions<AlpacaMarketDataOptions> options, ILogger<AlpacaMarketDataCredentialsProvider>? logger = null)
        : base(logger)
    {
        _options = options.Value;
    }

    protected override string DisplayName => "Alpaca Market Data";
    private bool IsOAuth => _options.AuthScheme == AlpacaAuthScheme.OAuth;

    protected override string ConfigurationKeys => IsOAuth
        ? $"{AlpacaMarketDataOptions.SectionName}:ClientId/ClientSecret"
        : $"{AlpacaMarketDataOptions.SectionName}:ApiKeyId/ApiSecretKey";
    protected override string? SecretName => _options.SecretName;
    protected override string Region => _options.Region;

    protected override AlpacaMarketDataSecrets? FromConfiguration()
    {
        if (IsOAuth)
        {
            return !string.IsNullOrWhiteSpace(_options.ClientId) && !string.IsNullOrWhiteSpace(_options.ClientSecret)
                ? new AlpacaMarketDataSecrets { ClientId = _options.ClientId, ClientSecret = _options.ClientSecret }
                : null;
        }

        return !string.IsNullOrWhiteSpace(_options.ApiKeyId) && !string.IsNullOrWhiteSpace(_options.ApiSecretKey)
            ? new AlpacaMarketDataSecrets { ApiKeyId = _options.ApiKeyId, ApiSecretKey = _options.ApiSecretKey }
            : null;
    }

    protected override IEnumerable<string> MissingFields(AlpacaMarketDataSecrets credentials)
    {
        if (IsOAuth)
        {
            if (string.IsNullOrWhiteSpace(credentials.ClientId)) yield return nameof(credentials.ClientId);
            if (string.IsNullOrWhiteSpace(credentials.ClientSecret)) yield return nameof(credentials.ClientSecret);
            yield break;
        }

        if (string.IsNullOrWhiteSpace(credentials.ApiKeyId)) yield return nameof(credentials.ApiKeyId);
        if (string.IsNullOrWhiteSpace(credentials.ApiSecretKey)) yield return nameof(credentials.ApiSecretKey);
    }
}
