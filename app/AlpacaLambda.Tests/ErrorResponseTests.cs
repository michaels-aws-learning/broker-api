using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Amazon.Lambda.APIGatewayEvents;
using Amazon.Lambda.TestUtilities;
using AlpacaLambda.Alpaca;
using Mallient.Common.Errors;
using Microsoft.Extensions.Options;
using Xunit;

namespace AlpacaLambda.Tests;

/// <summary>End-to-end checks (through the real Lambda + ASP.NET Core pipeline) that errors share one shape.</summary>
public class ErrorResponseTests
{
    private const string AccountPath = "/api/v1/accounts/2f6b1a64-6f7e-4a4c-9c1b-0d2b8c1e5a11";

    private static async Task<(APIGatewayProxyResponse response, JsonElement problem)> Send(
        string method, string path, IDictionary<string, string>? headers = null)
    {
        var function = new LambdaEntryPoint();
        var request = new APIGatewayProxyRequest
        {
            HttpMethod = method,
            Path = path,
            Resource = "/{proxy+}",
            Headers = headers ?? new Dictionary<string, string>(),
            RequestContext = new APIGatewayProxyRequest.ProxyRequestContext { RequestId = "test-request", Stage = "test" },
        };
        var context = new TestLambdaContext { AwsRequestId = "aws-req-123" };

        var response = await function.FunctionHandlerAsync(request, context);
        var problem = JsonDocument.Parse(response.Body).RootElement.Clone();
        return (response, problem);
    }

    private static void AssertProblem(APIGatewayProxyResponse response, JsonElement problem, int status, string errorCode)
    {
        Assert.Equal(status, response.StatusCode);
        Assert.StartsWith("application/problem+json", response.MultiValueHeaders["Content-Type"][0]);
        Assert.Equal(status, problem.GetProperty("status").GetInt32());
        Assert.Equal(errorCode, problem.GetProperty("errorCode").GetString());
        Assert.False(string.IsNullOrEmpty(problem.GetProperty("title").GetString()));
        Assert.Equal(ErrorCodes.Message(errorCode), problem.GetProperty("detail").GetString());
        Assert.False(string.IsNullOrEmpty(problem.GetProperty("traceId").GetString()));
        Assert.Equal("aws-req-123", problem.GetProperty("requestId").GetString());
    }

    [Fact]
    public async Task MissingTokenReturns401Problem()
    {
        var (response, problem) = await Send("GET", AccountPath);

        AssertProblem(response, problem, 401, ErrorCodes.Unauthorized);
        Assert.Equal(AccountPath, problem.GetProperty("instance").GetString());
        Assert.Equal("Bearer", response.MultiValueHeaders["WWW-Authenticate"][0]);
    }

    [Fact]
    public async Task MalformedTokenReturns401InvalidTokenProblem()
    {
        var (response, problem) = await Send("GET", AccountPath,
            new Dictionary<string, string> { ["Authorization"] = "Bearer not-a-jwt" });

        AssertProblem(response, problem, 401, ErrorCodes.InvalidToken);
    }

    [Fact]
    public async Task EncryptedAuth0TokenReturns401WithDescription()
    {
        // Shape of the opaque token Auth0 issues when no audience is requested: JWE, alg "dir", empty key segment.
        const string jwe = "eyJhbGciOiJkaXIiLCJlbmMiOiJBMjU2R0NNIiwiaXNzIjoiaHR0cHM6Ly9leGFtcGxlLmF1dGgwLmNvbS8ifQ..aXY.Y2lwaGVy.dGFn";

        var (response, problem) = await Send("GET", AccountPath,
            new Dictionary<string, string> { ["Authorization"] = "Bearer " + jwe });

        AssertProblem(response, problem, 401, ErrorCodes.InvalidToken);
        var challenge = response.MultiValueHeaders["WWW-Authenticate"][0];
        Assert.Contains("error=\"invalid_token\"", challenge);
        Assert.Contains("error_description=\"The access token is encrypted (JWE).", challenge);
    }

    [Fact]
    public async Task UnknownRouteReturns404Problem()
    {
        var (response, problem) = await Send("GET", "/api/does/not/exist");

        AssertProblem(response, problem, 404, ErrorCodes.NotFound);
    }

    [Theory]
    [InlineData(typeof(InvalidOperationException), 500, ErrorCodes.InternalError)]
    [InlineData(typeof(UpstreamConfigurationException), 503, ErrorCodes.ServiceUnavailable)]
    public async Task UnhandledExceptionReturnsGenericProblemWithoutDetails(Type exceptionType, int status, string errorCode)
    {
        var services = new ServiceCollection()
            .AddLogging()
            .AddProblemDetails(o => o.CustomizeProblemDetails = ApiProblem.Customize)
            .BuildServiceProvider();
        var http = new DefaultHttpContext { RequestServices = services };
        http.Request.Path = AccountPath;
        var body = new MemoryStream();
        http.Response.Body = body;

        var exception = (Exception)Activator.CreateInstance(exceptionType, "secret connection string Password=hunter2", null)!;
        var handler = new GlobalExceptionHandler(
            services.GetRequiredService<IProblemDetailsService>(), NullLogger<GlobalExceptionHandler>.Instance);

        Assert.True(await handler.TryHandleAsync(http, exception, default));

        var json = Encoding.UTF8.GetString(body.ToArray());
        Assert.DoesNotContain("hunter2", json);
        Assert.DoesNotContain(exceptionType.Name, json);
        var problem = JsonDocument.Parse(json).RootElement;
        Assert.Equal(status, http.Response.StatusCode);
        Assert.Equal(errorCode, problem.GetProperty("errorCode").GetString());
        Assert.Equal(ErrorCodes.Message(errorCode), problem.GetProperty("detail").GetString());
    }

    [Fact]
    public async Task MissingCredentialsThrowConfigurationException()
    {
        var provider = new AlpacaCredentialsProvider(Options.Create(new AlpacaBrokerOptions()));

        await Assert.ThrowsAsync<UpstreamConfigurationException>(() => provider.GetAsync().AsTask());
    }
}
