using AlpacaLambda.Alpaca;
using Microsoft.AspNetCore.Mvc;

namespace AlpacaLambda.Controllers;

/// <summary>Rebalancing portfolios, subscriptions and runs.</summary>
public sealed class RebalancingController(IAlpacaBrokerClient client, ILogger<RebalancingController> logger)
    : BrokerControllerBase(client, logger)
{
    [HttpGet("v1/rebalancing/portfolios")] public Task<IActionResult> ListPortfolios() => Forward();
    [HttpPost("v1/rebalancing/portfolios")] public Task<IActionResult> CreatePortfolio() => Forward();
    [HttpGet("v1/rebalancing/portfolios/{portfolio_id}")] public Task<IActionResult> GetPortfolio() => Forward();
    [HttpPatch("v1/rebalancing/portfolios/{portfolio_id}")] public Task<IActionResult> UpdatePortfolio() => Forward();
    [HttpDelete("v1/rebalancing/portfolios/{portfolio_id}")] public Task<IActionResult> ArchivePortfolio() => Forward();

    [HttpGet("v1/rebalancing/subscriptions")] public Task<IActionResult> ListSubscriptions() => Forward();
    [HttpPost("v1/rebalancing/subscriptions")] public Task<IActionResult> CreateSubscription() => Forward();
    [HttpGet("v1/rebalancing/subscriptions/{subscription_id}")] public Task<IActionResult> GetSubscription() => Forward();
    [HttpDelete("v1/rebalancing/subscriptions/{subscription_id}")] public Task<IActionResult> DeleteSubscription() => Forward();

    [HttpGet("v1/rebalancing/runs")] public Task<IActionResult> ListRuns() => Forward();
    [HttpPost("v1/rebalancing/runs")] public Task<IActionResult> CreateRun() => Forward();
    [HttpGet("v1/rebalancing/runs/{run_id}")] public Task<IActionResult> GetRun() => Forward();
    [HttpDelete("v1/rebalancing/runs/{run_id}")] public Task<IActionResult> CancelRun() => Forward();
}
