using System.Text.Json;
using AlpacaLambda.Alpaca;
using AlpacaLambda.Auth0;
using Mallient.Common.Authorization;
using Mallient.Common.Errors;
using Microsoft.AspNetCore.Mvc;

namespace AlpacaLambda.Controllers;

/// <summary>
/// Accounts, account activity events, options approval and agreements. Only single-account routes are exposed;
/// list-all routes (accounts, activities, options approvals, IRA excess contributions) are intentionally omitted.
/// </summary>
public sealed class AccountsController(IAlpacaBrokerClient client, IAuth0UserStore users, ILogger<AccountsController> logger)
    : BrokerControllerBase(client, logger)
{
    /// <summary>
    /// Onboarding: creates the caller's Alpaca account and links it to their Auth0 user (app_metadata
    /// alpaca_account_id / alpaca_account_number / onboarding_status). One account per user: 409 if already linked.
    /// The response is Alpaca's own. The caller must fetch a new access token to get the account id claim.
    /// </summary>
    [HttpPost("v1/accounts")]
    public async Task<IActionResult> CreateAccount()
    {
        var ct = HttpContext.RequestAborted;
        var userId = TokenAuthorizeAttribute.GetUserId(User);
        if (string.IsNullOrWhiteSpace(userId))
            return ApiProblem.Result(HttpContext, StatusCodes.Status401Unauthorized, ErrorCodes.Unauthorized);

        string? existing;
        try
        {
            existing = await users.GetAlpacaAccountIdAsync(userId, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException and not UpstreamConfigurationException)
        {
            logger.LogError(ex, "Could not read Auth0 user {UserId} before creating an Alpaca account", userId);
            return ApiProblem.Result(HttpContext, StatusCodes.Status503ServiceUnavailable, ErrorCodes.AuthServiceUnavailable);
        }

        if (existing != null)
        {
            logger.LogInformation("Auth0 user {UserId} already has Alpaca account {AccountId}; not creating another", userId, existing);
            return ApiProblem.Result(HttpContext, StatusCodes.Status409Conflict, ErrorCodes.AccountAlreadyExists);
        }

        return await Forward((body, _) => LinkAccount(userId, body));
    }

    /// <summary>Saves the new account on the Auth0 user. Returns null (pass Alpaca's response through) on success.</summary>
    private async Task<IActionResult?> LinkAccount(string userId, byte[] body)
    {
        var (accountId, accountNumber) = ReadAccount(body);
        if (accountId == null)
        {
            logger.LogError("Alpaca created an account for Auth0 user {UserId} but the response has no id; it was not linked", userId);
            return ApiProblem.Result(HttpContext, StatusCodes.Status502BadGateway, ErrorCodes.AccountLinkFailed);
        }

        try
        {
            // Not the request's token: the Alpaca account exists now, so finish linking even if the caller disconnects.
            await users.LinkAlpacaAccountAsync(userId, accountId, accountNumber, CancellationToken.None);
        }
        catch (Exception ex)
        {
            // Needs manual repair: set app_metadata.alpaca_account_id on the user. Logged at error with both ids.
            logger.LogError(ex, "Created Alpaca account {AccountId} ({AccountNumber}) but failed to link it to Auth0 user {UserId}",
                accountId, accountNumber, userId);
            return ApiProblem.Result(HttpContext, StatusCodes.Status502BadGateway, ErrorCodes.AccountLinkFailed);
        }

        logger.LogInformation("Linked Alpaca account {AccountId} ({AccountNumber}) to Auth0 user {UserId}", accountId, accountNumber, userId);
        return null;
    }

    /// <summary>Reads <c>id</c> and <c>account_number</c> from Alpaca's account response.</summary>
    internal static (string? Id, string? AccountNumber) ReadAccount(byte[] body)
    {
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return (null, null);

            static string? Str(JsonElement root, string name) =>
                root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(v.GetString())
                    ? v.GetString()
                    : null;

            return (Str(doc.RootElement, "id"), Str(doc.RootElement, "account_number"));
        }
        catch (JsonException)
        {
            return (null, null);
        }
    }

    [HttpGet("v1/accounts/{account_id}")] public Task<IActionResult> GetAccount() => Forward();
    [HttpPatch("v1/accounts/{account_id}")] public Task<IActionResult> UpdateAccount() => Forward();
    [HttpPost("v1/accounts/{account_id}/actions/close")] public Task<IActionResult> CloseAccount() => Forward();

    [HttpGet("v1/trading/accounts/{account_id}/account")] public Task<IActionResult> GetTradingAccount() => Forward();

    [HttpGet("v2beta1/accounts/{account_id}/events/activities/{event_id}")] public Task<IActionResult> GetActivityEvent() => Forward();

    [HttpPost("v1/accounts/{account_id}/options/approval")] public Task<IActionResult> RequestOptionsApproval() => Forward();

    [HttpPost("v1/agreements")] public Task<IActionResult> CreateAgreement() => Forward();
}
