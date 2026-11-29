using System.Net;
using System.Net.Http.Headers;
using System.Text;
using Mallient.Common.Errors;
using MarketDataLambda.Alpaca;
using MarketDataLambda.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace MarketDataLambda.Tests;

public class MarketDataForwardingTests
{
    private sealed class FakeClient : IAlpacaMarketDataClient
    {
        private readonly Func<HttpResponseMessage> _respond;
        public HttpRequestMessage? Request { get; private set; }

        public FakeClient(Func<HttpResponseMessage> respond) => _respond = respond;

        public Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct = default)
        {
            Request = request;
            return Task.FromResult(_respond());
        }
    }

    private sealed class FakeCredentials : IAlpacaMarketDataCredentialsProvider
    {
        public ValueTask<AlpacaMarketDataSecrets> GetAsync(CancellationToken ct = default)
            => ValueTask.FromResult(new AlpacaMarketDataSecrets { ApiKeyId = "key-id", ApiSecretKey = "secret-key" });
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Request = request;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }

    private static DefaultHttpContext Context(string path, string query = "", Action<HttpRequest>? configure = null)
    {
        var http = new DefaultHttpContext();
        http.Request.Method = "GET";
        http.Request.Path = path;
        http.Request.QueryString = new QueryString(query);
        configure?.Invoke(http.Request);
        http.Response.Body = new MemoryStream();
        return http;
    }

    private static T Controller<T>(DefaultHttpContext http, IAlpacaMarketDataClient client) where T : ControllerBase
    {
        var controller = (T)Activator.CreateInstance(typeof(T), client, NullLoggerFactory.Instance.CreateLogger<T>())!;
        controller.ControllerContext = new ControllerContext { HttpContext = http };
        return controller;
    }

    private static async Task<string> Execute(DefaultHttpContext http, IActionResult result)
    {
        await result.ExecuteResultAsync(new ActionContext(http, new RouteData(), new ActionDescriptor()));
        return Encoding.UTF8.GetString(((MemoryStream)http.Response.Body).ToArray());
    }

    [Fact]
    public async Task ForwardsPathAndQueryUnchangedAndNeverTheCallerToken()
    {
        var client = new FakeClient(() =>
        {
            var r = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"bars\":[]}", Encoding.UTF8, "application/json")
            };
            r.Headers.Add("X-RateLimit-Remaining", "199");
            return r;
        });
        var http = Context("/api/v3/stocks/euroctp/bars", "?sort=asc&page_size=1000",
            r => r.Headers.Authorization = "Bearer caller-token");

        var body = await Execute(http, await Controller<StocksV3Controller>(http, client).GetBars());

        Assert.Equal(HttpMethod.Get, client.Request!.Method);
        Assert.Equal("v3/stocks/euroctp/bars?sort=asc&page_size=1000", client.Request.RequestUri!.OriginalString);
        Assert.Null(client.Request.Headers.Authorization);
        Assert.Null(client.Request.Content);
        Assert.Equal(200, http.Response.StatusCode);
        Assert.StartsWith("application/json", http.Response.ContentType);
        Assert.Equal("199", http.Response.Headers["X-RateLimit-Remaining"].ToString());
        Assert.Equal("{\"bars\":[]}", body);
    }

    [Fact]
    public async Task ForwardsEndUserIdHeader()
    {
        var client = new FakeClient(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") });
        var http = Context("/api/v2/stocks/auctions", "?symbols=AAPL&feed=sip",
            r => r.Headers["End-User-Id"] = "6f1c3a52-8d4e-4b7a-9c21-3e8f0d4b6a17");

        await Execute(http, await Controller<StocksController>(http, client).GetAuctions());

        Assert.Equal("6f1c3a52-8d4e-4b7a-9c21-3e8f0d4b6a17",
            Assert.Single(client.Request!.Headers.GetValues(MarketDataControllerBase.EndUserIdHeader)));
    }

    [Fact]
    public async Task OmitsEndUserIdWhenNotSent()
    {
        var client = new FakeClient(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") });
        var http = Context("/api/v2/stocks/auctions", "?symbols=AAPL");

        await Execute(http, await Controller<StocksController>(http, client).GetAuctions());

        Assert.False(client.Request!.Headers.Contains(MarketDataControllerBase.EndUserIdHeader));
    }

    [Fact]
    public async Task KeepsEncodedSymbolsInThePath()
    {
        var client = new FakeClient(() => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") });
        var http = Context("/api/v2/stocks/BRK.B/quotes/latest", "?symbols=BTC%2FUSD");

        await Execute(http, await Controller<StocksController>(http, client).GetSymbolLatestQuote());

        Assert.Equal("v2/stocks/BRK.B/quotes/latest?symbols=BTC%2FUSD", client.Request!.RequestUri!.OriginalString);
    }

    [Fact]
    public async Task PassesLogoImageThroughAsBinary()
    {
        var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0xFF };
        var client = new FakeClient(() =>
        {
            var content = new ByteArrayContent(png);
            content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
        });
        var http = Context("/api/v1beta1/logos/AAPL");

        await Execute(http, await Controller<LogosController>(http, client).GetLogo());

        Assert.Equal("image/png", http.Response.ContentType);
        Assert.Equal(png, ((MemoryStream)http.Response.Body).ToArray());
    }

    [Theory]
    [InlineData(401)] // our API keys rejected - not the caller's fault
    [InlineData(403)]
    [InlineData(500)]
    public async Task UpstreamAuthOrServerErrorBecomesGeneric502(int upstreamStatus)
    {
        var client = new FakeClient(() => new HttpResponseMessage((HttpStatusCode)upstreamStatus)
        {
            Content = new StringContent("{\"message\":\"forbidden.\"}", Encoding.UTF8, "application/json")
        });
        var http = Context("/api/v1beta1/news");

        var result = Assert.IsType<ObjectResult>(await Controller<NewsController>(http, client).GetNews());
        var problem = Assert.IsAssignableFrom<ProblemDetails>(result.Value);

        Assert.Equal(502, problem.Status);
        Assert.Equal(ErrorCodes.UpstreamError, problem.Extensions["errorCode"]);
    }

    [Fact]
    public async Task UpstreamClientErrorKeepsStatus()
    {
        var client = new FakeClient(() => new HttpResponseMessage(HttpStatusCode.UnprocessableEntity)
        {
            Content = new StringContent("{\"code\":42210000,\"message\":\"invalid symbol\"}", Encoding.UTF8, "application/json")
        });
        var http = Context("/api/v2/stocks/bars", "?symbols=");

        var result = Assert.IsType<ObjectResult>(await Controller<StocksController>(http, client).GetBars());
        var problem = Assert.IsAssignableFrom<ProblemDetails>(result.Value);

        Assert.Equal(422, problem.Status);
        Assert.Equal(ErrorCodes.ValidationFailed, problem.Extensions["errorCode"]);
        Assert.Equal(42210000L, problem.Extensions["brokerCode"]);
        Assert.Equal(ErrorCodes.Message(ErrorCodes.ValidationFailed), problem.Detail);
    }

    [Fact]
    public async Task AuthHandlerAddsApiKeyHeadersAndStripsAuthorization()
    {
        var inner = new RecordingHandler();
        using var invoker = new HttpMessageInvoker(new AlpacaMarketDataAuthHandler(new FakeCredentials()) { InnerHandler = inner });
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://data.alpaca.markets/v2/stocks/bars");
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", "caller-token");
        request.Headers.TryAddWithoutValidation(AlpacaMarketDataAuthHandler.KeyIdHeader, "spoofed");

        using var _ = await invoker.SendAsync(request, default);

        Assert.Null(inner.Request!.Headers.Authorization);
        Assert.Equal("key-id", inner.Request.Headers.GetValues("APCA-API-KEY-ID").Single());
        Assert.Equal("secret-key", inner.Request.Headers.GetValues("APCA-API-SECRET-KEY").Single());
    }

    [Fact]
    public async Task ConfiguredCredentialsTakePrecedenceOverTheSecret()
    {
        var provider = new AlpacaMarketDataCredentialsProvider(Options.Create(new AlpacaMarketDataOptions
        {
            ApiKeyId = "cfg-id", ApiSecretKey = "cfg-secret", SecretName = "should-not-be-read",
        }));

        var creds = await provider.GetAsync();

        Assert.Equal("cfg-id", creds.ApiKeyId);
        Assert.Equal("cfg-secret", creds.ApiSecretKey);
    }

    [Fact]
    public async Task MissingCredentialsThrowConfigurationException()
    {
        var provider = new AlpacaMarketDataCredentialsProvider(Options.Create(new AlpacaMarketDataOptions()));

        await Assert.ThrowsAsync<UpstreamConfigurationException>(() => provider.GetAsync().AsTask());
    }
}
