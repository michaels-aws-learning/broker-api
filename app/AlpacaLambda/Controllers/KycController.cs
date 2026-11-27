using AlpacaLambda.Alpaca;
using Microsoft.AspNetCore.Mvc;

namespace AlpacaLambda.Controllers;

/// <summary>KYC: CIP results and Onfido SDK.</summary>
public sealed class KycController(IAlpacaBrokerClient client, ILogger<KycController> logger)
    : BrokerControllerBase(client, logger)
{
    [HttpGet("v1/accounts/{account_id}/cip")] public Task<IActionResult> GetCip() => Forward();
    [HttpPost("v1/accounts/{account_id}/cip")] public Task<IActionResult> SubmitCip() => Forward();
    [HttpGet("v1/accounts/{account_id}/onfido/sdk/tokens")] public Task<IActionResult> GetOnfidoToken() => Forward();
    [HttpPatch("v1/accounts/{account_id}/onfido/sdk")] public Task<IActionResult> UpdateOnfidoOutcome() => Forward();
}
