namespace AlpacaLambda.Auth0;

/// <summary>
/// Auth0 Management API access (machine-to-machine client credentials), bound from the "Auth0Management" section.
/// The M2M application needs the <c>read:users</c> and <c>update:users_app_metadata</c> Management API scopes.
/// Credentials come from configuration (local development: user-secrets or env vars
/// Auth0Management__ClientId / Auth0Management__ClientSecret) or from the Secrets Manager secret <see cref="SecretName"/>.
/// </summary>
public sealed class Auth0ManagementOptions
{
    public const string SectionName = "Auth0Management";

    /// <summary>Tenant domain, e.g. "dev-xyz.us.auth0.com". When empty, the host of the AUTHORITY setting is used.</summary>
    public string? Domain { get; set; }

    public string? ClientId { get; set; }

    public string? ClientSecret { get; set; }

    /// <summary>Secrets Manager secret holding JSON: { "ClientId": "...", "ClientSecret": "..." }.</summary>
    public string? SecretName { get; set; }

    public string Region { get; set; } = "us-east-1";

    public int TimeoutSeconds { get; set; } = 10;
}

/// <summary>Shape of the Auth0 Management API credentials secret stored in AWS Secrets Manager.</summary>
public sealed class Auth0ManagementSecrets
{
    public string ClientId { get; set; } = default!;
    public string ClientSecret { get; set; } = default!;
}
