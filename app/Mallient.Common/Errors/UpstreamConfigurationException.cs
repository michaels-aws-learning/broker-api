namespace Mallient.Common.Errors;

/// <summary>
/// The service is not configured correctly to talk to an upstream API such as Alpaca (e.g. credentials missing or
/// Secrets Manager unreachable). Surfaced to callers as a generic 503; the details are only logged.
/// </summary>
public sealed class UpstreamConfigurationException : Exception
{
    public UpstreamConfigurationException(string message, Exception? innerException = null)
        : base(message, innerException)
    {
    }
}
