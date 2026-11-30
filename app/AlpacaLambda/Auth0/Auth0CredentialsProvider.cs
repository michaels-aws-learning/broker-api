using Mallient.Common.Secrets;
using Microsoft.Extensions.Options;

namespace AlpacaLambda.Auth0;

/// <summary>
/// Resolves the Auth0 Management API client credentials once per Lambda container and caches them.
/// Configuration values take precedence over Secrets Manager.
/// </summary>
public sealed class Auth0CredentialsProvider : CachedCredentialsProvider<Auth0ManagementSecrets>
{
    private readonly Auth0ManagementOptions _options;

    public Auth0CredentialsProvider(IOptions<Auth0ManagementOptions> options, ILogger<Auth0CredentialsProvider>? logger = null)
        : base(logger)
    {
        _options = options.Value;
    }

    protected override string DisplayName => "Auth0 Management";
    protected override string ConfigurationKeys => $"{Auth0ManagementOptions.SectionName}:ClientId/ClientSecret";
    protected override string? SecretName => _options.SecretName;
    protected override string Region => _options.Region;

    protected override Auth0ManagementSecrets? FromConfiguration() =>
        !string.IsNullOrWhiteSpace(_options.ClientId) && !string.IsNullOrWhiteSpace(_options.ClientSecret)
            ? new Auth0ManagementSecrets { ClientId = _options.ClientId!, ClientSecret = _options.ClientSecret! }
            : null;

    protected override IEnumerable<string> MissingFields(Auth0ManagementSecrets credentials)
    {
        if (string.IsNullOrWhiteSpace(credentials.ClientId)) yield return nameof(credentials.ClientId);
        if (string.IsNullOrWhiteSpace(credentials.ClientSecret)) yield return nameof(credentials.ClientSecret);
    }
}
