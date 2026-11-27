using AlpacaLambda.Alpaca;
using Microsoft.AspNetCore.Mvc;

namespace AlpacaLambda.Controllers;

/// <summary>Instant funding transfers, limits, reports and settlements.</summary>
public sealed class InstantFundingController(IAlpacaBrokerClient client, ILogger<InstantFundingController> logger)
    : BrokerControllerBase(client, logger)
{
    [HttpGet("v1/instant_funding")] public Task<IActionResult> List() => Forward();
    [HttpPost("v1/instant_funding")] public Task<IActionResult> Create() => Forward();
    [HttpGet("v1/instant_funding/{instant_funding_id}")] public Task<IActionResult> Get() => Forward();
    [HttpDelete("v1/instant_funding/{instant_funding_id}")] public Task<IActionResult> Cancel() => Forward();
    [HttpGet("v1/instant_funding/limits")] public Task<IActionResult> GetLimits() => Forward();
    [HttpGet("v1/instant_funding/limits/accounts")] public Task<IActionResult> GetAccountLimits() => Forward();
    [HttpGet("v1/instant_funding/reports")] public Task<IActionResult> GetReports() => Forward();
    [HttpGet("v1/instant_funding/settlements")] public Task<IActionResult> ListSettlements() => Forward();
    [HttpPost("v1/instant_funding/settlements")] public Task<IActionResult> CreateSettlement() => Forward();
    [HttpGet("v1/instant_funding/settlements/{settlement_id}")] public Task<IActionResult> GetSettlement() => Forward();
}
