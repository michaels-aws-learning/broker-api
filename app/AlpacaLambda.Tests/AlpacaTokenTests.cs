using System.Net;
using System.Text;
using AlpacaLambda.Alpaca;
using Mallient.Common.Errors;
using Microsoft.Extensions.Options;
using Xunit;

namespace AlpacaLambda.Tests;

public class AlpacaTokenTests
{
    private static readonly AlpacaBrokerOptions Options_ = new() { ClientId = "client-id", ClientSecret = "client-secret" };

    /// <summary>Fake auth server: records each form post and answers from a queue.</summary>
    private sealed class FakeAuthServer : HttpMessageHandler
    {
        private readonly Queue<(HttpStatusCode Status, string Body)> _responses = new();
        public List<Dictionary<string, string>> Requests { get; } = new();
        public List<Uri> Urls { get; } = new();

        public FakeAuthServer Respond(HttpStatusCode status, string body)
        {
            _responses.Enqueue((status, body));
            return this;
        }

        public FakeAuthServer Token(string access, int expiresIn = 900, string? refresh = null)
            => Respond(HttpStatusCode.OK,
                $$"""{"access_token":"{{access}}","expires_in":{{expiresIn}},"token_type":"Bearer"{{(refresh == null ? "" : $",\"refresh_token\":\"{refresh}\"")}}}""");

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Urls.Add(request.RequestUri!);
            var form = await request.Content!.ReadAsStringAsync(ct);
            Requests.Add(form.Split('&').Select(p => p.Split('=')).ToDictionary(p => p[0], p => Uri.UnescapeDataString(p[1])));
            var (status, body) = _responses.Dequeue();
            return new HttpResponseMessage(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    private sealed class FakeFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => new(handler, disposeHandler: false);
    }

    private sealed class FakeTime : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static AlpacaTokenProvider Provider(FakeAuthServer server, FakeTime? time = null)
    {
        var options = Options.Create(Options_);
        return new AlpacaTokenProvider(new AlpacaCredentialsProvider(options), new FakeFactory(server), options, time: time);
    }

    [Fact]
    public async Task IssuesClientCredentialsTokenAndCachesIt()
    {
        var server = new FakeAuthServer().Token("access-1");
        var provider = Provider(server);

        Assert.Equal("access-1", await provider.GetAccessTokenAsync());
        Assert.Equal("access-1", await provider.GetAccessTokenAsync());

        var request = Assert.Single(server.Requests);
        Assert.Equal("client_credentials", request["grant_type"]);
        Assert.Equal("client-id", request["client_id"]);
        Assert.Equal("client-secret", request["client_secret"]);
        Assert.Equal("https://authx.sandbox.alpaca.markets/v1/oauth2/token", server.Urls[0].ToString());
    }

    [Fact]
    public async Task RenewsWithRefreshTokenShortlyBeforeExpiry()
    {
        var time = new FakeTime();
        var server = new FakeAuthServer().Token("access-1", 900, "refresh-1").Token("access-2", 900, "refresh-2");
        var provider = Provider(server, time);

        await provider.GetAccessTokenAsync();
        time.Now += TimeSpan.FromSeconds(830); // still outside the 60s renewal window
        Assert.Equal("access-1", await provider.GetAccessTokenAsync());

        time.Now += TimeSpan.FromSeconds(20); // 50s left: renew
        Assert.Equal("access-2", await provider.GetAccessTokenAsync());

        Assert.Equal(2, server.Requests.Count);
        Assert.Equal("refresh_token", server.Requests[1]["grant_type"]);
        Assert.Equal("refresh-1", server.Requests[1]["refresh_token"]);
    }

    [Fact]
    public async Task FallsBackToClientCredentialsWhenRefreshIsRejected()
    {
        var time = new FakeTime();
        var server = new FakeAuthServer()
            .Token("access-1", 900, "refresh-1")
            .Respond(HttpStatusCode.BadRequest, """{"error":"invalid_grant"}""")
            .Token("access-2");
        var provider = Provider(server, time);

        await provider.GetAccessTokenAsync();
        time.Now += TimeSpan.FromSeconds(900);

        Assert.Equal("access-2", await provider.GetAccessTokenAsync());
        Assert.Equal(["client_credentials", "refresh_token", "client_credentials"], server.Requests.Select(r => r["grant_type"]));
    }

    [Fact]
    public async Task RejectedClientCredentialsAreAConfigurationError()
    {
        var server = new FakeAuthServer().Respond(HttpStatusCode.Unauthorized, """{"error":"invalid_client"}""");

        var ex = await Assert.ThrowsAsync<UpstreamConfigurationException>(() => Provider(server).GetAccessTokenAsync().AsTask());
        Assert.Contains("invalid_client", ex.Message);
    }

    [Fact]
    public async Task AuthServerOutageIsAnUpstreamError()
    {
        var server = new FakeAuthServer().Respond(HttpStatusCode.ServiceUnavailable, """{"error":"temporarily_unavailable"}""");

        await Assert.ThrowsAsync<HttpRequestException>(() => Provider(server).GetAccessTokenAsync().AsTask());
    }

    [Fact]
    public async Task HandlerSendsBearerTokenAndRetriesOnceAfter401()
    {
        var server = new FakeAuthServer().Token("stale").Token("fresh");
        var broker = new FakeBroker(HttpStatusCode.Unauthorized, HttpStatusCode.OK);
        using var invoker = new HttpMessageInvoker(new AlpacaAuthHandler(Provider(server)) { InnerHandler = broker });

        var response = await invoker.SendAsync(new HttpRequestMessage(HttpMethod.Get, "https://example.test/v1/clock"), default);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(["Bearer stale", "Bearer fresh"], broker.Authorizations);
    }

    [Fact]
    public async Task HandlerDoesNotResendARequestBodyAfter401()
    {
        var server = new FakeAuthServer().Token("stale");
        var broker = new FakeBroker(HttpStatusCode.Unauthorized);
        using var invoker = new HttpMessageInvoker(new AlpacaAuthHandler(Provider(server)) { InnerHandler = broker });

        var request = new HttpRequestMessage(HttpMethod.Post, "https://example.test/v1/accounts") { Content = new StringContent("{}") };
        var response = await invoker.SendAsync(request, default);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Single(broker.Authorizations);
    }

    private sealed class FakeBroker(params HttpStatusCode[] statuses) : HttpMessageHandler
    {
        private int _call;
        public List<string> Authorizations { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            Authorizations.Add(request.Headers.Authorization!.ToString());
            return Task.FromResult(new HttpResponseMessage(statuses[_call++]));
        }
    }
}
