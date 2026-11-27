using AlpacaLambda.Alpaca;
using Microsoft.AspNetCore.Mvc;

namespace AlpacaLambda.Controllers;

/// <summary>Funding wallets (Alpaca v1beta).</summary>
public sealed class FundingWalletsController(IAlpacaBrokerClient client, ILogger<FundingWalletsController> logger)
    : BrokerControllerBase(client, logger)
{
    private const string Wallet = "v1beta/accounts/{account_id}/funding_wallet";

    [HttpPost("v1beta/accounts/funding_wallet")] public Task<IActionResult> BatchCreateFundingWallets() => Forward();
    [HttpGet(Wallet)] public Task<IActionResult> GetFundingWallet() => Forward();
    [HttpPost(Wallet)] public Task<IActionResult> CreateFundingWallet() => Forward();
    [HttpGet(Wallet + "/funding_details")] public Task<IActionResult> GetFundingDetails() => Forward();
    [HttpGet(Wallet + "/recipient_bank")] public Task<IActionResult> GetRecipientBank() => Forward();
    [HttpPost(Wallet + "/recipient_bank")] public Task<IActionResult> CreateRecipientBank() => Forward();
    [HttpDelete(Wallet + "/recipient_bank")] public Task<IActionResult> DeleteRecipientBank() => Forward();
    [HttpGet(Wallet + "/transfers")] public Task<IActionResult> ListTransfers() => Forward();
    [HttpGet(Wallet + "/transfers/{transfer_id}")] public Task<IActionResult> GetTransfer() => Forward();
    [HttpPost(Wallet + "/withdrawal")] public Task<IActionResult> CreateWithdrawal() => Forward();

    /// <summary>Sandbox only: simulate bank funding of a funding wallet.</summary>
    [HttpPost("v1beta/demo/banking/funding")] public Task<IActionResult> SimulateBankFunding() => Forward();
}
