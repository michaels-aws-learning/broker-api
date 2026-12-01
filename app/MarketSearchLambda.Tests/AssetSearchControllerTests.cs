using System.Text.Json;
using Amazon.Lambda.APIGatewayEvents;
using Amazon.Lambda.TestUtilities;
using Mallient.Common.Errors;
using MarketSearchLambda.Controllers;
using MarketSearchLambda.Models;
using MarketSearchLambda.Mongo;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using MongoDB.Driver;
using Xunit;

namespace MarketSearchLambda.Tests;

public class AssetSearchControllerTests
{
    private sealed class FakeStore : IAssetSearchStore
    {
        public AssetSearchQuery? Query { get; private set; }
        public Exception? Throw { get; init; }
        public IReadOnlyList<Asset> Results { get; init; } = new[] { new Asset { Symbol = "AAPL", Name = "Apple Inc." } };

        public Task<IReadOnlyList<Asset>> SearchAsync(AssetSearchQuery query, CancellationToken ct)
        {
            Query = query;
            return Throw != null ? Task.FromException<IReadOnlyList<Asset>>(Throw) : Task.FromResult(Results);
        }
    }

    private static AssetSearchController Controller(FakeStore store) =>
        new(store, NullLogger<AssetSearchController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };

    private static (int status, string errorCode, string? detail) Problem(IActionResult? result)
    {
        var obj = Assert.IsType<ObjectResult>(result);
        var problem = Assert.IsType<ProblemDetails>(obj.Value);
        return (obj.StatusCode!.Value, (string)problem.Extensions["errorCode"]!, problem.Detail);
    }

    [Fact]
    public async Task ReturnsTheStoreResults()
    {
        var store = new FakeStore();

        var result = await Controller(store).Search("  aapl ", null, null, null, null, null, default);

        var ok = Assert.IsType<OkObjectResult>(result.Result);
        Assert.Same(store.Results, ok.Value);
        Assert.Equal(new AssetSearchQuery("aapl", AssetSearchController.DefaultLimit), store.Query);
    }

    [Fact]
    public async Task NormalizesFilters()
    {
        var store = new FakeStore();

        await Controller(store).Search("apple", 5, " US_Equity ", "nasdaq", "Active", true, default);

        Assert.Equal(new AssetSearchQuery("apple", 5, "us_equity", "NASDAQ", "active", true), store.Query);
    }

    [Theory]
    [InlineData(null, null, "q is required.")]
    [InlineData("   ", null, "q is required.")]
    [InlineData("aapl", 0, "limit must be between 1 and 50.")]
    [InlineData("aapl", 51, "limit must be between 1 and 50.")]
    public async Task InvalidInputIs400WithReason(string? q, int? limit, string detail)
    {
        var store = new FakeStore();

        var result = await Controller(store).Search(q, limit, null, null, null, null, default);

        Assert.Equal((400, ErrorCodes.BadRequest, detail), Problem(result.Result));
        Assert.Null(store.Query);
    }

    [Fact]
    public async Task OverlongQueryIs400()
    {
        var result = await Controller(new FakeStore()).Search(new string('a', 51), null, null, null, null, null, default);

        Assert.Equal(400, Problem(result.Result).status);
    }

    [Fact]
    public async Task UnparsableParameterIs400()
    {
        var controller = Controller(new FakeStore());
        controller.ModelState.AddModelError("tradable", "The value 'maybe' is not valid.");

        var result = await controller.Search("aapl", null, null, null, null, true, default);

        Assert.Equal(400, Problem(result.Result).status);
    }

    [Fact]
    public async Task UnreachableDatabaseIs503()
    {
        var store = new FakeStore { Throw = new TimeoutException("A timeout occurred after 10000ms selecting a server") };

        var result = await Controller(store).Search("aapl", null, null, null, null, null, default);

        var (status, errorCode, detail) = Problem(result.Result);
        Assert.Equal((503, ErrorCodes.ServiceUnavailable), (status, errorCode));
        Assert.DoesNotContain("timeout", detail, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task MongoErrorIs503()
    {
        var store = new FakeStore { Throw = new MongoClientException("boom") };

        var result = await Controller(store).Search("aapl", null, null, null, null, null, default);

        Assert.Equal(503, Problem(result.Result).status);
    }
}

/// <summary>Through the real Lambda + ASP.NET Core pipeline and DI container (no database call is made).</summary>
public class MarketSearchPipelineTests
{
    [Fact]
    public async Task SearchWithoutTokenIs401Problem()
    {
        var request = new APIGatewayProxyRequest
        {
            HttpMethod = "GET",
            Path = "/api/v1/assets/search",
            Resource = "/{proxy+}",
            QueryStringParameters = new Dictionary<string, string> { ["q"] = "aapl" },
            Headers = new Dictionary<string, string>(),
            RequestContext = new APIGatewayProxyRequest.ProxyRequestContext { RequestId = "test-request", Stage = "test" },
        };

        var response = await new LambdaEntryPoint().FunctionHandlerAsync(request, new TestLambdaContext { AwsRequestId = "aws-req-1" });

        Assert.Equal(401, response.StatusCode);
        var problem = JsonDocument.Parse(response.Body).RootElement;
        Assert.Equal(ErrorCodes.Unauthorized, problem.GetProperty("errorCode").GetString());
    }

    [Fact]
    public void ControllerResolvesFromTheRealContainer()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        new Startup(new ConfigurationBuilder().AddJsonFile("appsettings.json", optional: true).Build()).ConfigureServices(services);
        using var provider = services.BuildServiceProvider();

        Assert.IsType<MongoAssetSearchStore>(provider.GetRequiredService<IAssetSearchStore>());
        Assert.NotNull(ActivatorUtilities.CreateInstance<AssetSearchController>(provider));
    }
}
