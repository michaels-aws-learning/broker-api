// Builds our Market Data service's OpenAPI document from Alpaca's Market Data API spec.
// Usage: dotnet run gen-market-data-openapi.cs -- <alpaca-market-data-spec.json> <output.json>
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

var spec = JsonNode.Parse(File.ReadAllText(args[0]))!.AsObject();
var sourceVersion = spec["info"]?["version"]?.GetValue<string>() ?? "unknown";
var methods = new[] { "get", "post", "put", "patch", "delete" };
var eventPath = new Regex(@"^/v\d\w*/events/");

spec["info"] = new JsonObject
{
    ["title"] = "Market Data API",
    ["version"] = "1.0.0",
    ["description"] =
        "Our Alpaca Market Data API service. Every operation mirrors the Alpaca Market Data API " +
        $"(spec v{sourceVersion}) at `/api` + the Alpaca path, e.g. `GET /api/v2/stocks/bars` -> `GET /v2/stocks/bars`. " +
        "Query parameters, response bodies, status codes and errors are Alpaca's own.\n\n" +
        "**Authentication:** send your platform access token as `Authorization: Bearer <token>` " +
        "(an Auth0 access token requested with this API's audience). " +
        "Alpaca API keys (`APCA-API-KEY-ID` / `APCA-API-SECRET-KEY`) are applied server-side; never send them from clients.\n\n" +
        "**Logos:** `GET /api/v1beta1/logos/{symbol}` returns an image; send `Accept: image/png` so API Gateway returns it as binary.\n\n" +
        "**Not available:** the corporate actions SSE stream (`/v1beta1/events/corporate-actions`) and WebSocket streaming."
};

spec["servers"] = new JsonArray(new JsonObject
{
    ["url"] = "{baseUrl}",
    ["description"] = "Market Data API service",
    ["variables"] = new JsonObject
    {
        ["baseUrl"] = new JsonObject
        {
            ["default"] = "https://localhost:59035",
            ["description"] = "Local Kestrel by default; replace with the MarketData API Gateway URL (including stage) when deployed."
        }
    }
});

var components = spec["components"]!.AsObject();
// Replace Alpaca's API-key/basic schemes: callers only ever authenticate to us with a bearer token.
components["securitySchemes"] = new JsonObject
{
    ["BearerAuth"] = new JsonObject { ["type"] = "http", ["scheme"] = "bearer", ["bearerFormat"] = "JWT" }
};
spec["security"] = new JsonArray(new JsonObject { ["BearerAuth"] = new JsonArray() });

var problem = new JsonObject
{
    ["application/problem+json"] = new JsonObject
    {
        ["schema"] = new JsonObject
        {
            ["type"] = "object",
            ["properties"] = new JsonObject
            {
                ["type"] = new JsonObject { ["type"] = "string" },
                ["title"] = new JsonObject { ["type"] = "string" },
                ["status"] = new JsonObject { ["type"] = "integer" },
                ["detail"] = new JsonObject { ["type"] = "string" },
                ["instance"] = new JsonObject { ["type"] = "string" },
                ["errorCode"] = new JsonObject { ["type"] = "string" },
                ["brokerCode"] = new JsonObject { ["type"] = "integer", ["description"] = "Alpaca's numeric error code, when Alpaca returned one." },
                ["brokerMessage"] = new JsonObject { ["type"] = "string", ["description"] = "Alpaca's error message (also in detail), when Alpaca returned one." },
                ["brokerStatus"] = new JsonObject { ["type"] = "integer", ["description"] = "The HTTP status Alpaca returned (Alpaca 401/403 are sent to the client as 502)." },
                ["brokerRequestId"] = new JsonObject { ["type"] = "string", ["description"] = "Alpaca's X-Request-ID, for support requests to Alpaca." },
                ["traceId"] = new JsonObject { ["type"] = "string" },
                ["requestId"] = new JsonObject { ["type"] = "string" }
            }
        }
    }
};

var newPaths = new JsonObject();
var usedTags = new HashSet<string>();
int count = 0;
foreach (var (path, item) in spec["paths"]!.AsObject().ToList())
{
    if (eventPath.IsMatch(path)) continue;
    var pathItem = item!.DeepClone().AsObject();
    foreach (var method in methods)
    {
        if (pathItem[method] is not JsonObject op) continue;
        count++;
        op.Remove("security"); // inherit global BearerAuth
        foreach (var t in op["tags"]?.AsArray() ?? new JsonArray()) usedTags.Add(t!.GetValue<string>());

        var responses = op["responses"] as JsonObject ?? new JsonObject();
        op["responses"] = responses;
        // Alpaca's own 401/403 mean OUR keys were rejected and surface as 502, so ours replace theirs.
        responses["401"] = new JsonObject { ["description"] = "Missing or invalid bearer token.", ["content"] = problem.DeepClone() };
        responses["403"] = new JsonObject { ["description"] = "Token lacks the required permission.", ["content"] = problem.DeepClone() };
        responses.TryAdd("502", new JsonObject { ["description"] = "Alpaca Market Data API is unreachable or rejected our credentials.", ["content"] = problem.DeepClone() });
        responses.TryAdd("503", new JsonObject { ["description"] = "Market data credentials are not configured.", ["content"] = problem.DeepClone() });
        responses.TryAdd("504", new JsonObject { ["description"] = "Alpaca Market Data API timed out.", ["content"] = problem.DeepClone() });
    }
    newPaths["/api" + path] = pathItem;
}
spec["paths"] = newPaths;

if (spec["tags"] is JsonArray tags)
{
    foreach (var t in tags.ToList())
        if (!usedTags.Contains(t?["name"]?.GetValue<string>() ?? "")) tags.Remove(t);
}

// ReadMe.com rendering config (including its own auth defaults) does not apply to our service.
spec.Remove("x-readme");
spec.Remove("webhooks");

// Relaxed escaping keeps <, >, ' and ` readable in descriptions (still valid JSON).
File.WriteAllText(args[1], spec.ToJsonString(new JsonSerializerOptions
{
    WriteIndented = true,
    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
}));
Console.WriteLine($"Wrote {count} operations, {newPaths.Count} paths, tags: {string.Join(", ", usedTags.Order())}");
