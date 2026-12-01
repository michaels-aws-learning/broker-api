using System.Reflection;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using MarketSearchLambda.Controllers;
using MarketSearchLambda.Models;
using Xunit;

namespace MarketSearchLambda.Tests;

/// <summary>Keeps docs/market-search-api.openapi.json (hand-written) in step with the controller and the Asset model.</summary>
public class OpenApiSpecTests
{
    private static readonly JsonObject Spec = JsonNode.Parse(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "openapi", "market-search-api.openapi.json")))!.AsObject();

    private static JsonNode Search => Spec["paths"]!["/api/v1/assets/search"]!["get"]!;

    private static JsonNode Parameter(string name) =>
        Search["parameters"]!.AsArray().Single(p => p!["name"]!.GetValue<string>() == name)!;

    [Fact]
    public void QueryParametersMatchTheController()
    {
        var documented = Search["parameters"]!.AsArray().Select(p => p!["name"]!.GetValue<string>()).Order();

        var actual =
            from p in typeof(AssetSearchController).GetMethod(nameof(AssetSearchController.Search))!.GetParameters()
            let fromQuery = p.GetCustomAttribute<Microsoft.AspNetCore.Mvc.FromQueryAttribute>()
            where fromQuery != null
            orderby fromQuery.Name ?? p.Name
            select fromQuery.Name ?? p.Name;

        Assert.Equal(actual, documented);
    }

    [Fact]
    public void LimitsMatchTheController()
    {
        Assert.Equal(AssetSearchController.MaxQueryLength, Parameter("q")["schema"]!["maxLength"]!.GetValue<int>());
        Assert.Equal(AssetSearchController.MaxLimit, Parameter("limit")["schema"]!["maximum"]!.GetValue<int>());
        Assert.Equal(AssetSearchController.DefaultLimit, Parameter("limit")["schema"]!["default"]!.GetValue<int>());
    }

    [Fact]
    public void AssetSchemaHasExactlyTheModelsFields()
    {
        var documented = Spec["components"]!["schemas"]!["Asset"]!["properties"]!.AsObject().Select(p => p.Key).Order();

        var model = typeof(Asset).GetProperties()
            .Select(p => p.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name ?? p.Name)
            .Order();

        Assert.Equal(model, documented);
    }
}
