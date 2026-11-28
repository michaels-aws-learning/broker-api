using System.Net;
using System.Net.Http.Headers;
using System.Text;
using AlpacaLambda.Alpaca;
using AlpacaLambda.Controllers;
using AlpacaLambda.Errors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace AlpacaLambda.Tests;

public class BrokerForwardingTests
{
    private sealed class FakeBrokerClient : IAlpacaBrokerClient
    {
        private readonly Func<HttpResponseMessage> _respond;
        public HttpRequestMessage? Request { get; private set; }
        public string? RequestBody { get; private set; }

        public FakeBrokerClient(Func<HttpResponseMessage> respond) => _respond = respond;

        public async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct = default)
        {
            Request = request;
            if (request.Content != null)
                RequestBody = await request.Content.ReadAsStringAsync(ct);
            return _respond();
        }
    }

    private static async Task<(HttpResponse response, string body)> Invoke(
        FakeBrokerClient client, string method, string path, string query = "", string? body = null,
        Action<HttpRequest>? configure = null, Func<TradingController, Task<IActionResult>>? action = null)
    {
        var http = new DefaultHttpContext();
        http.Request.Method = method;
        http.Request.Path = path;
        http.Request.QueryString = new QueryString(query);
        if (body != null)
        {
            var bytes = Encoding.UTF8.GetBytes(body);
            http.Request.Body = new MemoryStream(bytes);
            http.Request.ContentLength = bytes.Length;
            http.Request.ContentType = "application/json";
        }
        configure?.Invoke(http.Request);
        var responseBody = new MemoryStream();
        http.Response.Body = responseBody;

        var controller = new TradingController(client, NullLogger<TradingController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = http }
        };

        var result = await (action ?? (c => c.CreateOrder()))(controller);
        if (result is ObjectResult problem)
        {
            // Problem responses need the MVC formatter pipeline; checking the status is enough here.
            http.Response.StatusCode = problem.StatusCode ?? 200;
            return (http.Response, "");
        }
        await result.ExecuteResultAsync(new ActionContext(http, new RouteData(), new ActionDescriptor()));

        return (http.Response, Encoding.UTF8.GetString(responseBody.ToArray()));
    }

    [Fact]
    public async Task ForwardsPathQueryBodyAndIdempotencyKey()
    {
        var client = new FakeBrokerClient(() => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent("{\"id\":\"o1\"}", Encoding.UTF8, "application/json")
        });

        var (response, body) = await Invoke(client, "POST", "/api/v1/trading/accounts/abc-123/orders",
            "?foo=bar%20baz", "{\"symbol\":\"AAPL\"}",
            r => { r.Headers["Idempotency-Key"] = "key-1"; r.Headers.Authorization = "Bearer caller-token"; });

        Assert.Equal(HttpMethod.Post, client.Request!.Method);
        Assert.Equal("v1/trading/accounts/abc-123/orders?foo=bar%20baz", client.Request.RequestUri!.OriginalString);
        Assert.Equal("{\"symbol\":\"AAPL\"}", client.RequestBody);
        Assert.Equal("application/json", client.Request.Content!.Headers.ContentType!.MediaType);
        Assert.Equal("key-1", client.Request.Headers.GetValues("Idempotency-Key").Single());
        // Our caller's bearer token must never be sent to Alpaca.
        Assert.Null(client.Request.Headers.Authorization);

        Assert.Equal(200, response.StatusCode);
        Assert.StartsWith("application/json", response.ContentType);
        Assert.Equal("{\"id\":\"o1\"}", body);
    }

    private static async Task<ProblemDetails> InvokeForProblem(FakeBrokerClient client)
    {
        var http = new DefaultHttpContext();
        http.Request.Method = "POST";
        http.Request.Path = "/api/v1/trading/accounts/abc/orders";
        var controller = new TradingController(client, NullLogger<TradingController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = http }
        };

        var result = Assert.IsType<ObjectResult>(await controller.CreateOrder());
        var problem = Assert.IsAssignableFrom<ProblemDetails>(result.Value);
        Assert.Equal(result.StatusCode, problem.Status);
        Assert.Contains("application/problem+json", result.ContentTypes);
        return problem;
    }

    private static HttpResponseMessage AlpacaError(int status, string body)
    {
        var r = new HttpResponseMessage((HttpStatusCode)status)
        {
            Content = new StringContent(body, Encoding.UTF8, "application/json")
        };
        r.Headers.Add("X-Request-ID", "alpaca-req-1");
        return r;
    }

    [Fact]
    public async Task UpstreamClientErrorBecomesGenericProblemWithBrokerCode()
    {
        var client = new FakeBrokerClient(() => AlpacaError(422, "{\"code\":42210000,\"message\":\"qty is required\"}"));

        var problem = await InvokeForProblem(client);

        Assert.Equal(422, problem.Status);
        Assert.Equal(ErrorCodes.Message(ErrorCodes.ValidationFailed), problem.Detail);
        Assert.Equal("validation_failed", problem.Extensions["errorCode"]);
        Assert.Equal(42210000L, problem.Extensions["brokerCode"]);
        Assert.False(problem.Extensions.ContainsKey("brokerRequestId"));
    }

    [Theory]
    [InlineData(500)]
    [InlineData(503)]
    [InlineData(401)] // our broker credentials rejected - not the caller's fault
    [InlineData(403)]
    public async Task UpstreamServerOrAuthErrorBecomesGeneric502(int upstreamStatus)
    {
        var client = new FakeBrokerClient(() => AlpacaError(upstreamStatus, "{\"code\":50010000,\"message\":\"internal db failure\"}"));

        var problem = await InvokeForProblem(client);

        Assert.Equal(502, problem.Status);
        Assert.Equal("upstream_error", problem.Extensions["errorCode"]);
        Assert.Equal(ErrorCodes.Message(ErrorCodes.UpstreamError), problem.Detail);
        Assert.False(problem.Extensions.ContainsKey("brokerCode"));
    }

    [Fact]
    public async Task UpstreamErrorWithNonJsonBodyStillBecomesProblem()
    {
        var client = new FakeBrokerClient(() => new HttpResponseMessage(HttpStatusCode.NotFound)
        {
            Content = new StringContent("<html>not found</html>", Encoding.UTF8, "text/html")
        });

        var problem = await InvokeForProblem(client);

        Assert.Equal(404, problem.Status);
        Assert.Equal("not_found", problem.Extensions["errorCode"]);
        Assert.False(string.IsNullOrEmpty(problem.Detail));
    }

    [Fact]
    public async Task UpstreamTimeoutReturns504()
    {
        var client = new FakeBrokerClient(() => throw new TaskCanceledException("timeout"));

        var problem = await InvokeForProblem(client);

        Assert.Equal(504, problem.Status);
        Assert.Equal("upstream_timeout", problem.Extensions["errorCode"]);
    }

    [Fact]
    public async Task PassesThroughRedirectLocation()
    {
        var client = new FakeBrokerClient(() =>
        {
            var r = new HttpResponseMessage(HttpStatusCode.MovedPermanently) { Content = new ByteArrayContent([]) };
            r.Headers.Location = new Uri("https://s3.example.com/doc.pdf?sig=x");
            return r;
        });

        var (response, _) = await Invoke(client, "GET", "/api/v1/trading/accounts/abc/orders", action: c => c.ListOrders());

        Assert.Equal(301, response.StatusCode);
        Assert.Equal("https://s3.example.com/doc.pdf?sig=x", response.Headers.Location.ToString());
    }

    [Fact]
    public async Task GetWithoutBodySendsNoContent()
    {
        var client = new FakeBrokerClient(() => new HttpResponseMessage(HttpStatusCode.NoContent));

        var (response, _) = await Invoke(client, "DELETE", "/api/v1/trading/accounts/abc/orders/o1", action: c => c.CancelOrder());

        Assert.Null(client.Request!.Content);
        Assert.Equal(204, response.StatusCode);
    }

    [Fact]
    public async Task UnreachableUpstreamReturns502()
    {
        var client = new FakeBrokerClient(() => throw new HttpRequestException("boom"));

        var (response, _) = await Invoke(client, "GET", "/api/v1/trading/accounts/abc/orders", action: c => c.ListOrders());

        Assert.Equal(502, response.StatusCode);
    }

    [Fact]
    public async Task AuthHandlerAddsBasicCredentials()
    {
        var options = Options.Create(new AlpacaBrokerOptions { ApiKey = "key", ApiSecret = "secret" });
        var handler = new AlpacaAuthHandler(new AlpacaCredentialsProvider(options))
        {
            InnerHandler = new CaptureHandler()
        };
        using var invoker = new HttpMessageInvoker(handler);

        await invoker.SendAsync(new HttpRequestMessage(HttpMethod.Get, "https://example.test/v1/clock"), default);

        var auth = ((CaptureHandler)handler.InnerHandler).Authorization!;
        Assert.Equal("Basic", auth.Scheme);
        Assert.Equal("key:secret", Encoding.UTF8.GetString(Convert.FromBase64String(auth.Parameter!)));
    }

    private sealed class CaptureHandler : HttpMessageHandler
    {
        public AuthenticationHeaderValue? Authorization { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Authorization = request.Headers.Authorization;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }
}
