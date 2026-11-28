using System.Net.Http.Headers;
using System.Text;

namespace AlpacaLambda.Alpaca;

/// <summary>Adds HTTP Basic authentication (key ID : secret) to every Broker API request.</summary>
public sealed class AlpacaAuthHandler : DelegatingHandler
{
    private readonly IAlpacaCredentialsProvider _credentials;

    public AlpacaAuthHandler(IAlpacaCredentialsProvider credentials)
    {
        _credentials = credentials;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var creds = await _credentials.GetAsync(cancellationToken);
        var token = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{creds.ClientId}:{creds.ClientSecret}"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", token);
        return await base.SendAsync(request, cancellationToken);
    }
}
