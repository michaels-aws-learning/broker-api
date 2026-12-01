using Mallient.Common.Errors;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Mallient.Common.Secrets;

/// <summary>
/// Resolves a set of credentials once per Lambda container and caches them.
/// Values supplied through configuration (local development: user-secrets or environment variables) take
/// precedence; otherwise the JSON secret named by <see cref="SecretName"/> is read from AWS Secrets Manager.
/// Any failure surfaces as <see cref="UpstreamConfigurationException"/> (a generic 503 to callers); the cause is
/// logged, and credential values never are.
/// </summary>
/// <typeparam name="T">Shape of the secret JSON, e.g. <c>{ "ApiKeyId": "...", "ApiSecretKey": "..." }</c>.</typeparam>
public abstract class CachedCredentialsProvider<T> where T : class
{
    private readonly SemaphoreSlim _lock = new(1, 1);
    private T? _cached;

    protected CachedCredentialsProvider(ILogger? logger)
    {
        Logger = logger ?? NullLogger.Instance;
    }

    protected ILogger Logger { get; }

    /// <summary>Human-readable name used in logs and exception messages, e.g. "Alpaca Market Data".</summary>
    protected abstract string DisplayName { get; }

    /// <summary>The configuration keys that can supply the credentials directly, e.g. "AlpacaMarketData:ApiKeyId/ApiSecretKey".</summary>
    protected abstract string ConfigurationKeys { get; }

    /// <summary>The Secrets Manager secret name, or null/empty when none is configured.</summary>
    protected abstract string? SecretName { get; }

    /// <summary>The Secrets Manager region.</summary>
    protected abstract string Region { get; }

    /// <summary>Credentials supplied through configuration, or null when they are not (fully) set there.</summary>
    protected abstract T? FromConfiguration();

    /// <summary>Names of the required fields that are empty in <paramref name="credentials"/>.</summary>
    protected abstract IEnumerable<string> MissingFields(T credentials);

    /// <summary>Reads the secret. Overridable for tests.</summary>
    protected virtual Task<T> ReadSecretAsync(string secretName, string region, CancellationToken ct)
        => new GetSecrets<T>().GetSecret(secretName, region);

    public async ValueTask<T> GetAsync(CancellationToken ct = default)
    {
        if (_cached != null)
            return _cached;

        await _lock.WaitAsync(ct);
        try
        {
            if (_cached != null)
                return _cached;

            T credentials;
            string source;
            var configured = FromConfiguration();
            if (configured != null)
            {
                credentials = configured;
                source = "configuration";
            }
            else if (!string.IsNullOrWhiteSpace(SecretName))
            {
                source = $"secret {SecretName}";
                try
                {
                    credentials = await ReadSecretAsync(SecretName!, Region, ct);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    Logger.LogError(ex,
                        "Failed to load {DisplayName} credentials from secret {SecretName} in region {Region}: {ExceptionType} {ExceptionMessage}",
                        DisplayName, SecretName, Region, ex.GetType().Name, ex.Message);
                    throw new UpstreamConfigurationException(
                        $"Unable to load {DisplayName} credentials from secret '{SecretName}' ({Region}).", ex);
                }
            }
            else
            {
                Logger.LogError(
                    "{DisplayName} credentials are not configured: neither {ConfigurationKeys} nor a secret name is set",
                    DisplayName, ConfigurationKeys);
                throw new UpstreamConfigurationException(
                    $"{DisplayName} credentials are not configured. Set {ConfigurationKeys} or a secret name.");
            }

            var missing = credentials == null ? new List<string> { "(all)" } : MissingFields(credentials).ToList();
            if (missing.Count > 0)
            {
                // Log which fields are missing, never the values themselves.
                Logger.LogError("{DisplayName} credentials are incomplete (source: {Source}). Missing: {MissingFields}",
                    DisplayName, source, string.Join(", ", missing));
                throw new UpstreamConfigurationException(
                    $"{DisplayName} credentials ({source}) are missing {string.Join(", ", missing)}.");
            }

            // Once per container: shows which secret (or configuration) a deployed Lambda actually used. Never the values.
            Logger.LogInformation("{DisplayName} credentials loaded from {Source}", DisplayName, source);

            _cached = credentials;
            return credentials;
        }
        finally
        {
            _lock.Release();
        }
    }
}
