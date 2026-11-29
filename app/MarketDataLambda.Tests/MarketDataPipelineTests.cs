using System.Text.Json;
using Amazon.Lambda.APIGatewayEvents;
using Amazon.Lambda.TestUtilities;
using Mallient.Common.Errors;
using Xunit;

namespace MarketDataLambda.Tests;

/// <summary>End-to-end checks through the real Lambda + ASP.NET Core pipeline (no Alpaca call is made).</summary>
public class MarketDataPipelineTests
{
    private static async Task<(APIGatewayProxyResponse response, JsonElement problem)> Send(string path, string? bearer = null)
    {
        var function = new LambdaEntryPoint();
        var request = new APIGatewayProxyRequest
        {
            HttpMethod = "GET",
            Path = path,
            Resource = "/{proxy+}",
            Headers = bearer == null
                ? new Dictionary<string, string>()
                : new Dictionary<string, string> { ["Authorization"] = "Bearer " + bearer },
            RequestContext = new APIGatewayProxyRequest.ProxyRequestContext { RequestId = "test-request", Stage = "test" },
        };

        var response = await function.FunctionHandlerAsync(request, new TestLambdaContext { AwsRequestId = "aws-req-123" });
        return (response, JsonDocument.Parse(response.Body).RootElement.Clone());
    }

    [Fact]
    public async Task MissingTokenReturns401Problem()
    {
        var (response, problem) = await Send("/api/v2/stocks/bars");

        Assert.Equal(401, response.StatusCode);
        Assert.StartsWith("application/problem+json", response.MultiValueHeaders["Content-Type"][0]);
        Assert.Equal(ErrorCodes.Unauthorized, problem.GetProperty("errorCode").GetString());
        Assert.Equal("aws-req-123", problem.GetProperty("requestId").GetString());
    }

    [Fact]
    public async Task EncryptedAuth0TokenReturns401WithDescription()
    {
        var (response, problem) = await Send("/api/v2/stocks/bars",
            bearer: "eyJhbGciOiJkaXIiLCJlbmMiOiJBMjU2R0NNIn0..aXY.Y2lwaGVy.dGFn");

        Assert.Equal(401, response.StatusCode);
        Assert.Equal(ErrorCodes.InvalidToken, problem.GetProperty("errorCode").GetString());
        Assert.Contains("error_description=", response.MultiValueHeaders["WWW-Authenticate"][0]);
    }

    [Fact]
    public async Task UnlistedRouteReturns404Problem()
    {
        // The SSE stream exists upstream but is deliberately not in the allowlist.
        var (response, problem) = await Send("/api/v1beta1/events/corporate-actions");

        Assert.Equal(404, response.StatusCode);
        Assert.Equal(ErrorCodes.NotFound, problem.GetProperty("errorCode").GetString());
    }
}
