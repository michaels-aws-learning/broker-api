// Builds our Market Data service's OpenAPI document from Alpaca's Market Data API spec, plus the endpoints our
// service adds itself (market-data-own-endpoints.openapi.json, next to the output file).
// Usage:
//   dotnet run gen-market-data-openapi.cs -- <alpaca-market-data-spec.json> <output.json>
//       Full regeneration from Alpaca's spec, then our own endpoints merged in.
//   dotnet run gen-market-data-openapi.cs -- --own-endpoints-only <output.json>
//       Re-applies only our own endpoints to an existing generated file (no Alpaca spec needed).
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

const string OwnEndpointsFile = "market-data-own-endpoints.openapi.json";

// Relaxed escaping keeps <, >, ' and ` readable in descriptions (still valid JSON).
var writeOptions = new JsonSerializerOptions
{
    WriteIndented = true,
    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping
};

if (args.Length >= 2 && args[0] == "--own-endpoints-only")
{
    var existing = JsonNode.Parse(File.ReadAllText(args[1]))!.AsObject();
    var merged = MergeOwnEndpoints(existing, OwnEndpointsPath(args[1]), replaceExisting: true, usedTags: null);
    File.WriteAllText(args[1], existing.ToJsonString(writeOptions));
    Console.WriteLine($"Merged {merged} own endpoint path(s) into {args[1]}");
    return;
}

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

// Our own endpoints, after Alpaca's (and before tag pruning, so the tags they use are kept).
var ownPaths = MergeOwnEndpoints(spec, OwnEndpointsPath(args[1]), replaceExisting: false, usedTags);

if (spec["tags"] is JsonArray tags)
{
    foreach (var t in tags.ToList())
        if (!usedTags.Contains(t?["name"]?.GetValue<string>() ?? "")) tags.Remove(t);
}

// ReadMe.com rendering config (including its own auth defaults) does not apply to our service.
spec.Remove("x-readme");
spec.Remove("webhooks");

File.WriteAllText(args[1], spec.ToJsonString(writeOptions));
Console.WriteLine($"Wrote {count} Alpaca operations + {ownPaths} own path(s), {newPaths.Count} paths, tags: {string.Join(", ", usedTags.Order())}");

static string OwnEndpointsPath(string outputPath) =>
    Path.Combine(Path.GetDirectoryName(Path.GetFullPath(outputPath))!, OwnEndpointsFile);

// Adds the fragment's paths, components (schemas, parameters, responses, ...) and tags to the spec. With replaceExisting false (full regeneration),
// a path or schema that Alpaca's spec already has is an error rather than silently overwritten; with true (re-applying
// to a generated file), the previously merged copies are replaced. Returns the number of paths merged.
static int MergeOwnEndpoints(JsonObject spec, string fragmentPath, bool replaceExisting, HashSet<string>? usedTags)
{
    if (!File.Exists(fragmentPath))
        throw new FileNotFoundException($"Own endpoints fragment not found: {fragmentPath}");
    var fragment = JsonNode.Parse(File.ReadAllText(fragmentPath))!.AsObject();

    var paths = spec["paths"] as JsonObject ?? throw new InvalidOperationException("Spec has no paths.");
    var ownPaths = fragment["paths"]?.AsObject() ?? new JsonObject();
    foreach (var (path, item) in ownPaths)
    {
        if (paths.ContainsKey(path) && !replaceExisting)
            throw new InvalidOperationException($"Own endpoint {path} collides with an Alpaca path.");
        paths[path] = item!.DeepClone();

        foreach (var op in item!.AsObject().Select(kv => kv.Value).OfType<JsonObject>())
            foreach (var t in op["tags"]?.AsArray() ?? new JsonArray())
                usedTags?.Add(t!.GetValue<string>());
    }

    // Every components section (schemas, parameters, responses, ...).
    var components = spec["components"] as JsonObject ?? new JsonObject();
    spec["components"] = components;
    foreach (var (section, entries) in fragment["components"]?.AsObject() ?? new JsonObject())
    {
        var target = components[section] as JsonObject ?? new JsonObject();
        components[section] = target;
        foreach (var (name, value) in entries!.AsObject())
        {
            if (target.ContainsKey(name) && !replaceExisting)
                throw new InvalidOperationException($"Own components.{section}.{name} collides with Alpaca's.");
            target[name] = value!.DeepClone();
        }
    }

    // Tags the fragment defines (e.g. a new group); existing tags such as "News" are reused as they are.
    var tags = spec["tags"] as JsonArray ?? new JsonArray();
    spec["tags"] = tags;
    foreach (var tag in fragment["tags"]?.AsArray() ?? new JsonArray())
    {
        var name = tag?["name"]?.GetValue<string>();
        if (name != null && !tags.Any(t => t?["name"]?.GetValue<string>() == name))
            tags.Add(tag!.DeepClone());
    }

    return ownPaths.Count;
}
