using Mallient.Common.Alpaca;
using Mallient.Common.Secrets;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AssetSyncLambda.Alpaca;

/// <summary>
/// Resolves the Broker API OAuth client credentials once per Lambda container and caches them.
/// Configuration values take precedence over Secrets Manager.
/// </summary>
public sealed class AlpacaCredentialsProvider : CachedCredentialsProvider<AlpacaBrokerSecrets>
{
    private readonly AlpacaBrokerOptions _options;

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

    /// <summary>The credentials in the form the shared <see cref="AlpacaOAuthTokenProvider"/> takes.</summary>
    public async ValueTask<AlpacaOAuthClient> GetOAuthClientAsync(CancellationToken ct)
    {
        var creds = await GetAsync(ct);
        return new AlpacaOAuthClient(creds.ClientId, creds.ClientSecret);
    }
}
