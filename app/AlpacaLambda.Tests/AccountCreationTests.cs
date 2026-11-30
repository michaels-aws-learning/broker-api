using System.Net;
using System.Security.Claims;
using System.Text;
using AlpacaLambda.Alpaca;
using AlpacaLambda.Auth0;
using AlpacaLambda.Controllers;
using Mallient.Common.Authorization;
using Mallient.Common.Errors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace AlpacaLambda.Tests;

/// <summary>POST /api/v1/accounts creates the Alpaca account and links it to the caller's Auth0 user.</summary>
public class AccountCreationTests
{
    private const string UserId = "auth0|user-1";
    private const string AlpacaBody =
        "{\"id\":\"2f6b1a64-6f7e-4a4c-9c1b-0d2b8c1e5a11\",\"account_number\":\"901234567\",\"status\":\"SUBMITTED\"}";

    private sealed class FakeBrokerClient(Func<HttpResponseMessage> respond) : IAlpacaBrokerClient
    {
        public int Calls { get; private set; }

        public Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct = default)
        {
            Calls++;
            return Task.FromResult(respond());
        }
    }

    private sealed class FakeUserStore : IAuth0UserStore
    {
        public string? ExistingAccountId { get; init; }
        public Exception? ReadError { get; init; }
        public Exception? LinkError { get; init; }
        public (string UserId, string AccountId, string? AccountNumber)? Linked { get; private set; }

        public Task<string?> GetAlpacaAccountIdAsync(string userId, CancellationToken ct) =>
            ReadError != null ? Task.FromException<string?>(ReadError) : Task.FromResult(ExistingAccountId);

        public Task LinkAlpacaAccountAsync(string userId, string accountId, string? accountNumber, CancellationToken ct)
        {
            if (LinkError != null) return Task.FromException(LinkError);
            Linked = (userId, accountId, accountNumber);
            return Task.CompletedTask;
        }
    }

    private static HttpResponseMessage Alpaca(HttpStatusCode status, string body) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private static async Task<(int Status, string Body, string? ErrorCode)> Create(
        FakeBrokerClient broker, FakeUserStore users, string? userId = UserId)
    {
        var http = new DefaultHttpContext();
        http.Request.Method = "POST";
        http.Request.Path = "/api/v1/accounts";
        var request = Encoding.UTF8.GetBytes("{\"contact\":{}}");
        http.Request.Body = new MemoryStream(request);
        http.Request.ContentLength = request.Length;
        http.Request.ContentType = "application/json";
        if (userId != null)
            http.User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim(ClaimTypes.NameIdentifier, userId) }, "test"));
        var responseBody = new MemoryStream();
        http.Response.Body = responseBody;

        var controller = new AccountsController(broker, users, NullLogger<AccountsController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = http }
        };

        var result = await controller.CreateAccount();
        if (result is ObjectResult { Value: ProblemDetails problem } objectResult)
            return (objectResult.StatusCode ?? 0, "", problem.Extensions["errorCode"] as string);

        await result.ExecuteResultAsync(new ActionContext(http, new RouteData(), new ActionDescriptor()));
        return (http.Response.StatusCode, Encoding.UTF8.GetString(responseBody.ToArray()), null);
    }

    [Fact]
    public async Task CreatesAccountLinksItAndReturnsAlpacasResponse()
    {
        var users = new FakeUserStore();
        var (status, body, _) = await Create(new FakeBrokerClient(() => Alpaca(HttpStatusCode.OK, AlpacaBody)), users);

        Assert.Equal(200, status);
        Assert.Equal(AlpacaBody, body);
        Assert.Equal((UserId, "2f6b1a64-6f7e-4a4c-9c1b-0d2b8c1e5a11", (string?)"901234567"), users.Linked);
    }

    [Fact]
    public async Task UserWithAnAccountGets409AndAlpacaIsNotCalled()
    {
        var broker = new FakeBrokerClient(() => Alpaca(HttpStatusCode.OK, AlpacaBody));
        var (status, _, code) = await Create(broker, new FakeUserStore { ExistingAccountId = "existing" });

        Assert.Equal(409, status);
        Assert.Equal(ErrorCodes.AccountAlreadyExists, code);
        Assert.Equal(0, broker.Calls);
    }

    [Fact]
    public async Task Auth0ReadFailureGets503AndAlpacaIsNotCalled()
    {
        var broker = new FakeBrokerClient(() => Alpaca(HttpStatusCode.OK, AlpacaBody));
        var (status, _, code) = await Create(broker, new FakeUserStore { ReadError = new HttpRequestException("down") });

        Assert.Equal(503, status);
        Assert.Equal(ErrorCodes.AuthServiceUnavailable, code);
        Assert.Equal(0, broker.Calls);
    }

    [Fact]
    public async Task AlpacaRejectionIsReturnedAndNothingIsLinked()
    {
        var users = new FakeUserStore();
        var (status, _, code) = await Create(
            new FakeBrokerClient(() => Alpaca(HttpStatusCode.Conflict, "{\"code\":40910000,\"message\":\"email exists\"}")), users);

        Assert.Equal(409, status);
        Assert.Equal(ErrorCodes.Conflict, code);
        Assert.Null(users.Linked);
    }

    [Fact]
    public async Task LinkFailureAfterCreationGets502AccountLinkFailed()
    {
        var (status, _, code) = await Create(
            new FakeBrokerClient(() => Alpaca(HttpStatusCode.OK, AlpacaBody)),
            new FakeUserStore { LinkError = new HttpRequestException("auth0 down") });

        Assert.Equal(502, status);
        Assert.Equal(ErrorCodes.AccountLinkFailed, code);
    }

    [Fact]
    public async Task ResponseWithoutAnIdGets502AccountLinkFailed()
    {
        var users = new FakeUserStore();
        var (status, _, code) = await Create(new FakeBrokerClient(() => Alpaca(HttpStatusCode.OK, "{\"status\":\"SUBMITTED\"}")), users);

        Assert.Equal(502, status);
        Assert.Equal(ErrorCodes.AccountLinkFailed, code);
        Assert.Null(users.Linked);
    }

    [Fact]
    public async Task CallerWithoutAUserIdGets401()
    {
        var broker = new FakeBrokerClient(() => Alpaca(HttpStatusCode.OK, AlpacaBody));
        var (status, _, _) = await Create(broker, new FakeUserStore(), userId: null);

        Assert.Equal(401, status);
        Assert.Equal(0, broker.Calls);
    }
}

public class Auth0RegistrationTests
{
    [Fact]
    public void AccountsControllerResolvesFromTheRealContainerWithoutAuthority()
    {
        var configuration = new ConfigurationBuilder().Build();
        var services = new ServiceCollection()
            .AddLogging()
            .AddAlpacaBroker(configuration)
            .AddAuth0Management(configuration);
        using var provider = services.BuildServiceProvider();

        var controller = ActivatorUtilities.CreateInstance<AccountsController>(provider);
        Assert.NotNull(controller);

        var domain = provider.GetRequiredService<IOptions<Auth0ManagementOptions>>().Value.Domain;
        Assert.Equal(new Uri(new TokenAuthorizeAttribute().Authority).Host, domain);
    }
}
