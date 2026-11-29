using MarketDataLambda.Alpaca;
using Microsoft.AspNetCore.Mvc;

namespace MarketDataLambda.Controllers;

/// <summary>Screener: most active stocks and top market movers.</summary>
public sealed class ScreenerController(IAlpacaMarketDataClient client, ILogger<ScreenerController> logger)
    : MarketDataControllerBase(client, logger)
{
    [HttpGet("v1beta1/screener/stocks/most-actives")] public Task<IActionResult> GetMostActives() => Forward();
    [HttpGet("v1beta1/screener/{market_type}/movers")] public Task<IActionResult> GetMovers() => Forward();
}
