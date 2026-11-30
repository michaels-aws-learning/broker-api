using AlpacaLambda.Alpaca;
using Microsoft.AspNetCore.Mvc;

namespace AlpacaLambda.Controllers;

/// <summary>
/// ACH relationships, recipient banks, transfers and sandbox wire testing. Firm-wide JIT funding
/// (ledgers, limits, reports, settlements) is intentionally omitted.
/// </summary>
public sealed class FundingController(IAlpacaBrokerClient client, ILogger<FundingController> logger)
    : BrokerControllerBase(client, logger)
{
    [HttpGet("v1/accounts/{account_id}/ach_relationships")] public Task<IActionResult> ListAchRelationships() => Forward();
    [HttpPost("v1/accounts/{account_id}/ach_relationships")] public Task<IActionResult> CreateAchRelationship() => Forward();
    [HttpDelete("v1/accounts/{account_id}/ach_relationships/{ach_relationship_id}")] public Task<IActionResult> DeleteAchRelationship() => Forward();

    [HttpGet("v1/accounts/{account_id}/recipient_banks")] public Task<IActionResult> ListRecipientBanks() => Forward();
    [HttpPost("v1/accounts/{account_id}/recipient_banks")] public Task<IActionResult> CreateRecipientBank() => Forward();
    [HttpDelete("v1/accounts/{account_id}/recipient_banks/{bank_id}")] public Task<IActionResult> DeleteRecipientBank() => Forward();

    [HttpGet("v1/accounts/{account_id}/transfers")] public Task<IActionResult> ListTransfers() => Forward();
    [HttpPost("v1/accounts/{account_id}/transfers")] public Task<IActionResult> CreateTransfer() => Forward();
    [HttpDelete("v1/accounts/{account_id}/transfers/{transfer_id}")] public Task<IActionResult> CancelTransfer() => Forward();

    /// <summary>Sandbox only: simulate an incoming wire. Alpaca returns 403 in production.</summary>
    [HttpPost("v1/testing/incoming_wires")] public Task<IActionResult> SimulateIncomingWire() => Forward();
}
