namespace AlpacaLambda.Alpaca;

/// <summary>
/// Configuration for the Alpaca Broker API, bound from the "AlpacaBroker" configuration section.
/// Credentials can be supplied directly (local development, e.g. user-secrets or environment variables
/// AlpacaBroker__ApiKey / AlpacaBroker__ApiSecret) or loaded from AWS Secrets Manager via <see cref="SecretName"/>.
/// </summary>
public sealed class AlpacaBrokerOptions
{
    public const string SectionName = "AlpacaBroker";

    public const string SandboxBaseUrl = "https://broker-api.sandbox.alpaca.markets";
    public const string ProductionBaseUrl = "https://broker-api.alpaca.markets";

    /// <summary>Broker API host. Defaults to the sandbox; set explicitly for production.</summary>
    public string BaseUrl { get; set; } = SandboxBaseUrl;

    /// <summary>Broker API key ID. When empty, credentials are loaded from <see cref="SecretName"/>.</summary>
    public string? ApiKey { get; set; }

    /// <summary>Broker API secret key.</summary>
    public string? ApiSecret { get; set; }

    /// <summary>Secrets Manager secret holding JSON: { "ApiKey": "...", "ApiSecret": "..." }.</summary>
    public string? SecretName { get; set; }

    public string Region { get; set; } = "us-east-1";

    public int TimeoutSeconds { get; set; } = 25;
}

/// <summary>Shape of the Alpaca Broker credentials secret stored in AWS Secrets Manager.</summary>
public sealed class AlpacaBrokerSecrets
{
    public string ClientId { get; set; } = default!;
    public string ClientSecret { get; set; } = default!;
}
