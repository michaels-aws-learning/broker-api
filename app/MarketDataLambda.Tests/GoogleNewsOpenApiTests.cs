using System.Reflection;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using MarketDataLambda.Controllers;
using MarketDataLambda.News;
using Microsoft.AspNetCore.Mvc;
using Xunit;

namespace MarketDataLambda.Tests;

/// <summary>
/// Keeps the Google News endpoint's docs (docs/market-data-own-endpoints.openapi.json, merged into
/// market-data-api.openapi.json by the generator) in step with the controller and response models.
/// </summary>
public class GoogleNewsOpenApiTests
{
    private static readonly JsonObject Spec = JsonNode.Parse(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "openapi", "market-data-api.openapi.json")))!.AsObject();

    private static JsonNode Operation => Spec["paths"]!["/api/v1/news/google"]?["get"]
        ?? throw new Xunit.Sdk.XunitException(
            "GET /api/v1/news/google is missing from market-data-api.openapi.json. Run: " +
            "cd app/docs && dotnet run gen-market-data-openapi.cs -- --own-endpoints-only market-data-api.openapi.json");

    private static JsonNode Parameter(string name) =>
        Operation["parameters"]!.AsArray().Single(p => p!["name"]!.GetValue<string>() == name)!;

    [Fact]
    public void QueryParametersMatchTheController()
    {
        var documented = Operation["parameters"]!.AsArray().Select(p => p!["name"]!.GetValue<string>()).Order();

        var actual =
            from p in typeof(GoogleNewsController).GetMethod(nameof(GoogleNewsController.Get))!.GetParameters()
            let fromQuery = p.GetCustomAttribute<FromQueryAttribute>()
            where fromQuery != null
            orderby fromQuery.Name ?? p.Name
            select fromQuery.Name ?? p.Name;

        Assert.Equal(actual, documented);
    }

    [Fact]
    public void LimitsMatchTheController()
    {
        Assert.Equal(GoogleNewsController.MaxLimit, Parameter("limit")["schema"]!["maximum"]!.GetValue<int>());
        Assert.Equal(GoogleNewsController.DefaultLimit, Parameter("limit")["schema"]!["default"]!.GetValue<int>());
        Assert.Contains($"at most {GoogleNewsController.MaxSymbols}", Parameter("symbols")["description"]!.GetValue<string>());
    }

    [Theory]
    [InlineData("GoogleNewsResponse", typeof(GoogleNewsResponse))]
    [InlineData("SymbolNews", typeof(SymbolNews))]
    [InlineData("NewsArticle", typeof(NewsArticle))]
    public void SchemasHaveExactlyTheModelsFields(string schema, Type model)
    {
        var documented = Spec["components"]!["schemas"]![schema]!["properties"]!.AsObject().Select(p => p.Key).Order();

        var fields = model.GetProperties()
            .Where(p => p.GetMethod?.IsPublic == true && p.Name != "EqualityContract")
            .Select(p => p.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name ?? p.Name)
            .Order();

        Assert.Equal(fields, documented);
    }
}
