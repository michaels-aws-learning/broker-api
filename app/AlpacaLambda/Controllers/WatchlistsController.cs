using AlpacaLambda.Alpaca;
using Microsoft.AspNetCore.Mvc;

namespace AlpacaLambda.Controllers;

public sealed class WatchlistsController(IAlpacaBrokerClient client, ILogger<WatchlistsController> logger)
    : BrokerControllerBase(client, logger)
{
    private const string Watchlists = "v1/trading/accounts/{account_id}/watchlists";

    [HttpGet(Watchlists)] public Task<IActionResult> ListWatchlists() => Forward();
    [HttpPost(Watchlists)] public Task<IActionResult> CreateWatchlist() => Forward();
    [HttpGet(Watchlists + "/{watchlist_id}")] public Task<IActionResult> GetWatchlist() => Forward();
    [HttpPut(Watchlists + "/{watchlist_id}")] public Task<IActionResult> UpdateWatchlist() => Forward();
    [HttpPost(Watchlists + "/{watchlist_id}")] public Task<IActionResult> AddAssetToWatchlist() => Forward();
    [HttpDelete(Watchlists + "/{watchlist_id}")] public Task<IActionResult> DeleteWatchlist() => Forward();
    [HttpDelete(Watchlists + "/{watchlist_id}/{symbol}")] public Task<IActionResult> RemoveAssetFromWatchlist() => Forward();
}
