using MarketDataLambda.Alpaca;
using Microsoft.AspNetCore.Mvc;

namespace MarketDataLambda.Controllers;

/// <summary>Stock v3: per-feed endpoints, e.g. <c>/v3/stocks/euroctp/bars</c>.</summary>
public sealed class StocksV3Controller(IAlpacaMarketDataClient client, ILogger<StocksV3Controller> logger)
    : MarketDataControllerBase(client, logger)
{
    private const string Feed = "v3/stocks/{feed}";

    [HttpGet(Feed + "/bars")] public Task<IActionResult> GetBars() => Forward();
    [HttpGet(Feed + "/quotes")] public Task<IActionResult> GetQuotes() => Forward();
    [HttpGet(Feed + "/trades")] public Task<IActionResult> GetTrades() => Forward();
    [HttpGet(Feed + "/snapshots")] public Task<IActionResult> GetSnapshots() => Forward();
    [HttpGet(Feed + "/latest/bars")] public Task<IActionResult> GetLatestBars() => Forward();
    [HttpGet(Feed + "/latest/quotes")] public Task<IActionResult> GetLatestQuotes() => Forward();
    [HttpGet(Feed + "/latest/trades")] public Task<IActionResult> GetLatestTrades() => Forward();
}
