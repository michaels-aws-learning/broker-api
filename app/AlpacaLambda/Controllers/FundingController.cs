using AlpacaLambda.Alpaca;
using Microsoft.AspNetCore.Mvc;

namespace AlpacaLambda.Controllers;

/// <summary>ACH relationships, recipient banks, transfers, JIT funding and sandbox wire testing.</summary>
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

    [HttpGet("v1/transfers/jit/ledgers")] public Task<IActionResult> ListJitLedgers() => Forward();
    [HttpGet("v1/transfers/jit/limits")] public Task<IActionResult> GetJitLimits() => Forward();
    [HttpGet("v1/transfers/jit/reports")] public Task<IActionResult> GetJitReports() => Forward();
    [HttpGet("v1/transfers/jit/{ledger_id}/balances")] public Task<IActionResult> GetJitLedgerBalances() => Forward();
    [HttpGet("v1/jit/settlements")] public Task<IActionResult> ListJitSettlements() => Forward();
    [HttpPost("v1/jit/settlements")] public Task<IActionResult> CreateJitSettlement() => Forward();
    [HttpGet("v1/jit/settlements/{settlement_id}")] public Task<IActionResult> GetJitSettlement() => Forward();

    /// <summary>Sandbox only: simulate an incoming wire. Alpaca returns 403 in production.</summary>
    [HttpPost("v1/testing/incoming_wires")] public Task<IActionResult> SimulateIncomingWire() => Forward();
}
