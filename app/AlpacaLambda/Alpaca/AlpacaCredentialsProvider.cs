using AccountsLambda.Secrets;
using AlpacaLambda.Errors;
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
    private readonly SemaphoreSlim _lock = new(1, 1);
    private AlpacaBrokerSecrets? _cached;

    public AlpacaCredentialsProvider(IOptions<AlpacaBrokerOptions> options)
    {
        _options = options.Value;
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
            if (!string.IsNullOrWhiteSpace(_options.ApiKey) && !string.IsNullOrWhiteSpace(_options.ApiSecret))
            {
                secrets = new AlpacaBrokerSecrets { ApiKey = _options.ApiKey!, ApiSecret = _options.ApiSecret! };
            }
            else if (!string.IsNullOrWhiteSpace(_options.SecretName))
            {
                try
                {
                    secrets = await new GetSecrets<AlpacaBrokerSecrets>().GetSecret(_options.SecretName!, _options.Region);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    throw new BrokerConfigurationException(
                        $"Unable to load Alpaca Broker credentials from secret '{_options.SecretName}' ({_options.Region}).", ex);
                }
            }
            else
            {
                throw new BrokerConfigurationException(
                    $"Alpaca Broker credentials are not configured. Set {AlpacaBrokerOptions.SectionName}:ApiKey/ApiSecret " +
                    $"or {AlpacaBrokerOptions.SectionName}:SecretName.");
            }

            if (string.IsNullOrWhiteSpace(secrets?.ApiKey) || string.IsNullOrWhiteSpace(secrets.ApiSecret))
                throw new BrokerConfigurationException("Alpaca Broker credentials secret is missing ApiKey or ApiSecret.");

            _cached = secrets;
            return secrets;
        }
        finally
        {
            _lock.Release();
        }
    }
}
