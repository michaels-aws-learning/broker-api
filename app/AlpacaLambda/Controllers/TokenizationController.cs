using AlpacaLambda.Alpaca;
using Microsoft.AspNetCore.Mvc;

namespace AlpacaLambda.Controllers;

public sealed class TokenizationController(IAlpacaBrokerClient client, ILogger<TokenizationController> logger)
    : BrokerControllerBase(client, logger)
{
    private const string Tokenization = "v1/accounts/{account_id}/tokenization";

    [HttpPost(Tokenization + "/mint")] public Task<IActionResult> Mint() => Forward();
    [HttpPost(Tokenization + "/callback/mint")] public Task<IActionResult> MintCallback() => Forward();
    [HttpPost(Tokenization + "/callback/redeem")] public Task<IActionResult> RedeemCallback() => Forward();
    [HttpGet(Tokenization + "/requests")] public Task<IActionResult> ListRequests() => Forward();
    [HttpGet(Tokenization + "/requests/{tokenization_request_id}")] public Task<IActionResult> GetRequest() => Forward();
    [HttpGet(Tokenization + "/requests:by_client_request_id")] public Task<IActionResult> GetRequestByClientRequestId() => Forward();
    [HttpGet(Tokenization + "/requests:by_issuer_request_id")] public Task<IActionResult> GetRequestByIssuerRequestId() => Forward();
}
