using MarketDataLambda.Alpaca;
using Microsoft.AspNetCore.Mvc;

namespace MarketDataLambda.Controllers;

/// <summary>Fixed income: latest prices and quotes.</summary>
public sealed class FixedIncomeController(IAlpacaMarketDataClient client, ILogger<FixedIncomeController> logger)
    : MarketDataControllerBase(client, logger)
{
    [HttpGet("v1beta1/fixed_income/latest/prices")] public Task<IActionResult> GetLatestPrices() => Forward();
    [HttpGet("v1beta1/fixed_income/latest/quotes")] public Task<IActionResult> GetLatestQuotes() => Forward();
}
