using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Mallient.Common.Authorization;
using Mallient.Common.Errors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;

namespace Mallient.Common.Proxy;

/// <summary>
/// Base for controllers that expose an Alpaca API (Broker API, Market Data API, ...) operation by operation.
///
/// Every route is declared explicitly on a derived controller as "api/" + the exact Alpaca path, which
/// makes the route table an allowlist: only operations we have chosen to expose are reachable.
/// The incoming path (minus the "api" prefix), query string, body and selected headers are forwarded
/// as-is. Successful (and redirect) responses are returned unchanged; Alpaca error responses are converted
/// to the API's standard problem-details shape (see <see cref="ApiProblem"/>) carrying Alpaca's error:
/// <c>detail</c>/<c>brokerMessage</c>, <c>brokerCode</c>, <c>brokerStatus</c> and <c>brokerRequestId</c>.
/// The caller's own <c>Authorization</c> header is never forwarded; the upstream client applies Alpaca credentials.
/// </summary>
[ApiController]
[TokenAuthorize]
[Route("api")]
public abstract class AlpacaProxyControllerBase : ControllerBase
{
    private const string RoutePrefix = "/api/";

    /// <summary>Largest upstream error body we read when building an error response.</summary>
    private const int MaxErrorBodyBytes = 64 * 1024;

    /// <summary>Response headers passed back from Alpaca (on success and on error).</summary>
    private static readonly string[] ForwardedResponseHeaders = { "Location", "Retry-After", "X-Request-ID", "X-RateLimit-Limit", "X-RateLimit-Remaining", "X-RateLimit-Reset" };

    private readonly ILogger _logger;

    protected AlpacaProxyControllerBase(ILogger logger)
    {
        _logger = logger;
    }

    /// <summary>Upstream name used in log messages, e.g. "Alpaca Broker API".</summary>
    protected abstract string UpstreamName { get; }

    /// <summary>Request headers passed through to Alpaca.</summary>
    protected virtual IReadOnlyList<string> ForwardedRequestHeaders { get; } = new[] { "Accept" };

    /// <summary>
    /// Sends the request to the upstream API. The request URI is relative to the upstream base URL,
    /// e.g. "v2/stocks/bars?symbols=AAPL". The caller owns (and disposes) the returned response.
    /// </summary>
    protected abstract Task<HttpResponseMessage> SendUpstreamAsync(HttpRequestMessage request, CancellationToken ct);

    /// <summary>Forwards the current request to the upstream path that mirrors this route.</summary>
    protected Task<IActionResult> Forward() => Forward(onSuccess: null);

    /// <summary>
    /// Forwards the current request, and on a successful (2xx) upstream response hands the buffered body to
    /// <paramref name="onSuccess"/> before replying. The callback returns null to pass the upstream response
    /// through unchanged, or a result (e.g. a problem) to send instead. Upstream errors never reach the callback.
    /// </summary>
    protected async Task<IActionResult> Forward(Func<byte[], CancellationToken, Task<IActionResult?>>? onSuccess)
    {
        var ct = HttpContext.RequestAborted;

        // ToUriComponent keeps path values (e.g. "BTC%2FUSD") encoded exactly as received.
        var path = Request.Path.ToUriComponent();
        if (!path.StartsWith(RoutePrefix, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Proxied routes must be under '{RoutePrefix}' (got '{path}').");

        var upstreamUri = path[RoutePrefix.Length..] + Request.QueryString.ToUriComponent();
        var method = new HttpMethod(Request.Method);

        using var upstreamRequest = new HttpRequestMessage(method, upstreamUri);

        foreach (var name in ForwardedRequestHeaders)
        {
            if (Request.Headers.TryGetValue(name, out var values))
                upstreamRequest.Headers.TryAddWithoutValidation(name, values.ToArray());
        }

        if (Request.ContentLength > 0 || Request.Headers.TransferEncoding.Count > 0)
        {
            using var buffer = new MemoryStream();
            await Request.Body.CopyToAsync(buffer, ct);
            if (buffer.Length > 0)
            {
                var content = new ByteArrayContent(buffer.ToArray());
                content.Headers.ContentType = MediaTypeHeaderValue.TryParse(Request.ContentType, out var ctHeader)
                    ? ctHeader
                    : new MediaTypeHeaderValue("application/json");
                upstreamRequest.Content = content;
            }
        }

        HttpResponseMessage response;
        try
        {
            response = await SendUpstreamAsync(upstreamRequest, ct);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            _logger.LogWarning("{Upstream} timed out: {Method} {Path}", UpstreamName, method, path);
            return ApiProblem.Result(HttpContext, StatusCodes.Status504GatewayTimeout, ErrorCodes.UpstreamTimeout);
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "{Upstream} request failed: {Method} {Path}", UpstreamName, method, path);
            return ApiProblem.Result(HttpContext, StatusCodes.Status502BadGateway, ErrorCodes.UpstreamUnavailable);
        }

        if ((int)response.StatusCode >= 400)
        {
            using (response)
                return await UpstreamError(response, method, path, ct);
        }

        if (onSuccess != null && (int)response.StatusCode is >= 200 and < 300)
        {
            byte[] body;
            try
            {
                body = await response.Content.ReadAsByteArrayAsync(ct);
            }
            catch (Exception ex) when (ex is IOException or HttpRequestException)
            {
                response.Dispose();
                _logger.LogError(ex, "Failed reading {Upstream} response for {Method} {Path}", UpstreamName, method, path);
                return ApiProblem.Result(HttpContext, StatusCodes.Status502BadGateway, ErrorCodes.UpstreamUnavailable);
            }

            IActionResult? replacement;
            try
            {
                replacement = await onSuccess(body, ct);
            }
            catch
            {
                response.Dispose();
                throw;
            }

            if (replacement != null)
            {
                response.Dispose();
                return replacement;
            }

            // The original content stream is consumed: send the buffered bytes with the same content headers.
            var buffered = new ByteArrayContent(body);
            foreach (var header in response.Content.Headers)
                buffered.Headers.TryAddWithoutValidation(header.Key, header.Value);
            response.Content.Dispose();
            response.Content = buffered;
        }

        return new UpstreamResponseResult(response, ForwardedResponseHeaders, UpstreamName, _logger);
    }

    /// <summary>
    /// Converts an Alpaca error response into our problem-details shape, carrying Alpaca's error through:
    /// <c>detail</c> and <c>brokerMessage</c> are Alpaca's message, plus <c>brokerCode</c>, <c>brokerStatus</c> and
    /// <c>brokerRequestId</c>. The status is Alpaca's, except 401/403 (our Alpaca credentials were rejected, not the
    /// caller's token) which become 502 so clients don't mistake them for their own session expiring.
    /// </summary>
    private async Task<IActionResult> UpstreamError(HttpResponseMessage response, HttpMethod method, string path, CancellationToken ct)
    {
        CopyHeaders(response, Response, ForwardedResponseHeaders);

        var status = (int)response.StatusCode;
        var body = await ReadErrorBody(response, ct);
        var (brokerCode, brokerMessage) = ParseAlpacaError(body);
        var brokerRequestId = response.Headers.TryGetValues("X-Request-ID", out var ids) ? ids.FirstOrDefault() : null;

        var credentialsRejected = status is 401 or 403;
        if (status >= 500 || credentialsRejected)
        {
            _logger.LogError(
                "{Upstream} returned {Status} for {Method} {Path} (brokerRequestId {BrokerRequestId}, code {BrokerCode}): {BrokerMessage}",
                UpstreamName, status, method, path, brokerRequestId, brokerCode, brokerMessage ?? Truncate(body, 1024));
        }
        else
        {
            _logger.LogInformation(
                "{Upstream} rejected {Method} {Path} with {Status} (brokerRequestId {BrokerRequestId}, code {BrokerCode}): {BrokerMessage}",
                UpstreamName, method, path, status, brokerRequestId, brokerCode, brokerMessage ?? Truncate(body, 1024));
        }

        var (clientStatus, errorCode) = credentialsRejected ? (StatusCodes.Status502BadGateway, ErrorCodes.UpstreamError)
            : status >= 500 ? (status, ErrorCodes.UpstreamError)
            : (status, ErrorCodes.FromStatus(status));

        // Only Alpaca's parsed JSON message is passed on; a non-JSON body (e.g. an HTML error page) is logged only.
        return ApiProblem.Result(HttpContext, clientStatus, errorCode,
            new Dictionary<string, object?>
            {
                ["brokerStatus"] = status,
                ["brokerCode"] = brokerCode,
                ["brokerMessage"] = brokerMessage,
                ["brokerRequestId"] = brokerRequestId,
            },
            detail: brokerMessage);
    }

    private static async Task<string> ReadErrorBody(HttpResponseMessage response, CancellationToken ct)
    {
        try
        {
            await using var stream = await response.Content.ReadAsStreamAsync(ct);
            var buffer = new byte[MaxErrorBodyBytes];
            var total = 0;
            int read;
            while (total < buffer.Length && (read = await stream.ReadAsync(buffer.AsMemory(total), ct)) > 0)
                total += read;
            return Encoding.UTF8.GetString(buffer, 0, total);
        }
        catch (Exception ex) when (ex is IOException or HttpRequestException)
        {
            return "";
        }
    }

    /// <summary>Alpaca errors look like <c>{"code": 40010001, "message": "..."}</c>; anything else yields nulls.</summary>
    public static (long? Code, string? Message) ParseAlpacaError(string body)
    {
        if (string.IsNullOrWhiteSpace(body)) return (null, null);
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return (null, null);

            long? code = null;
            if (doc.RootElement.TryGetProperty("code", out var c))
            {
                if (c.ValueKind == JsonValueKind.Number && c.TryGetInt64(out var n)) code = n;
                else if (c.ValueKind == JsonValueKind.String && long.TryParse(c.GetString(), out n)) code = n;
            }

            string? message = doc.RootElement.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String
                ? m.GetString()
                : null;

            return (code, string.IsNullOrWhiteSpace(message) ? null : message);
        }
        catch (JsonException)
        {
            return (null, null);
        }
    }

    private static string Truncate(string value, int max) => value.Length <= max ? value : value[..max] + "…";

    private static void CopyHeaders(HttpResponseMessage from, HttpResponse to, string[] names)
    {
        foreach (var name in names)
        {
            if (from.Headers.TryGetValues(name, out var values) ||
                from.Content.Headers.TryGetValues(name, out values))
            {
                to.Headers[name] = values.ToArray();
            }
        }
    }

    /// <summary>Streams an upstream response back to the caller and disposes it.</summary>
    private sealed class UpstreamResponseResult : IActionResult
    {
        private readonly HttpResponseMessage _response;
        private readonly string[] _headers;
        private readonly string _upstreamName;
        private readonly ILogger _logger;

        public UpstreamResponseResult(HttpResponseMessage response, string[] headers, string upstreamName, ILogger logger)
        {
            _response = response;
            _headers = headers;
            _upstreamName = upstreamName;
            _logger = logger;
        }

        public async Task ExecuteResultAsync(ActionContext context)
        {
            using (_response)
            {
                var http = context.HttpContext.Response;
                var ct = context.HttpContext.RequestAborted;
                http.StatusCode = (int)_response.StatusCode;

                CopyHeaders(_response, http, _headers);

                var contentHeaders = _response.Content.Headers;
                if (contentHeaders.ContentType != null)
                    http.ContentType = contentHeaders.ContentType.ToString();
                if (contentHeaders.ContentDisposition != null)
                    http.Headers.ContentDisposition = contentHeaders.ContentDisposition.ToString();

                if (http.StatusCode is 204 or 304)
                    return;

                try
                {
                    await using var body = await _response.Content.ReadAsStreamAsync(ct);
                    await body.CopyToAsync(http.Body, ct);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    // Caller disconnected; nothing to send.
                }
                catch (Exception ex) when (ex is IOException or HttpRequestException)
                {
                    // Headers are already sent, so the status can't change. Log and abort so the caller sees
                    // a broken response rather than a silently truncated "success".
                    _logger.LogError(ex, "Failed while streaming {Upstream} response for {Method} {Path}",
                        _upstreamName, context.HttpContext.Request.Method, context.HttpContext.Request.Path.Value);
                    context.HttpContext.Abort();
                }
            }
        }
    }
}
