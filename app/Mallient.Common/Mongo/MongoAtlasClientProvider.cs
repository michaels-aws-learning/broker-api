using Mallient.Common.Errors;
using Microsoft.Extensions.Options;
using MongoDB.Driver;

namespace Mallient.Common.Mongo;

/// <summary>
/// Builds one <see cref="MongoClient"/> per Lambda container from the Atlas credentials (the client owns the
/// connection pool, so it must be reused across invocations) and hands out the configured database and collection.
/// A missing database name or an invalid connection string surfaces as <see cref="UpstreamConfigurationException"/>.
/// </summary>
public sealed class MongoAtlasClientProvider
{
    private const string FallbackAppName = "Mallient";

    private readonly MongoAtlasCredentialsProvider _credentials;
    private readonly MongoAtlasOptions _options;
    private readonly ILogger<MongoAtlasClientProvider> _logger;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private IMongoDatabase? _database;

    public MongoAtlasClientProvider(
        MongoAtlasCredentialsProvider credentials, IOptions<MongoAtlasOptions> options, ILogger<MongoAtlasClientProvider> logger)
    {
        _credentials = credentials;
        _options = options.Value;
        _logger = logger;
    }

    private string AppName => string.IsNullOrWhiteSpace(_options.AppName) ? FallbackAppName : _options.AppName;

    /// <summary>The <see cref="MongoAtlasOptions.CollectionName"/> collection, with documents mapped to <typeparamref name="T"/>.</summary>
    public async ValueTask<IMongoCollection<T>> GetCollectionAsync<T>(CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(_options.CollectionName))
        {
            _logger.LogError("{Key} is not configured", $"{MongoAtlasOptions.SectionName}:CollectionName");
            throw new UpstreamConfigurationException("The MongoDB Atlas collection name is not configured.");
        }

        var database = await GetDatabaseAsync(ct);
        return database.GetCollection<T>(_options.CollectionName);
    }

    public async ValueTask<IMongoDatabase> GetDatabaseAsync(CancellationToken ct = default)
    {
        if (_database != null)
            return _database;

        await _lock.WaitAsync(ct);
        try
        {
            if (_database != null)
                return _database;

            if (string.IsNullOrWhiteSpace(_options.DatabaseName))
            {
                _logger.LogError("{Key} is not configured", $"{MongoAtlasOptions.SectionName}:DatabaseName");
                throw new UpstreamConfigurationException("The MongoDB Atlas database name is not configured.");
            }

            var secrets = await _credentials.GetAsync(ct);
            MongoClientSettings settings;
            try
            {
                settings = MongoClientSettings.FromConnectionString(BuildConnectionString(secrets, AppName));
            }
            catch (Exception ex) when (ex is MongoConfigurationException or ArgumentException or UriFormatException)
            {
                // The message can echo the connection string, so log the type only.
                _logger.LogError("The MongoDB Atlas connection string is invalid ({ExceptionType})", ex.GetType().Name);
                throw new UpstreamConfigurationException("The MongoDB Atlas connection string is invalid.");
            }

            var timeout = TimeSpan.FromSeconds(_options.TimeoutSeconds);
            settings.ServerSelectionTimeout = timeout;
            settings.ConnectTimeout = timeout;
            settings.ApplicationName ??= AppName;

            var client = new MongoClient(settings);
            _database = client.GetDatabase(_options.DatabaseName);
            _logger.LogInformation("MongoDB client created for database {Database}", _options.DatabaseName);
            return _database;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>
    /// The secret's <c>ConnectionString</c> when it has one; otherwise an Atlas SRV connection string assembled from
    /// Username/Password/Host. User and password are URL-encoded, as Atlas requires for characters like <c>@ : / %</c>.
    /// </summary>
    public static string BuildConnectionString(MongoAtlasSecrets secrets, string appName)
    {
        if (!string.IsNullOrWhiteSpace(secrets.ConnectionString))
            return secrets.ConnectionString.Trim();

        var host = secrets.Host!.Trim();
        foreach (var scheme in new[] { "mongodb+srv://", "mongodb://" })
        {
            if (host.StartsWith(scheme, StringComparison.OrdinalIgnoreCase))
                host = host[scheme.Length..];
        }
        host = host.TrimEnd('/');

        return $"mongodb+srv://{Uri.EscapeDataString(secrets.Username!)}:{Uri.EscapeDataString(secrets.Password!)}@{host}/" +
               $"?retryWrites=true&w=majority&appName={Uri.EscapeDataString(appName)}";
    }
}
