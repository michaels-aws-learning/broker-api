using System.Text.RegularExpressions;
using Mallient.Common.Authorization;
using Mallient.Common.Errors;
using MarketDataLambda.News;
using Microsoft.AspNetCore.Mvc;

namespace MarketDataLambda.Controllers;

/// <summary>
/// News for specific stock symbols from Google News RSS, as JSON. Separate from <see cref="NewsController"/>, which
/// proxies Alpaca's own news endpoint (<c>/api/v1beta1/news</c>) and stays as it is.
/// </summary>
[TokenAuthorize]
[Route("api/v1/news")]
public sealed partial class GoogleNewsController(IGoogleNewsService news) : ControllerBase
{
    public const int MaxSymbols = 10;
    public const int DefaultLimit = 10;
    public const int MaxLimit = 50;

    /// <summary>
    /// <c>GET /api/v1/news/google?symbols=AAPL,MSFT&amp;limit=10</c>: newest articles per symbol.
    /// One symbol's feed failing doesn't fail the request (that symbol gets an <c>error</c>); all of them failing is a 502.
    /// </summary>
    [HttpGet("google")]
    public async Task<IActionResult> Get([FromQuery] string? symbols, [FromQuery] int? limit, CancellationToken ct)
    {
        // Without [ApiController], an unparsable limit leaves ModelState invalid instead of failing the request.
        if (!ModelState.IsValid)
            return BadRequest("limit must be a whole number.");
        if (limit is < 1 or > MaxLimit)
            return BadRequest($"limit must be between 1 and {MaxLimit}.");

        var list = (symbols ?? "")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => s.ToUpperInvariant())
            .Distinct()
            .ToList();
        if (list.Count == 0)
            return BadRequest("symbols is required, e.g. symbols=AAPL,MSFT.");
        if (list.Count > MaxSymbols)
            return BadRequest($"At most {MaxSymbols} symbols per request.");
        var invalid = list.FirstOrDefault(s => !SymbolPattern().IsMatch(s));
        if (invalid != null)
            return BadRequest($"'{invalid}' is not a valid symbol.");

        var results = await news.GetForSymbolsAsync(list, limit ?? DefaultLimit, ct);
        if (results.All(r => r.Error != null))
        {
            return ApiProblem.Result(HttpContext, StatusCodes.Status502BadGateway, ErrorCodes.UpstreamUnavailable,
                detail: "Google News is currently unavailable.");
        }

        return Ok(new GoogleNewsResponse(results));
    }

    // Equities (AAPL, BRK.B, BF-B) and crypto pairs (BTC/USD).
    [GeneratedRegex(@"^[A-Z0-9][A-Z0-9.\-/]{0,14}$")]
    private static partial Regex SymbolPattern();

    private ObjectResult BadRequest(string detail)
        => ApiProblem.Result(HttpContext, StatusCodes.Status400BadRequest, ErrorCodes.BadRequest, detail: detail);
}
