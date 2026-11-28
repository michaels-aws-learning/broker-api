namespace AlpacaLambda.Errors;

/// <summary>
/// The service is not configured correctly to talk to the Alpaca Broker API (e.g. credentials missing or
/// Secrets Manager unreachable). Surfaced to callers as a generic 503; the details are only logged.
/// </summary>
public sealed class BrokerConfigurationException : Exception
{
    public BrokerConfigurationException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
