using System.Reflection;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using MarketDataLambda.Controllers;
using MarketDataLambda.News;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Xunit;

namespace MarketDataLambda.Tests;

/// <summary>
/// Keeps the Google News endpoints' docs (docs/market-data-own-endpoints.openapi.json, merged into
/// market-data-api.openapi.json by the generator) in step with the controller and response models.
/// </summary>
public class GoogleNewsOpenApiTests
{
    private const string Regenerate =
        "Run: cd app/docs && dotnet run gen-market-data-openapi.cs -- --own-endpoints-only market-data-api.openapi.json";

    private static readonly JsonObject Spec = JsonNode.Parse(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "openapi", "market-data-api.openapi.json")))!.AsObject();

    /// <summary>Each controller action and its documented path.</summary>
    public static TheoryData<string, string> Actions() => new()
    {
        { nameof(GoogleNewsController.Get), "/api/v1/news/google" },
        { nameof(GoogleNewsController.TopStories), "/api/v1/news/google/top" },
        { nameof(GoogleNewsController.Topic), "/api/v1/news/google/topics/{topic}" },
    };

    private static JsonNode Operation(string path) => Spec["paths"]![path]?["get"]
        ?? throw new Xunit.Sdk.XunitException($"GET {path} is missing from market-data-api.openapi.json. {Regenerate}");

    /// <summary>The operation's parameters, with <c>$ref</c>s to components.parameters resolved.</summary>
    private static IReadOnlyList<JsonNode> Parameters(string path) =>
        Operation(path)["parameters"]!.AsArray().Select(p =>
            p!["$ref"]?.GetValue<string>() is { } reference
                ? Spec["components"]!["parameters"]![reference.Split('/').Last()]!
                : p).ToList();

    private static JsonNode Parameter(string path, string name) =>
        Parameters(path).Single(p => p["name"]!.GetValue<string>() == name);

    private static MethodInfo Action(string name) => typeof(GoogleNewsController).GetMethod(name)!;

    [Fact]
    public void EveryActionIsDocumented()
    {
        var routes = typeof(GoogleNewsController).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .SelectMany(m => m.GetCustomAttributes<HttpMethodAttribute>())
            .Select(a => "/api/v1/news/google" + (a.Template is { Length: > 0 } t ? "/" + t : ""))
            .Order();

        Assert.Equal(Actions().Select(row => (string)row[1]).Order(), routes);
    }

    [Theory]
    [MemberData(nameof(Actions))]
    public void ParametersMatchTheController(string action, string path)
    {
        var documented = Parameters(path).Select(p => p["name"]!.GetValue<string>()).Order();

        var actual =
            from p in Action(action).GetParameters()
            let name = p.GetCustomAttribute<FromQueryAttribute>()?.Name
                       ?? (p.GetCustomAttribute<FromQueryAttribute>() != null || p.GetCustomAttribute<FromRouteAttribute>() != null
                           ? p.Name
                           : null)
            where name != null
            orderby name
            select name;

        Assert.Equal(actual, documented);
    }

    [Theory]
    [MemberData(nameof(Actions))]
    public void LimitsMatchTheController(string action, string path)
    {
        _ = action;
        var limit = Parameter(path, "limit")["schema"]!;
        Assert.Equal(GoogleNewsController.MaxLimit, limit["maximum"]!.GetValue<int>());
        Assert.Equal(GoogleNewsController.DefaultLimit, limit["default"]!.GetValue<int>());
    }

    [Fact]
    public void SymbolLimitMatchesTheController()
    {
        Assert.Contains($"at most {GoogleNewsController.MaxSymbols}",
            Parameter("/api/v1/news/google", "symbols")["description"]!.GetValue<string>());
    }

    [Fact]
    public void TopicsMatchTheService()
    {
        var documented = Parameter("/api/v1/news/google/topics/{topic}", "topic")["schema"]!["enum"]!.AsArray()
            .Select(t => t!.GetValue<string>().ToUpperInvariant())
            .Order();

        Assert.Equal(GoogleNewsService.Topics.Order(), documented);
    }

    [Theory]
    [InlineData("GoogleNewsResponse", typeof(GoogleNewsResponse))]
    [InlineData("SymbolNews", typeof(SymbolNews))]
    [InlineData("NewsArticle", typeof(NewsArticle))]
    [InlineData("NewsFeedResponse", typeof(NewsFeedResponse))]
    public void SchemasHaveExactlyTheModelsFields(string schema, Type model)
    {
        var documented = Spec["components"]!["schemas"]![schema]?["properties"]?.AsObject().Select(p => p.Key).Order()
            ?? throw new Xunit.Sdk.XunitException($"Schema {schema} is missing. {Regenerate}");

        var fields = model.GetProperties()
            .Where(p => p.GetMethod?.IsPublic == true)
            .Select(p => p.GetCustomAttribute<JsonPropertyNameAttribute>()?.Name ?? p.Name)
            .Order();

        Assert.Equal(fields, documented);
    }
}
