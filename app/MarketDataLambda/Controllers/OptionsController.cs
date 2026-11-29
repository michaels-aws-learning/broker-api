using MarketDataLambda.Alpaca;
using Microsoft.AspNetCore.Mvc;

namespace MarketDataLambda.Controllers;

/// <summary>Option: bars, trades, latest quotes/trades, snapshots (incl. option chains) and metadata.</summary>
public sealed class OptionsController(IAlpacaMarketDataClient client, ILogger<OptionsController> logger)
    : MarketDataControllerBase(client, logger)
{
    [HttpGet("v1beta1/options/bars")] public Task<IActionResult> GetBars() => Forward();
    [HttpGet("v1beta1/options/trades")] public Task<IActionResult> GetTrades() => Forward();
    [HttpGet("v1beta1/options/trades/latest")] public Task<IActionResult> GetLatestTrades() => Forward();
    [HttpGet("v1beta1/options/quotes/latest")] public Task<IActionResult> GetLatestQuotes() => Forward();
    [HttpGet("v1beta1/options/snapshots")] public Task<IActionResult> GetSnapshots() => Forward();
    [HttpGet("v1beta1/options/snapshots/{underlying_symbol}")] public Task<IActionResult> GetOptionChain() => Forward();
    [HttpGet("v1beta1/options/meta/conditions/{ticktype}")] public Task<IActionResult> GetConditionCodes() => Forward();
    [HttpGet("v1beta1/options/meta/exchanges")] public Task<IActionResult> GetExchangeCodes() => Forward();
}
