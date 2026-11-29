using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Mallient.Common.Errors;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace AlpacaLambda.Alpaca;

public interface IAlpacaTokenProvider
{
    /// <summary>Returns a valid Broker API access token, issuing or refreshing one when needed.</summary>
    ValueTask<string> GetAccessTokenAsync(CancellationToken ct = default);

    /// <summary>
    /// Drops the cached token if it is still <paramref name="rejectedToken"/>, so the next call issues a new one.
    /// Call this when the Broker API answers 401 to a request made with that token.
    /// </summary>
    void Invalidate(string rejectedToken);
}

/// <summary>
/// Issues OAuth2 access tokens for the Broker API from the Alpaca auth server (POST {AuthUrl}/oauth2/token)
/// and caches them per Lambda container.
/// <list type="bullet">
/// <item>First call: <c>grant_type=client_credentials</c> with the client ID/secret.</item>
/// <item>Shortly before expiry: <c>grant_type=refresh_token</c> when the server returned a refresh token,
/// falling back to <c>client_credentials</c> if the refresh is rejected.</item>
/// </list>
/// Tokens are never logged.
/// </summary>
public sealed class AlpacaTokenProvider : IAlpacaTokenProvider
{
    public const string HttpClientName = "AlpacaAuth";

    // Renew this long before the server-side expiry, so a token never expires mid-request.
    private static readonly TimeSpan MaxRenewalWindow = TimeSpan.FromSeconds(60);

    private readonly IAlpacaCredentialsProvider _credentials;
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly AlpacaBrokerOptions _options;
    private readonly TimeProvider _time;
    private readonly ILogger<AlpacaTokenProvider> _logger;
    private readonly SemaphoreSlim _lock = new(1, 1);

    private volatile CachedToken? _cached;

    public AlpacaTokenProvider(
        IAlpacaCredentialsProvider credentials,
        IHttpClientFactory httpClientFactory,
        IOptions<AlpacaBrokerOptions> options,
        ILogger<AlpacaTokenProvider>? logger = null,
        TimeProvider? time = null)
    {
        _credentials = credentials;
        _httpClientFactory = httpClientFactory;
        _options = options.Value;
        _logger = logger ?? NullLogger<AlpacaTokenProvider>.Instance;
        _time = time ?? TimeProvider.System;
    }

    public async ValueTask<string> GetAccessTokenAsync(CancellationToken ct = default)
    {
        var cached = _cached;
        if (cached != null && _time.GetUtcNow() < cached.RenewAt)
            return cached.AccessToken;

        await _lock.WaitAsync(ct);
        try
        {
            // Another request may have renewed it while we waited.
            cached = _cached;
            if (cached != null && _time.GetUtcNow() < cached.RenewAt)
                return cached.AccessToken;

            var creds = await _credentials.GetAsync(ct);
            CachedToken? token = null;

            if (!string.IsNullOrEmpty(cached?.RefreshToken))
            {
                try
                {
                    token = await RequestTokenAsync(creds, "refresh_token", cached.RefreshToken, ct);
                }
                catch (AlpacaTokenException ex)
                {
                    // Refresh token expired/revoked: start over with the client credentials.
                    _logger.LogWarning("Alpaca token refresh was rejected ({Error}); requesting a new token with client credentials", ex.Error);
                }
            }

            token ??= await RequestTokenAsync(creds, "client_credentials", null, ct);
            _cached = token;
            return token.AccessToken;
        }
        catch (AlpacaTokenException ex)
        {
            // Bad client ID/secret or similar: surface as a configuration problem (503), with the cause logged.
            throw new UpstreamConfigurationException($"Alpaca auth server rejected the token request ({ex.Error}).", ex);
        }
        finally
        {
            _lock.Release();
        }
    }

    public void Invalidate(string rejectedToken)
    {
        var cached = _cached;
        if (cached != null && cached.AccessToken == rejectedToken)
        {
            _logger.LogWarning("Broker API rejected the cached Alpaca access token; it will be re-issued");
            // Keep the refresh token so the next call can try it before falling back to client credentials.
            _cached = cached with { AccessToken = "", RenewAt = DateTimeOffset.MinValue };
        }
    }

    private async Task<CachedToken> RequestTokenAsync(AlpacaBrokerSecrets creds, string grantType, string? refreshToken, CancellationToken ct)
    {
        var form = new Dictionary<string, string>
        {
            ["grant_type"] = grantType,
            ["client_id"] = creds.ClientId,
            ["client_secret"] = creds.ClientSecret,
        };
        if (refreshToken != null)
            form["refresh_token"] = refreshToken;

        var url = _options.AuthUrl.TrimEnd('/') + "/oauth2/token";
        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = new FormUrlEncodedContent(form) };

        var http = _httpClientFactory.CreateClient(HttpClientName);
        var issuedAt = _time.GetUtcNow();

        HttpResponseMessage response;
        try
        {
            response = await http.SendAsync(request, ct);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
        {
            // Network failure or timeout: thrown as HttpRequestException so callers report it as an upstream (502) error.
            _logger.LogError(ex, "Could not reach the Alpaca auth server at {Url} ({GrantType})", url, grantType);
            throw ex as HttpRequestException ?? new HttpRequestException("Timed out calling the Alpaca auth server.", ex);
        }

        using (response)
        {
            var body = await response.Content.ReadAsStringAsync(ct);

            if (!response.IsSuccessStatusCode)
            {
                var error = TryReadError(body) ?? "unknown_error";
                _logger.LogError(
                    "Alpaca auth server returned {StatusCode} for {GrantType}: {Error}",
                    (int)response.StatusCode, grantType, error);

                // Server-side trouble is an upstream outage, not a configuration problem.
                if ((int)response.StatusCode >= 500 || error is "server_error" or "temporarily_unavailable" or "quota_exceeded"
                    || response.StatusCode == HttpStatusCode.TooManyRequests)
                    throw new HttpRequestException($"Alpaca auth server error ({error}).", null, response.StatusCode);

                // invalid_client, invalid_grant, etc.: the request itself was rejected.
                throw new AlpacaTokenException(error);
            }

            TokenResponse? token;
            try
            {
                token = JsonSerializer.Deserialize<TokenResponse>(body);
            }
            catch (JsonException ex)
            {
                _logger.LogError(ex, "Alpaca auth server returned an unreadable token response for {GrantType}", grantType);
                throw new HttpRequestException("Alpaca auth server returned an unreadable token response.", ex);
            }

            if (string.IsNullOrEmpty(token?.AccessToken) || token.ExpiresIn <= 0)
            {
                _logger.LogError("Alpaca auth server token response for {GrantType} is missing access_token or expires_in", grantType);
                throw new HttpRequestException("Alpaca auth server returned an incomplete token response.");
            }

            var lifetime = TimeSpan.FromSeconds(token.ExpiresIn);
            var window = lifetime / 5 < MaxRenewalWindow ? lifetime / 5 : MaxRenewalWindow;
            _logger.LogInformation(
                "Issued Alpaca access token via {GrantType}; expires in {ExpiresIn}s, refresh token {HasRefreshToken}",
                grantType, token.ExpiresIn, string.IsNullOrEmpty(token.RefreshToken) ? "not provided" : "provided");

            return new CachedToken(
                token.AccessToken,
                // Keep the previous refresh token if the server didn't rotate it.
                string.IsNullOrEmpty(token.RefreshToken) ? refreshToken : token.RefreshToken,
                issuedAt + lifetime - window);
        }
    }

    private static string? TryReadError(string body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            return doc.RootElement.TryGetProperty("error", out var e) && e.ValueKind == JsonValueKind.String ? e.GetString() : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record CachedToken(string AccessToken, string? RefreshToken, DateTimeOffset RenewAt);

    private sealed class TokenResponse
    {
        [JsonPropertyName("access_token")] public string? AccessToken { get; set; }
        [JsonPropertyName("expires_in")] public int ExpiresIn { get; set; }
        [JsonPropertyName("refresh_token")] public string? RefreshToken { get; set; }
        [JsonPropertyName("token_type")] public string? TokenType { get; set; }
    }

    /// <summary>The auth server rejected a token request with an OAuth error code.</summary>
    private sealed class AlpacaTokenException(string error) : Exception($"Alpaca token request rejected: {error}")
    {
        public string Error { get; } = error;
    }
}
