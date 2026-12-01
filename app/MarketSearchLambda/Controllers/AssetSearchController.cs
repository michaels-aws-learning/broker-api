using Mallient.Common.Authorization;
using Mallient.Common.Errors;
using MarketSearchLambda.Models;
using MarketSearchLambda.Mongo;
using Microsoft.AspNetCore.Mvc;
using MongoDB.Driver;

namespace MarketSearchLambda.Controllers;

/// <summary>Searches the asset list (WS_Monday_Markets.AssetList in MongoDB Atlas) by symbol or name.</summary>
[TokenAuthorize]
[Route("api/v1/assets")]
public sealed class AssetSearchController(IAssetSearchStore store, ILogger<AssetSearchController> logger) : ControllerBase
{
    public const int MaxQueryLength = 50;
    public const int DefaultLimit = 20;
    public const int MaxLimit = 50;

    /// <summary>
    /// <c>GET /api/v1/assets/search?q=apple&amp;limit=20&amp;asset_class=us_equity&amp;exchange=NASDAQ&amp;status=active&amp;tradable=true</c>.
    /// Returns an array of assets: symbols starting with <c>q</c> first, then names containing it.
    /// </summary>
    [HttpGet("search")]
    public async Task<ActionResult<IReadOnlyList<Asset>>> Search(
        [FromQuery] string? q,
        [FromQuery] int? limit,
        [FromQuery(Name = "asset_class")] string? assetClass,
        [FromQuery] string? exchange,
        [FromQuery] string? status,
        [FromQuery] bool? tradable,
        CancellationToken ct)
    {
        // Without [ApiController], an unparsable limit/tradable leaves ModelState invalid instead of failing the request.
        if (!ModelState.IsValid)
            return BadRequest("limit must be a whole number and tradable must be true or false.");

        var text = q?.Trim();
        if (string.IsNullOrEmpty(text))
            return BadRequest("q is required.");
        if (text.Length > MaxQueryLength)
            return BadRequest($"q must be at most {MaxQueryLength} characters.");
        if (limit is < 1 or > MaxLimit)
            return BadRequest($"limit must be between 1 and {MaxLimit}.");

        var query = new AssetSearchQuery(
            text,
            limit ?? DefaultLimit,
            AssetClass: Normalize(assetClass)?.ToLowerInvariant(),
            Exchange: Normalize(exchange)?.ToUpperInvariant(),
            Status: Normalize(status)?.ToLowerInvariant(),
            Tradable: tradable);

        try
        {
            return Ok(await store.SearchAsync(query, ct));
        }
        catch (Exception ex) when (ex is MongoException or TimeoutException)
        {
            // TimeoutException: no server reachable (cluster down, or the Lambda's IP not on the Atlas access list).
            logger.LogError(ex, "Asset search failed: {ExceptionType} {ExceptionMessage}", ex.GetType().Name, ex.Message);
            return ApiProblem.Result(HttpContext, StatusCodes.Status503ServiceUnavailable, ErrorCodes.ServiceUnavailable);
        }
    }

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private ObjectResult BadRequest(string detail)
        => ApiProblem.Result(HttpContext, StatusCodes.Status400BadRequest, ErrorCodes.BadRequest, detail: detail);
}
