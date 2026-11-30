// Builds our service's OpenAPI document from Alpaca's Broker API spec.
// Usage: dotnet run gen-openapi.cs -- <alpaca-spec.json> <output.json> [operations.txt]
// operations.txt (../AlpacaLambda.Tests/BrokerApiOperations.txt) limits the output to the operations we expose.
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

var spec = JsonNode.Parse(File.ReadAllText(args[0]))!.AsObject();
var sourceVersion = spec["info"]?["version"]?.GetValue<string>() ?? "unknown";
var methods = new[] { "get", "post", "put", "patch", "delete" };
var eventPath = new Regex(@"^/v\d\w*/events/");
var allowed = args.Length > 2
    ? File.ReadAllLines(args[2]).Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith('#')).ToHashSet()
    : null;

spec["info"] = new JsonObject
{
    ["title"] = "Broker API",
    ["version"] = "1.0.0",
    ["description"] =
        "Our Alpaca Broker API service. Every operation mirrors the Alpaca Broker API " +
        $"(spec v{sourceVersion}) at `/api` + the Alpaca path, e.g. `POST /api/v1/accounts` -> `POST /v1/accounts`. " +
        "Request/response bodies, query parameters, status codes and errors are Alpaca's own.\n\n" +
        "**Authentication:** send your platform access token as `Authorization: Bearer <token>`. " +
        "Alpaca credentials are applied server-side; never send them from clients. " +
        "Routes with an `{account_id}` only accept the account id(s) carried in your token; any other account returns 403.\n\n" +
        "**Idempotency:** an `Idempotency-Key` request header is forwarded to Alpaca (supported on transfers and tokenization).\n\n" +
        "**Not available:** list-all and firm-wide routes (e.g. `GET /v1/accounts`, journals, instant funding, JIT funding, " +
        "rebalancing, EOD reports), SSE event streams (`/v1/events/*`, `/v2/events/*`) and the Market Data API."
};

spec["servers"] = new JsonArray(new JsonObject
{
    ["url"] = "{baseUrl}",
    ["description"] = "Broker API service",
    ["variables"] = new JsonObject
    {
        ["baseUrl"] = new JsonObject
        {
            ["default"] = "https://localhost:59033",
            ["description"] = "Local Kestrel by default; replace with the API Gateway URL (including stage) when deployed."
        }
    }
});

var components = spec["components"]!.AsObject();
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
                ["status"] = new JsonObject { ["type"] = "integer" }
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
        if (allowed != null && !allowed.Contains($"{method.ToUpperInvariant()} {path}"))
        {
            pathItem.Remove(method); // not exposed by this service
            continue;
        }
        count++;
        op.Remove("security"); // inherit global BearerAuth
        foreach (var t in op["tags"]?.AsArray() ?? new JsonArray()) usedTags.Add(t!.GetValue<string>());

        var responses = op["responses"] as JsonObject ?? new JsonObject();
        op["responses"] = responses;
        responses.TryAdd("401", new JsonObject { ["description"] = "Missing or invalid bearer token." });
        responses.TryAdd("403", new JsonObject { ["description"] = "Token lacks the required permission, or the {account_id} is not the caller's account." });
        responses.TryAdd("502", new JsonObject { ["description"] = "Alpaca Broker API is unreachable.", ["content"] = problem.DeepClone() });
        responses.TryAdd("504", new JsonObject { ["description"] = "Alpaca Broker API timed out.", ["content"] = problem.DeepClone() });
    }
    if (methods.Any(m => pathItem[m] != null)) newPaths["/api" + path] = pathItem;
}
spec["paths"] = newPaths;

if (spec["tags"] is JsonArray tags)
{
    foreach (var t in tags.ToList())
        if (!usedTags.Contains(t?["name"]?.GetValue<string>() ?? "")) tags.Remove(t);
}

// Drop the SSE webhooks/callback-style sections if present.
spec.Remove("webhooks");

File.WriteAllText(args[1], spec.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
Console.WriteLine($"Wrote {count} operations, {newPaths.Count} paths, tags: {string.Join(", ", usedTags.Order())}");
