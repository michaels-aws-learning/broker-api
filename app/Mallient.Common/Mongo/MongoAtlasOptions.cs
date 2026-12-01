namespace Mallient.Common.Mongo;

/// <summary>
/// MongoDB Atlas settings, bound from the "MongoAtlas" configuration section. Credentials come from configuration
/// (local development: user-secrets or env vars, e.g. <c>MongoAtlas__ConnectionString</c>) or, when not set there,
/// from the Secrets Manager secret named by <see cref="SecretName"/>.
/// </summary>
public sealed class MongoAtlasOptions
{
    public const string SectionName = "MongoAtlas";

    /// <summary>Required.</summary>
    public string? DatabaseName { get; set; }

    /// <summary>The collection <see cref="MongoAtlasClientProvider.GetCollectionAsync{T}"/> returns.</summary>
    public string? CollectionName { get; set; }

    /// <summary>Full connection string. Takes priority over the secret and over <see cref="Username"/>/<see cref="Password"/>/<see cref="Host"/>.</summary>
    public string? ConnectionString { get; set; }

    /// <summary>Database user. Used with <see cref="Password"/> and <see cref="Host"/> when no connection string is set.</summary>
    public string? Username { get; set; }

    public string? Password { get; set; }

    /// <summary>Atlas cluster host, e.g. <c>cluster0.abcde.mongodb.net</c> (an SRV host, no scheme or port).</summary>
    public string? Host { get; set; }

    /// <summary>
    /// Secrets Manager secret holding JSON, either <c>{ "Username": "...", "Password": "...", "Host": "..." }</c>
    /// or <c>{ "ConnectionString": "mongodb+srv://..." }</c>.
    /// </summary>
    public string? SecretName { get; set; }

    public string Region { get; set; } = "us-east-1";

    /// <summary>
    /// Bound on server selection and connecting (and, where the caller applies it, each query), so an unreachable
    /// cluster (e.g. the Lambda's IP not on the Atlas access list) fails fast.
    /// </summary>
    public int TimeoutSeconds { get; set; } = 10;

    /// <summary>
    /// Sent to Atlas as the client's appName, so connections show up by name in Atlas metrics. Defaults to the name
    /// passed to <see cref="MongoAtlasServiceCollectionExtensions.AddMongoAtlas"/>.
    /// </summary>
    public string? AppName { get; set; }
}

/// <summary>Shape of the MongoDB Atlas credentials secret in AWS Secrets Manager.</summary>
public sealed class MongoAtlasSecrets
{
    public string? ConnectionString { get; set; }
    public string? Username { get; set; }
    public string? Password { get; set; }
    public string? Host { get; set; }
}
