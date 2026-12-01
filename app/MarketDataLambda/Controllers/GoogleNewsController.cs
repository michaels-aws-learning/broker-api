using System.Text.RegularExpressions;
using Mallient.Common.Authorization;
using Mallient.Common.Errors;
using MarketDataLambda.News;
using Microsoft.AspNetCore.Mvc;

namespace MarketDataLambda.Controllers;

/// <summary>
/// News from Google News RSS, as JSON: per-symbol search, overall top stories, and section top stories. Separate from
/// <see cref="NewsController"/>, which proxies Alpaca's own news endpoint (<c>/api/v1beta1/news</c>) and stays as it is.
/// </summary>
[TokenAuthorize]
[Route("api/v1/news/google")]
public sealed partial class GoogleNewsController(IGoogleNewsService news) : ControllerBase
{
    public const int MaxSymbols = 10;
    public const int DefaultLimit = 10;
    public const int MaxLimit = 50;

    /// <summary>
    /// <c>GET /api/v1/news/google?symbols=NVDA,AAPL&amp;limit=10&amp;when=1d&amp;site=reuters.com</c>: newest articles per symbol.
    /// One symbol's feed failing doesn't fail the request (that symbol gets an <c>error</c>); all of them failing is a 502.
    /// </summary>
    [HttpGet("")]
    public async Task<IActionResult> Get(
        [FromQuery] string? symbols,
        [FromQuery] int? limit,
        [FromQuery] string? when,
        [FromQuery] string? site,
        CancellationToken ct)
    {
        if (ValidateLimit(limit) is { } limitError)
            return limitError;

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

        var filters = new NewsSearchFilters(Normalize(when), Normalize(site));
        if (filters.When != null && !WhenPattern().IsMatch(filters.When))
            return BadRequest("when must be a number of hours or days, e.g. 12h or 1d.");
        if (filters.Site != null && !SitePattern().IsMatch(filters.Site))
            return BadRequest("site must be a domain name, e.g. reuters.com.");

        var results = await news.GetForSymbolsAsync(list, limit ?? DefaultLimit, filters, ct);
        if (results.All(r => r.Error != null))
            return Unavailable();

        return Ok(new GoogleNewsResponse(results));
    }

    /// <summary><c>GET /api/v1/news/google/top?limit=10</c>: Google News top stories (the front page), newest first.</summary>
    [HttpGet("top")]
    public Task<IActionResult> TopStories([FromQuery] int? limit, CancellationToken ct)
        => Feed("top", limit, l => news.GetTopStoriesAsync(l, ct));

    /// <summary>
    /// <c>GET /api/v1/news/google/topics/business?limit=10</c>: top stories of one Google News section
    /// (world, nation, business, technology, entertainment, sports, science, health), newest first.
    /// </summary>
    [HttpGet("topics/{topic}")]
    public Task<IActionResult> Topic([FromRoute] string topic, [FromQuery] int? limit, CancellationToken ct)
    {
        var section = topic.Trim().ToUpperInvariant();
        if (!GoogleNewsService.Topics.Contains(section))
        {
            var topics = string.Join(", ", GoogleNewsService.Topics.Select(t => t.ToLowerInvariant()));
            return Task.FromResult<IActionResult>(BadRequest($"topic must be one of: {topics}."));
        }

        return Feed(section.ToLowerInvariant(), limit, l => news.GetTopicAsync(section, l, ct));
    }

    private async Task<IActionResult> Feed(string name, int? limit, Func<int, Task<IReadOnlyList<NewsArticle>>> load)
    {
        if (ValidateLimit(limit) is { } limitError)
            return limitError;

        try
        {
            return Ok(new NewsFeedResponse(name, await load(limit ?? DefaultLimit)));
        }
        catch (GoogleNewsUnavailableException)
        {
            return Unavailable();
        }
    }

    // Without [ApiController], an unparsable limit leaves ModelState invalid instead of failing the request.
    private ObjectResult? ValidateLimit(int? limit)
    {
        if (!ModelState.IsValid)
            return BadRequest("limit must be a whole number.");
        if (limit is < 1 or > MaxLimit)
            return BadRequest($"limit must be between 1 and {MaxLimit}.");
        return null;
    }

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim().ToLowerInvariant();

    // Equities (AAPL, BRK.B, BF-B) and crypto pairs (BTC/USD).
    [GeneratedRegex(@"^[A-Z0-9][A-Z0-9.\-/]{0,14}$")]
    private static partial Regex SymbolPattern();

    // Google News recency operator: hours or days, e.g. 12h, 1d, 7d.
    [GeneratedRegex(@"^[1-9][0-9]{0,2}[hd]$")]
    private static partial Regex WhenPattern();

    // A bare domain (no scheme, path or port), e.g. reuters.com, finance.yahoo.com.
    [GeneratedRegex(@"^(?=.{4,253}$)(?:[a-z0-9](?:[a-z0-9-]{0,61}[a-z0-9])?\.)+[a-z]{2,63}$")]
    private static partial Regex SitePattern();

    private ObjectResult Unavailable()
        => ApiProblem.Result(HttpContext, StatusCodes.Status502BadGateway, ErrorCodes.UpstreamUnavailable,
            detail: "Google News is currently unavailable.");

    private ObjectResult BadRequest(string detail)
        => ApiProblem.Result(HttpContext, StatusCodes.Status400BadRequest, ErrorCodes.BadRequest, detail: detail);
}
