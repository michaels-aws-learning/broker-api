using AlpacaLambda.Alpaca;
using Microsoft.AspNetCore.Mvc;

namespace AlpacaLambda.Controllers;

/// <summary>End-of-day reporting, cash interest and the fully-paid securities lending (FPSL) program.</summary>
public sealed class ReportingController(IAlpacaBrokerClient client, ILogger<ReportingController> logger)
    : BrokerControllerBase(client, logger)
{
    [HttpGet("v1/reporting/eod/positions")] public Task<IActionResult> GetEodPositions() => Forward();
    [HttpGet("v1/reporting/eod/aggregate_positions")] public Task<IActionResult> GetEodAggregatePositions() => Forward();
    [HttpGet("v1/reporting/eod/cash_interest")] public Task<IActionResult> GetEodCashInterest() => Forward();
    [HttpGet("v1/cash_interest/apr_tiers")] public Task<IActionResult> GetAprTiers() => Forward();

    [HttpGet("v1/fpsl/tiers")] public Task<IActionResult> GetFpslTiers() => Forward();
    [HttpGet("v1/fpsl/loans")] public Task<IActionResult> GetFpslLoans() => Forward();
    [HttpGet("v1/fpsl/analytics/{account_id}/loans")] public Task<IActionResult> GetFpslAccountLoans() => Forward();
}
