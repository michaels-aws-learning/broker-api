using MarketDataLambda.Alpaca;
using Microsoft.AspNetCore.Mvc;

namespace MarketDataLambda.Controllers;

/// <summary>Logos: returns an image (image/png), so API Gateway treats image/* as binary (see infra LambdaStack).</summary>
public sealed class LogosController(IAlpacaMarketDataClient client, ILogger<LogosController> logger)
    : MarketDataControllerBase(client, logger)
{
    [HttpGet("v1beta1/logos/{symbol}")] public Task<IActionResult> GetLogo() => Forward();
}
