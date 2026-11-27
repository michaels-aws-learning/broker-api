using AlpacaLambda.Alpaca;
using Microsoft.AspNetCore.Mvc;

namespace AlpacaLambda.Controllers;

/// <summary>Calendar, clock, country info, IPOs and (deprecated) corporate action announcements.</summary>
public sealed class MarketInfoController(IAlpacaBrokerClient client, ILogger<MarketInfoController> logger)
    : BrokerControllerBase(client, logger)
{
    [HttpGet("v1/calendar")] public Task<IActionResult> GetCalendarV1() => Forward();
    [HttpGet("v1/clock")] public Task<IActionResult> GetClockV1() => Forward();
    [HttpGet("v2/calendar/{market}")] public Task<IActionResult> GetCalendar() => Forward();
    [HttpGet("v2/clock")] public Task<IActionResult> GetClock() => Forward();

    [HttpGet("v1/country-info")] public Task<IActionResult> GetCountryInfo() => Forward();

    [HttpGet("v1/ipos")] public Task<IActionResult> ListIpos() => Forward();
    [HttpGet("v1/ipos/{offering_reference}")] public Task<IActionResult> GetIpo() => Forward();

    // Deprecated by Alpaca in favour of the Market Data API corporate actions endpoint.
    [HttpGet("v1/corporate_actions/announcements")] public Task<IActionResult> ListCorporateActionAnnouncements() => Forward();
    [HttpGet("v1/corporate_actions/announcements/{id}")] public Task<IActionResult> GetCorporateActionAnnouncement() => Forward();
}
