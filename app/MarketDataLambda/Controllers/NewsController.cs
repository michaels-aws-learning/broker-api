using MarketDataLambda.Alpaca;
using Microsoft.AspNetCore.Mvc;

namespace MarketDataLambda.Controllers;

/// <summary>News articles.</summary>
public sealed class NewsController(IAlpacaMarketDataClient client, ILogger<NewsController> logger)
    : MarketDataControllerBase(client, logger)
{
    [HttpGet("v1beta1/news")] public Task<IActionResult> GetNews() => Forward();
}
