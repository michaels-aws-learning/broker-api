using System.Net;
using System.Net.Http.Headers;
using AlpacaLambda.Alpaca;
using Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AlpacaLambda.Controllers;

/// <summary>
/// Base for controllers that expose Alpaca Broker API operations.
///
/// Every route is declared explicitly on a derived controller as "api/" + the exact Alpaca path, which
/// makes the route table an allowlist: only Broker API operations we have chosen to expose are reachable.
/// The incoming path (minus the "api" prefix), query string, JSON body and selected headers are forwarded
/// as-is, and Alpaca's status code, body and relevant headers are returned unchanged.
/// </summary>
[ApiController]
[TokenAuthorize]
[Route("api")]
public abstract class BrokerControllerBase : ControllerBase
{
    private const string RoutePrefix = "/api/";

    /// <summary>Request headers passed through to Alpaca.</summary>
    private static readonly string[] ForwardedRequestHeaders = { "Idempotency-Key", "Accept" };

    /// <summary>Response headers passed back from Alpaca.</summary>
    private static readonly string[] ForwardedResponseHeaders = { "Location", "X-Request-ID", "X-RateLimit-Limit", "X-RateLimit-Remaining", "X-RateLimit-Reset" };

    private readonly IAlpacaBrokerClient _client;
    private readonly ILogger _logger;

    protected BrokerControllerBase(IAlpacaBrokerClient client, ILogger logger)
    {
        _client = client;
        _logger = logger;
    }

    /// <summary>Forwards the current request to the Broker API path that mirrors this route.</summary>
    protected async Task<IActionResult> Forward()
    {
        var ct = HttpContext.RequestAborted;

        // ToUriComponent keeps path values (e.g. "BTC%2FUSD") encoded exactly as received.
        var path = Request.Path.ToUriComponent();
        if (!path.StartsWith(RoutePrefix, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException($"Broker routes must be under '{RoutePrefix}' (got '{path}').");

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
            response = await _client.SendAsync(upstreamRequest, ct);
        }
        catch (TaskCanceledException) when (!ct.IsCancellationRequested)
        {
            _logger.LogWarning("Alpaca Broker API timed out: {Method} {Path}", method, path);
            return Problem(statusCode: (int)HttpStatusCode.GatewayTimeout, title: "Alpaca Broker API timed out.");
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Alpaca Broker API request failed: {Method} {Path}", method, path);
            return Problem(statusCode: (int)HttpStatusCode.BadGateway, title: "Alpaca Broker API is unreachable.");
        }

        if ((int)response.StatusCode >= 500)
            _logger.LogWarning("Alpaca Broker API returned {Status} for {Method} {Path}", (int)response.StatusCode, method, path);

        return new UpstreamResponseResult(response, ForwardedResponseHeaders);
    }

    /// <summary>Streams an upstream response back to the caller and disposes it.</summary>
    private sealed class UpstreamResponseResult : IActionResult
    {
        private readonly HttpResponseMessage _response;
        private readonly string[] _headers;

        public UpstreamResponseResult(HttpResponseMessage response, string[] headers)
        {
            _response = response;
            _headers = headers;
        }

        public async Task ExecuteResultAsync(ActionContext context)
        {
            using (_response)
            {
                var http = context.HttpContext.Response;
                http.StatusCode = (int)_response.StatusCode;

                foreach (var name in _headers)
                {
                    if (_response.Headers.TryGetValues(name, out var values) ||
                        _response.Content.Headers.TryGetValues(name, out values))
                    {
                        http.Headers[name] = values.ToArray();
                    }
                }

                var contentHeaders = _response.Content.Headers;
                if (contentHeaders.ContentType != null)
                    http.ContentType = contentHeaders.ContentType.ToString();
                if (contentHeaders.ContentDisposition != null)
                    http.Headers.ContentDisposition = contentHeaders.ContentDisposition.ToString();

                if (http.StatusCode is 204 or 304)
                    return;

                await using var body = await _response.Content.ReadAsStreamAsync(context.HttpContext.RequestAborted);
                await body.CopyToAsync(http.Body, context.HttpContext.RequestAborted);
            }
        }
    }
}
