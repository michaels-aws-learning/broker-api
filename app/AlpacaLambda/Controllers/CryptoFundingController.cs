using AlpacaLambda.Alpaca;
using Microsoft.AspNetCore.Mvc;

namespace AlpacaLambda.Controllers;

/// <summary>Crypto wallets, on-chain transfers, address whitelists and travel rule.</summary>
public sealed class CryptoFundingController(IAlpacaBrokerClient client, ILogger<CryptoFundingController> logger)
    : BrokerControllerBase(client, logger)
{
    private const string Wallets = "v1/accounts/{account_id}/wallets";

    [HttpGet(Wallets)] public Task<IActionResult> GetWallets() => Forward();
    [HttpGet(Wallets + "/transfers")] public Task<IActionResult> ListTransfers() => Forward();
    [HttpPost(Wallets + "/transfers")] public Task<IActionResult> CreateWithdrawal() => Forward();
    [HttpGet(Wallets + "/transfers/{transfer_id}")] public Task<IActionResult> GetTransfer() => Forward();
    [HttpGet(Wallets + "/whitelists")] public Task<IActionResult> ListWhitelistedAddresses() => Forward();
    [HttpPost(Wallets + "/whitelists")] public Task<IActionResult> CreateWhitelistedAddress() => Forward();
    [HttpDelete(Wallets + "/whitelists/{whitelisted_address_id}")] public Task<IActionResult> DeleteWhitelistedAddress() => Forward();
    [HttpPatch(Wallets + "/whitelists/{whitelisted_address_id}/travel-rule-info")] public Task<IActionResult> UpdateTravelRuleInfo() => Forward();

    [HttpGet("v1/wallets/fees/estimate")] public Task<IActionResult> EstimateFees() => Forward();
    [HttpGet("v1/wallets/travel-rule/vasps")] public Task<IActionResult> SearchVasps() => Forward();
}
