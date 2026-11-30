using AlpacaLambda.Alpaca;
using Microsoft.AspNetCore.Mvc;

namespace AlpacaLambda.Controllers;

/// <summary>
/// Cash interest tiers and the fully-paid securities lending (FPSL) program. Firm-wide end-of-day reports
/// (positions, aggregate positions, cash interest) and the all-accounts FPSL loans list are intentionally omitted.
/// </summary>
public sealed class ReportingController(IAlpacaBrokerClient client, ILogger<ReportingController> logger)
    : BrokerControllerBase(client, logger)
{
    [HttpGet("v1/cash_interest/apr_tiers")] public Task<IActionResult> GetAprTiers() => Forward();

    [HttpGet("v1/fpsl/tiers")] public Task<IActionResult> GetFpslTiers() => Forward();
    [HttpGet("v1/fpsl/analytics/{account_id}/loans")] public Task<IActionResult> GetFpslAccountLoans() => Forward();
}
