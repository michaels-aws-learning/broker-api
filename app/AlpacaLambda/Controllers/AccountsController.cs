using AlpacaLambda.Alpaca;
using Microsoft.AspNetCore.Mvc;

namespace AlpacaLambda.Controllers;

/// <summary>Accounts, account activities, options approvals, agreements and IRA.</summary>
public sealed class AccountsController(IAlpacaBrokerClient client, ILogger<AccountsController> logger)
    : BrokerControllerBase(client, logger)
{
    [HttpGet("v1/accounts")] public Task<IActionResult> ListAccounts() => Forward();
    [HttpPost("v1/accounts")] public Task<IActionResult> CreateAccount() => Forward();
    [HttpGet("v1/accounts/{account_id}")] public Task<IActionResult> GetAccount() => Forward();
    [HttpPatch("v1/accounts/{account_id}")] public Task<IActionResult> UpdateAccount() => Forward();
    [HttpPost("v1/accounts/{account_id}/actions/close")] public Task<IActionResult> CloseAccount() => Forward();

    [HttpGet("v1/trading/accounts/{account_id}/account")] public Task<IActionResult> GetTradingAccount() => Forward();

    [HttpGet("v1/accounts/activities")] public Task<IActionResult> ListActivities() => Forward();
    [HttpGet("v1/accounts/activities/{activity_type}")] public Task<IActionResult> ListActivitiesByType() => Forward();
    [HttpGet("v2beta1/accounts/{account_id}/events/activities/{event_id}")] public Task<IActionResult> GetActivityEvent() => Forward();

    [HttpGet("v1/accounts/options/approvals")] public Task<IActionResult> ListOptionsApprovals() => Forward();
    [HttpPost("v1/accounts/{account_id}/options/approval")] public Task<IActionResult> RequestOptionsApproval() => Forward();

    [HttpPost("v1/agreements")] public Task<IActionResult> CreateAgreement() => Forward();

    [HttpGet("v1/accounts/ira_excess_contributions")] public Task<IActionResult> ListIraExcessContributions() => Forward();
}
