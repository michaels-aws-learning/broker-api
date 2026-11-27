using AlpacaLambda.Alpaca;
using Microsoft.AspNetCore.Mvc;

namespace AlpacaLambda.Controllers;

/// <summary>Orders, positions, options exercise, trading limits, account configuration and portfolio history.</summary>
public sealed class TradingController(IAlpacaBrokerClient client, ILogger<TradingController> logger)
    : BrokerControllerBase(client, logger)
{
    private const string Account = "v1/trading/accounts/{account_id}";

    [HttpGet(Account + "/orders")] public Task<IActionResult> ListOrders() => Forward();
    [HttpPost(Account + "/orders")] public Task<IActionResult> CreateOrder() => Forward();
    [HttpDelete(Account + "/orders")] public Task<IActionResult> CancelAllOrders() => Forward();
    [HttpGet(Account + "/orders/{order_id}")] public Task<IActionResult> GetOrder() => Forward();
    [HttpPatch(Account + "/orders/{order_id}")] public Task<IActionResult> ReplaceOrder() => Forward();
    [HttpDelete(Account + "/orders/{order_id}")] public Task<IActionResult> CancelOrder() => Forward();
    [HttpPost(Account + "/orders/estimation")] public Task<IActionResult> EstimateOrder() => Forward();
    [HttpGet(Account + "/orders:by_client_order_id")] public Task<IActionResult> GetOrderByClientOrderId() => Forward();

    [HttpGet(Account + "/positions")] public Task<IActionResult> ListPositions() => Forward();
    [HttpDelete(Account + "/positions")] public Task<IActionResult> CloseAllPositions() => Forward();
    [HttpGet(Account + "/positions/{symbol_or_asset_id}")] public Task<IActionResult> GetPosition() => Forward();
    [HttpDelete(Account + "/positions/{symbol_or_asset_id}")] public Task<IActionResult> ClosePosition() => Forward();
    [HttpPost(Account + "/positions/{symbol_or_contract_id}/exercise")] public Task<IActionResult> ExerciseOption() => Forward();
    [HttpPost(Account + "/positions/{symbol_or_contract_id}/do-not-exercise")] public Task<IActionResult> DoNotExerciseOption() => Forward();

    [HttpGet(Account + "/limits")] public Task<IActionResult> GetTradingLimits() => Forward();
    [HttpPatch(Account + "/account/configurations")] public Task<IActionResult> UpdateAccountConfigurations() => Forward();
    [HttpGet(Account + "/account/portfolio/history")] public Task<IActionResult> GetPortfolioHistory() => Forward();

    /// <summary>Deprecated by Alpaca in favour of GET v1/reporting/eod/positions.</summary>
    [HttpGet("v1/accounts/positions")] public Task<IActionResult> ListAllAccountPositions() => Forward();
}
