using AlpacaLambda.Alpaca;
using Microsoft.AspNetCore.Mvc;

namespace AlpacaLambda.Controllers;

/// <summary>Cash and security journals between accounts.</summary>
public sealed class JournalsController(IAlpacaBrokerClient client, ILogger<JournalsController> logger)
    : BrokerControllerBase(client, logger)
{
    [HttpGet("v1/journals")] public Task<IActionResult> ListJournals() => Forward();
    [HttpPost("v1/journals")] public Task<IActionResult> CreateJournal() => Forward();
    [HttpGet("v1/journals/{journal_id}")] public Task<IActionResult> GetJournal() => Forward();
    [HttpDelete("v1/journals/{journal_id}")] public Task<IActionResult> CancelJournal() => Forward();
    [HttpPost("v1/journals/batch")] public Task<IActionResult> CreateBatchJournal() => Forward();
    [HttpPost("v1/journals/reverse_batch")] public Task<IActionResult> CreateReverseBatchJournal() => Forward();
}
