using AlpacaLambda.Alpaca;
using Microsoft.AspNetCore.Mvc;

namespace AlpacaLambda.Controllers;

/// <summary>OAuth client lookup, authorization and token issuance for third-party apps.</summary>
public sealed class OAuthController(IAlpacaBrokerClient client, ILogger<OAuthController> logger)
    : BrokerControllerBase(client, logger)
{
    [HttpGet("v1/oauth/clients/{client_id}")] public Task<IActionResult> GetClient() => Forward();
    [HttpPost("v1/oauth/authorize")] public Task<IActionResult> Authorize() => Forward();
    [HttpPost("v1/oauth/token")] public Task<IActionResult> IssueToken() => Forward();
}
