using Mallient.Common.Secrets;
using Microsoft.Extensions.Options;

namespace Mallient.Common.Mongo;

/// <summary>
/// Resolves the Atlas credentials once per Lambda container and caches them. Configuration values take precedence
/// over Secrets Manager. Either a full connection string or the username/password/host parts are required.
/// </summary>
public sealed class MongoAtlasCredentialsProvider : CachedCredentialsProvider<MongoAtlasSecrets>
{
    private readonly MongoAtlasOptions _options;

    public MongoAtlasCredentialsProvider(IOptions<MongoAtlasOptions> options, ILogger<MongoAtlasCredentialsProvider>? logger = null)
        : base(logger)
    {
        _options = options.Value;
    }

    protected override string DisplayName => "MongoDB Atlas";
    protected override string ConfigurationKeys =>
        $"{MongoAtlasOptions.SectionName}:ConnectionString or {MongoAtlasOptions.SectionName}:Username/Password/Host";
    protected override string? SecretName => _options.SecretName;
    protected override string Region => _options.Region;

    protected override MongoAtlasSecrets? FromConfiguration()
    {
        if (!string.IsNullOrWhiteSpace(_options.ConnectionString))
            return new MongoAtlasSecrets { ConnectionString = _options.ConnectionString };

        return !string.IsNullOrWhiteSpace(_options.Username) && !string.IsNullOrWhiteSpace(_options.Password)
               && !string.IsNullOrWhiteSpace(_options.Host)
            ? new MongoAtlasSecrets { Username = _options.Username, Password = _options.Password, Host = _options.Host }
            : null;
    }

    protected override IEnumerable<string> MissingFields(MongoAtlasSecrets credentials)
    {
        if (!string.IsNullOrWhiteSpace(credentials.ConnectionString))
            yield break;

        if (string.IsNullOrWhiteSpace(credentials.Username)) yield return nameof(credentials.Username);
        if (string.IsNullOrWhiteSpace(credentials.Password)) yield return nameof(credentials.Password);
        if (string.IsNullOrWhiteSpace(credentials.Host)) yield return nameof(credentials.Host);
    }
}
