using MarketDataLambda.Alpaca;
using Microsoft.AspNetCore.Mvc;

namespace MarketDataLambda.Controllers;

/// <summary>
/// Corporate actions. The SSE stream (<c>/v1beta1/events/corporate-actions</c>) is intentionally not exposed:
/// API Gateway + Lambda buffers responses and times out after 29s.
/// </summary>
public sealed class CorporateActionsController(IAlpacaMarketDataClient client, ILogger<CorporateActionsController> logger)
    : MarketDataControllerBase(client, logger)
{
    [HttpGet("v1/corporate-actions")] public Task<IActionResult> GetCorporateActions() => Forward();
}
