using AccountsLambda.Secrets;
using AlpacaLambda.Errors;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace AlpacaLambda.Alpaca;

public interface IAlpacaCredentialsProvider
{
    ValueTask<AlpacaBrokerSecrets> GetAsync(CancellationToken ct = default);
}

/// <summary>
/// Resolves Broker API credentials once per Lambda container and caches them.
/// Configuration values take precedence over Secrets Manager.
/// </summary>
public sealed class AlpacaCredentialsProvider : IAlpacaCredentialsProvider
{
    private readonly AlpacaBrokerOptions _options;
    private readonly ILogger<AlpacaCredentialsProvider> _logger;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private AlpacaBrokerSecrets? _cached;

    // Logger is optional so tests can construct the provider with options only; DI always supplies one.
    public AlpacaCredentialsProvider(IOptions<AlpacaBrokerOptions> options, ILogger<AlpacaCredentialsProvider>? logger = null)
    {
        _options = options.Value;
        _logger = logger ?? NullLogger<AlpacaCredentialsProvider>.Instance;
    }

    public async ValueTask<AlpacaBrokerSecrets> GetAsync(CancellationToken ct = default)
    {
        if (_cached != null)
            return _cached;

        await _lock.WaitAsync(ct);
        try
        {
            if (_cached != null)
                return _cached;

            AlpacaBrokerSecrets secrets;
            if (!string.IsNullOrWhiteSpace(_options.ClientId) && !string.IsNullOrWhiteSpace(_options.ClientSecret))
            {
                secrets = new AlpacaBrokerSecrets { ClientId = _options.ClientId!, ClientSecret = _options.ClientSecret! };
            }
            else if (!string.IsNullOrWhiteSpace(_options.SecretName))
            {
                try
                {
                    secrets = await new GetSecrets<AlpacaBrokerSecrets>().GetSecret(_options.SecretName!, _options.Region);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    _logger.LogError(ex,
                        "Failed to load Alpaca Broker credentials from secret {SecretName} in region {Region}: {ExceptionType} {ExceptionMessage}",
                        _options.SecretName, _options.Region, ex.GetType().Name, ex.Message);
                    throw new BrokerConfigurationException(
                        $"Unable to load Alpaca Broker credentials from secret '{_options.SecretName}' ({_options.Region}).", ex);
                }
            }
            else
            {
                _logger.LogError(
                    "Alpaca Broker credentials are not configured: neither {Section}:ClientId/ClientSecret nor {Section}:SecretName is set",
                    AlpacaBrokerOptions.SectionName, AlpacaBrokerOptions.SectionName);
                throw new BrokerConfigurationException(
                    $"Alpaca Broker credentials are not configured. Set {AlpacaBrokerOptions.SectionName}:ClientId/ClientSecret " +
                    $"or {AlpacaBrokerOptions.SectionName}:SecretName.");
            }

            if (string.IsNullOrWhiteSpace(secrets?.ClientId) || string.IsNullOrWhiteSpace(secrets.ClientSecret))
            {
                // Log which field is missing, never the values themselves.
                _logger.LogError(
                    "Alpaca Broker credentials are incomplete (source: {Source}). ClientId present: {HasClientId}, ClientSecret present: {HasClientSecret}",
                    string.IsNullOrWhiteSpace(_options.ClientId) ? $"secret {_options.SecretName}" : "configuration",
                    !string.IsNullOrWhiteSpace(secrets?.ClientId), !string.IsNullOrWhiteSpace(secrets?.ClientSecret));
                throw new BrokerConfigurationException("Alpaca Broker credentials secret is missing ClientId or ClientSecret.");
            }

            _cached = secrets;
            return secrets;
        }
        finally
        {
            _lock.Release();
        }
    }
}
