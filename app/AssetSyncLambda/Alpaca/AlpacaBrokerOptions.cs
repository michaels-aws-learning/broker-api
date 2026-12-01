using Mallient.Common.Alpaca;

namespace AssetSyncLambda.Alpaca;

/// <summary>
/// Alpaca Broker API settings, bound from the "AlpacaBroker" configuration section (same section and secret as
/// AlpacaLambda). Credentials come from configuration (local development: env vars <c>AlpacaBroker__ClientId</c> /
/// <c>AlpacaBroker__ClientSecret</c>) or, when not set there, from the Secrets Manager secret named by <see cref="SecretName"/>.
/// </summary>
public sealed class AlpacaBrokerOptions
{
    public const string SectionName = "AlpacaBroker";

    public const string SandboxBaseUrl = "https://broker-api.sandbox.alpaca.markets";
    public const string ProductionBaseUrl = "https://broker-api.alpaca.markets";

    /// <summary>Asset classes synced when <see cref="AssetClasses"/> is not configured.</summary>
    public static readonly IReadOnlyList<string> DefaultAssetClasses = ["us_equity", "crypto"];

    /// <summary>Broker API host. Defaults to the sandbox; set explicitly for production.</summary>
    public string BaseUrl { get; set; } = SandboxBaseUrl;

    /// <summary>OAuth2 auth server that issues Broker API access tokens. Must match <see cref="BaseUrl"/>'s environment.</summary>
    public string AuthUrl { get; set; } = AlpacaOAuthTokenProvider.SandboxAuthUrl;

    /// <summary>OAuth2 client ID. When empty, credentials are loaded from <see cref="SecretName"/>.</summary>
    public string? ClientId { get; set; }

    public string? ClientSecret { get; set; }

    /// <summary>Secrets Manager secret holding JSON: <c>{ "ClientId": "...", "ClientSecret": "..." }</c>.</summary>
    public string? SecretName { get; set; }

    public string Region { get; set; } = "us-east-1";

    /// <summary>Per-request timeout. The us_equity list is tens of thousands of assets, so this is generous.</summary>
    public int TimeoutSeconds { get; set; } = 120;

    /// <summary>
    /// Values of the <c>asset_class</c> query parameter to sync, one request each (the endpoint returns only
    /// <c>us_equity</c> when it is omitted). Left null here because the configuration binder appends to, rather than
    /// replaces, a collection that already has items; see <see cref="ResolvedAssetClasses"/>.
    /// </summary>
    public string[]? AssetClasses { get; set; }

    public IReadOnlyList<string> ResolvedAssetClasses =>
        AssetClasses is { Length: > 0 }
            ? AssetClasses.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c.Trim()).Distinct().ToList()
            : DefaultAssetClasses;
}

/// <summary>Shape of the Alpaca Broker credentials secret in AWS Secrets Manager.</summary>
public sealed class AlpacaBrokerSecrets
{
    public string ClientId { get; set; } = default!;
    public string ClientSecret { get; set; } = default!;
}
