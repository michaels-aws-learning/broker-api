using AlpacaLambda.Alpaca;
using Microsoft.AspNetCore.Mvc;

namespace AlpacaLambda.Controllers;

/// <summary>Assets, fixed income, options contracts and logos.</summary>
public sealed class AssetsController(IAlpacaBrokerClient client, ILogger<AssetsController> logger)
    : BrokerControllerBase(client, logger)
{
    [HttpGet("v1/assets")] public Task<IActionResult> ListAssets() => Forward();
    [HttpGet("v1/assets/{symbol_or_asset_id}")] public Task<IActionResult> GetAsset() => Forward();
    [HttpGet("v1/assets/entry-requirements")] public Task<IActionResult> GetEntryRequirements() => Forward();
    [HttpGet("v1/assets/fixed_income/us_treasuries")] public Task<IActionResult> ListUsTreasuries() => Forward();
    [HttpGet("v1/assets/fixed_income/us_corporates")] public Task<IActionResult> ListUsCorporates() => Forward();

    [HttpGet("v1/options/contracts")] public Task<IActionResult> ListOptionContracts() => Forward();
    [HttpGet("v1/options/contracts/{symbol_or_id}")] public Task<IActionResult> GetOptionContract() => Forward();

    /// <summary>Returns a binary image; API Gateway needs binary media types enabled to serve it.</summary>
    [HttpGet("v1beta1/logos/{symbol}")] public Task<IActionResult> GetLogo() => Forward();
}
