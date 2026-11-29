using MarketDataLambda.Alpaca;
using Microsoft.AspNetCore.Mvc;

namespace MarketDataLambda.Controllers;

/// <summary>Crypto (v1beta3): per-location (e.g. <c>us</c>) bars, quotes, trades, orderbooks and snapshots.</summary>
public sealed class CryptoController(IAlpacaMarketDataClient client, ILogger<CryptoController> logger)
    : MarketDataControllerBase(client, logger)
{
    private const string Loc = "v1beta3/crypto/{loc}";

    [HttpGet(Loc + "/bars")] public Task<IActionResult> GetBars() => Forward();
    [HttpGet(Loc + "/quotes")] public Task<IActionResult> GetQuotes() => Forward();
    [HttpGet(Loc + "/trades")] public Task<IActionResult> GetTrades() => Forward();
    [HttpGet(Loc + "/snapshots")] public Task<IActionResult> GetSnapshots() => Forward();
    [HttpGet(Loc + "/latest/bars")] public Task<IActionResult> GetLatestBars() => Forward();
    [HttpGet(Loc + "/latest/orderbooks")] public Task<IActionResult> GetLatestOrderbooks() => Forward();
    [HttpGet(Loc + "/latest/quotes")] public Task<IActionResult> GetLatestQuotes() => Forward();
    [HttpGet(Loc + "/latest/trades")] public Task<IActionResult> GetLatestTrades() => Forward();
}
