using System.Net;
using System.Net.Http.Headers;

namespace Mallient.Common.Alpaca;

/// <summary>
/// Adds the OAuth2 bearer token (from <see cref="IAlpacaOAuthTokenProvider"/>) to every Alpaca request, replacing any
/// Authorization header already there. If Alpaca answers 401, the token is discarded so the next request gets a fresh
/// one; requests without a body are retried once immediately (a forwarded body stream can't be sent twice).
/// </summary>
public class AlpacaBearerAuthHandler : DelegatingHandler
{
    private readonly IAlpacaOAuthTokenProvider _tokens;

    public AlpacaBearerAuthHandler(IAlpacaOAuthTokenProvider tokens)
    {
        _tokens = tokens;
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var token = await _tokens.GetAccessTokenAsync(cancellationToken);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        var response = await base.SendAsync(request, cancellationToken);

        if (response.StatusCode != HttpStatusCode.Unauthorized)
            return response;

        _tokens.Invalidate(token);
        if (request.Content != null)
            return response;

        response.Dispose();
        token = await _tokens.GetAccessTokenAsync(cancellationToken);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return await base.SendAsync(request, cancellationToken);
    }
}
