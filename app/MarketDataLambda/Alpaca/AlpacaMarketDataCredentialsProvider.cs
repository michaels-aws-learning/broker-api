using Mallient.Common.Secrets;
using Microsoft.Extensions.Options;

namespace MarketDataLambda.Alpaca;

public interface IAlpacaMarketDataCredentialsProvider
{
    ValueTask<AlpacaMarketDataSecrets> GetAsync(CancellationToken ct = default);
}

/// <summary>
/// Resolves the Market Data API key pair once per Lambda container and caches it.
/// Configuration values take precedence over Secrets Manager.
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
    protected override string ConfigurationKeys => $"{AlpacaMarketDataOptions.SectionName}:ApiKeyId/ApiSecretKey";
    protected override string? SecretName => _options.SecretName;
    protected override string Region => _options.Region;

    protected override AlpacaMarketDataSecrets? FromConfiguration() =>
        !string.IsNullOrWhiteSpace(_options.ApiKeyId) && !string.IsNullOrWhiteSpace(_options.ApiSecretKey)
            ? new AlpacaMarketDataSecrets { ApiKeyId = _options.ApiKeyId!, ApiSecretKey = _options.ApiSecretKey! }
            : null;

    protected override IEnumerable<string> MissingFields(AlpacaMarketDataSecrets credentials)
    {
        if (string.IsNullOrWhiteSpace(credentials.ApiKeyId)) yield return nameof(credentials.ApiKeyId);
        if (string.IsNullOrWhiteSpace(credentials.ApiSecretKey)) yield return nameof(credentials.ApiSecretKey);
    }
}
