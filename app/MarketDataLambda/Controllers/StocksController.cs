using MarketDataLambda.Alpaca;
using Microsoft.AspNetCore.Mvc;

namespace MarketDataLambda.Controllers;

/// <summary>Stock (v2): historical and latest bars, quotes, trades, auctions, snapshots and metadata.</summary>
public sealed class StocksController(IAlpacaMarketDataClient client, ILogger<StocksController> logger)
    : MarketDataControllerBase(client, logger)
{
    // Multi-symbol (?symbols=AAPL,MSFT)
    [HttpGet("v2/stocks/auctions")] public Task<IActionResult> GetAuctions() => Forward();
    [HttpGet("v2/stocks/bars")] public Task<IActionResult> GetBars() => Forward();
    [HttpGet("v2/stocks/bars/latest")] public Task<IActionResult> GetLatestBars() => Forward();
    [HttpGet("v2/stocks/quotes")] public Task<IActionResult> GetQuotes() => Forward();
    [HttpGet("v2/stocks/quotes/latest")] public Task<IActionResult> GetLatestQuotes() => Forward();
    [HttpGet("v2/stocks/snapshots")] public Task<IActionResult> GetSnapshots() => Forward();
    [HttpGet("v2/stocks/trades")] public Task<IActionResult> GetTrades() => Forward();
    [HttpGet("v2/stocks/trades/latest")] public Task<IActionResult> GetLatestTrades() => Forward();

    // Single symbol
    [HttpGet("v2/stocks/{symbol}/auctions")] public Task<IActionResult> GetSymbolAuctions() => Forward();
    [HttpGet("v2/stocks/{symbol}/bars")] public Task<IActionResult> GetSymbolBars() => Forward();
    [HttpGet("v2/stocks/{symbol}/bars/latest")] public Task<IActionResult> GetSymbolLatestBar() => Forward();
    [HttpGet("v2/stocks/{symbol}/quotes")] public Task<IActionResult> GetSymbolQuotes() => Forward();
    [HttpGet("v2/stocks/{symbol}/quotes/latest")] public Task<IActionResult> GetSymbolLatestQuote() => Forward();
    [HttpGet("v2/stocks/{symbol}/snapshot")] public Task<IActionResult> GetSymbolSnapshot() => Forward();
    [HttpGet("v2/stocks/{symbol}/trades")] public Task<IActionResult> GetSymbolTrades() => Forward();
    [HttpGet("v2/stocks/{symbol}/trades/latest")] public Task<IActionResult> GetSymbolLatestTrade() => Forward();

    // Metadata
    [HttpGet("v2/stocks/meta/conditions/{ticktype}")] public Task<IActionResult> GetConditionCodes() => Forward();
    [HttpGet("v2/stocks/meta/exchanges")] public Task<IActionResult> GetExchangeCodes() => Forward();
}
