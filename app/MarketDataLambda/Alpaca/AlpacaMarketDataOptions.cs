using Mallient.Common.Alpaca;

namespace MarketDataLambda.Alpaca;

/// <summary>
/// Configuration for the Alpaca Market Data API, bound from the "AlpacaMarketData" configuration section.
/// Credentials can be supplied directly (local development, e.g. user-secrets or environment variables
/// AlpacaMarketData__ClientId / AlpacaMarketData__ClientSecret, or AlpacaMarketData__ApiKeyId / AlpacaMarketData__ApiSecretKey)
/// or loaded from AWS Secrets Manager via <see cref="SecretName"/>.
/// </summary>
public sealed class AlpacaMarketDataOptions
{
    public const string SectionName = "AlpacaMarketData";

    public const string ProductionBaseUrl = "https://data.alpaca.markets";
    public const string SandboxBaseUrl = "https://data.sandbox.alpaca.markets";

    /// <summary>Market Data API host. Defaults to production; the sandbox host is for Broker API sandbox credentials.</summary>
    public string BaseUrl { get; set; } = ProductionBaseUrl;

    /// <summary>How we authenticate to Alpaca; must match the kind of credentials. See <see cref="AlpacaAuthScheme"/>.</summary>
    public AlpacaAuthScheme AuthScheme { get; set; } = AlpacaAuthScheme.Headers;

    /// <summary>
    /// OAuth2 token server for <see cref="AlpacaAuthScheme.OAuth"/>. Must match <see cref="BaseUrl"/>'s environment
    /// (sandbox: <see cref="AlpacaOAuthTokenProvider.SandboxAuthUrl"/>).
    /// </summary>
    public string AuthUrl { get; set; } = AlpacaOAuthTokenProvider.ProductionAuthUrl;

    /// <summary>OAuth2 client ID (<see cref="AlpacaAuthScheme.OAuth"/>). When empty, credentials are loaded from <see cref="SecretName"/>.</summary>
    public string? ClientId { get; set; }

    /// <summary>OAuth2 client secret (<see cref="AlpacaAuthScheme.OAuth"/>).</summary>
    public string? ClientSecret { get; set; }

    /// <summary>API key id (<see cref="AlpacaAuthScheme.Headers"/> / <see cref="AlpacaAuthScheme.Basic"/>). When empty, credentials are loaded from <see cref="SecretName"/>.</summary>
    public string? ApiKeyId { get; set; }

    /// <summary>API secret key (<see cref="AlpacaAuthScheme.Headers"/> / <see cref="AlpacaAuthScheme.Basic"/>).</summary>
    public string? ApiSecretKey { get; set; }

    /// <summary>
    /// Secrets Manager secret holding JSON: <c>{ "ClientId": "...", "ClientSecret": "..." }</c> for OAuth, or
    /// <c>{ "ApiKeyId": "...", "ApiSecretKey": "..." }</c> for the key-pair schemes.
    /// </summary>
    public string? SecretName { get; set; }

    public string Region { get; set; } = "us-east-1";

    /// <summary>Kept below the 29s API Gateway integration limit.</summary>
    public int TimeoutSeconds { get; set; } = 25;
}

/// <summary>How we authenticate to the Market Data API. It depends on the kind of Alpaca credentials.</summary>
public enum AlpacaAuthScheme
{
    /// <summary><c>APCA-API-KEY-ID</c> / <c>APCA-API-SECRET-KEY</c> headers (Trading API keys).</summary>
    Headers,

    /// <summary><c>Authorization: Basic base64(keyId:secret)</c> (legacy Broker API key/secret credentials).</summary>
    Basic,

    /// <summary>
    /// <c>Authorization: Bearer</c> with an access token issued from the client ID/secret at <see cref="AlpacaMarketDataOptions.AuthUrl"/>
    /// (Broker API OAuth2 client credentials - the same kind AlpacaLambda uses).
    /// </summary>
    OAuth,
}

/// <summary>
/// Shape of the Alpaca Market Data credentials secret stored in AWS Secrets Manager. Which pair is required depends on
/// <see cref="AlpacaMarketDataOptions.AuthScheme"/>.
/// </summary>
public sealed class AlpacaMarketDataSecrets
{
    public string? ClientId { get; set; }
    public string? ClientSecret { get; set; }
    public string? ApiKeyId { get; set; }
    public string? ApiSecretKey { get; set; }
}
