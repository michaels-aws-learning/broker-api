using AlpacaLambda.Alpaca;
using Microsoft.AspNetCore.Mvc;

namespace AlpacaLambda.Controllers;

/// <summary>ACATS account transfers (Alpaca v1beta1).</summary>
public sealed class AcatsController(IAlpacaBrokerClient client, ILogger<AcatsController> logger)
    : BrokerControllerBase(client, logger)
{
    [HttpGet("v1beta1/acats")] public Task<IActionResult> ListAcats() => Forward();
    [HttpGet("v1beta1/acats/contrabrokers")] public Task<IActionResult> ListContraBrokers() => Forward();
    [HttpGet("v1beta1/acats/{account_id}")] public Task<IActionResult> ListAccountAcats() => Forward();
    [HttpPost("v1beta1/acats/{account_id}")] public Task<IActionResult> CreateAcats() => Forward();
    [HttpGet("v1beta1/acats/{account_id}/{acats_id}")] public Task<IActionResult> GetAcats() => Forward();
    [HttpGet("v1beta1/acats/{account_id}/{acats_id}/assets")] public Task<IActionResult> ListAcatsAssets() => Forward();
}
