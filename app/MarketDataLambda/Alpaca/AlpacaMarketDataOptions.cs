namespace MarketDataLambda.Alpaca;

/// <summary>
/// Configuration for the Alpaca Market Data API, bound from the "AlpacaMarketData" configuration section.
/// Credentials can be supplied directly (local development, e.g. user-secrets or environment variables
/// AlpacaMarketData__ApiKeyId / AlpacaMarketData__ApiSecretKey) or loaded from AWS Secrets Manager via <see cref="SecretName"/>.
/// </summary>
public sealed class AlpacaMarketDataOptions
{
    public const string SectionName = "AlpacaMarketData";

    public const string ProductionBaseUrl = "https://data.alpaca.markets";
    public const string SandboxBaseUrl = "https://data.sandbox.alpaca.markets";

    /// <summary>Market Data API host. Defaults to production (trading API keys); the sandbox host is for Broker API sandbox keys.</summary>
    public string BaseUrl { get; set; } = ProductionBaseUrl;

    /// <summary>Sent as APCA-API-KEY-ID. When empty, credentials are loaded from <see cref="SecretName"/>.</summary>
    public string? ApiKeyId { get; set; }

    /// <summary>Sent as APCA-API-SECRET-KEY.</summary>
    public string? ApiSecretKey { get; set; }

    /// <summary>Secrets Manager secret holding JSON: { "ApiKeyId": "...", "ApiSecretKey": "..." }.</summary>
    public string? SecretName { get; set; }

    public string Region { get; set; } = "us-east-1";

    /// <summary>Kept below the 29s API Gateway integration limit.</summary>
    public int TimeoutSeconds { get; set; } = 25;
}

/// <summary>Shape of the Alpaca Market Data credentials secret stored in AWS Secrets Manager.</summary>
public sealed class AlpacaMarketDataSecrets
{
    public string ApiKeyId { get; set; } = default!;
    public string ApiSecretKey { get; set; } = default!;
}
