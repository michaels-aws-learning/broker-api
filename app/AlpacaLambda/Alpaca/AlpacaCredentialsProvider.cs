using Mallient.Common.Secrets;
using Microsoft.Extensions.Options;

namespace AlpacaLambda.Alpaca;

public interface IAlpacaCredentialsProvider
{
    ValueTask<AlpacaBrokerSecrets> GetAsync(CancellationToken ct = default);
}

/// <summary>
/// Resolves Broker API credentials once per Lambda container and caches them.
/// Configuration values take precedence over Secrets Manager.
/// </summary>
public sealed class AlpacaCredentialsProvider : CachedCredentialsProvider<AlpacaBrokerSecrets>, IAlpacaCredentialsProvider
{
    private readonly AlpacaBrokerOptions _options;

    // Logger is optional so tests can construct the provider with options only; DI always supplies one.
    public AlpacaCredentialsProvider(IOptions<AlpacaBrokerOptions> options, ILogger<AlpacaCredentialsProvider>? logger = null)
        : base(logger)
    {
        _options = options.Value;
    }

    protected override string DisplayName => "Alpaca Broker";
    protected override string ConfigurationKeys => $"{AlpacaBrokerOptions.SectionName}:ClientId/ClientSecret";
    protected override string? SecretName => _options.SecretName;
    protected override string Region => _options.Region;

    protected override AlpacaBrokerSecrets? FromConfiguration() =>
        !string.IsNullOrWhiteSpace(_options.ClientId) && !string.IsNullOrWhiteSpace(_options.ClientSecret)
            ? new AlpacaBrokerSecrets { ClientId = _options.ClientId!, ClientSecret = _options.ClientSecret! }
            : null;

    protected override IEnumerable<string> MissingFields(AlpacaBrokerSecrets credentials)
    {
        if (string.IsNullOrWhiteSpace(credentials.ClientId)) yield return nameof(credentials.ClientId);
        if (string.IsNullOrWhiteSpace(credentials.ClientSecret)) yield return nameof(credentials.ClientSecret);
    }
}
