using System.Reflection;
using System.Security.Claims;
using AlpacaLambda.Controllers;
using Mallient.Common.Authorization;
using Mallient.Common.Errors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace AlpacaLambda.Tests;

/// <summary>
/// A validated caller may only reach routes for their own brokerage account: the {account_id} route value
/// must be one of the account ids in their token.
/// </summary>
public class AccountAuthorizationTests
{
    private const string Claim = "https://mallient.com/account_id";
    private const string Mine = "2f6b1a64-6f7e-4a4c-9c1b-0d2b8c1e5a11";
    private const string Theirs = "9a0c3d77-1b2e-4f5a-8c6d-7e8f9a0b1c2d";

    private static AuthorizationFilterContext Authorize(string? routeAccountId, params Claim[] claims)
    {
        var http = new DefaultHttpContext();
        http.Request.Path = routeAccountId == null ? "/api/v1/assets" : $"/api/v1/accounts/{routeAccountId}";

        var routeData = new RouteData();
        if (routeAccountId != null) routeData.Values[TokenAuthorizeAttribute.AccountIdRouteKey] = routeAccountId;

        var context = new AuthorizationFilterContext(
            new ActionContext(http, routeData, new ActionDescriptor()), new List<IFilterMetadata>());
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims.Append(new Claim("sub", "auth0|user")), "test"));

        new TokenAuthorizeAttribute { AccountIdClaimType = Claim }
            .AuthorizePrincipal(context, principal, token: "", NullLogger.Instance);
        return context;
    }

    private static void AssertForbidden(AuthorizationFilterContext context)
    {
        var result = Assert.IsType<ObjectResult>(context.Result);
        Assert.Equal(StatusCodes.Status403Forbidden, result.StatusCode);
        Assert.Equal(ErrorCodes.Forbidden, Assert.IsType<ProblemDetails>(result.Value).Extensions["errorCode"]);
    }

    [Fact]
    public void OwnAccountIsAllowed() =>
        Assert.Null(Authorize(Mine, new Claim(Claim, Mine)).Result);

    [Fact]
    public void AccountIdComparisonIgnoresCase() =>
        Assert.Null(Authorize(Mine.ToUpperInvariant(), new Claim(Claim, Mine)).Result);

    [Fact]
    public void AnotherAccountIsForbidden() =>
        AssertForbidden(Authorize(Theirs, new Claim(Claim, Mine)));

    [Fact]
    public void TokenWithoutAccountIdIsForbiddenOnAccountRoutes() =>
        AssertForbidden(Authorize(Mine));

    [Theory]
    [InlineData("[\"" + Mine + "\",\"" + Theirs + "\"]")]
    [InlineData(Mine + "," + Theirs)]
    public void MultipleAccountIdsInOneClaimAreAccepted(string claimValue)
    {
        Assert.Null(Authorize(Mine, new Claim(Claim, claimValue)).Result);
        Assert.Null(Authorize(Theirs, new Claim(Claim, claimValue)).Result);
        AssertForbidden(Authorize("00000000-0000-0000-0000-000000000000", new Claim(Claim, claimValue)));
    }

    [Fact]
    public void RoutesWithoutAnAccountAreNotRestricted() =>
        Assert.Null(Authorize(null).Result);

    /// <summary>
    /// Every route that carries account data names the account as {account_id}, so the check above applies.
    /// Any broker route without it must be one of these general (non-account) routes.
    /// </summary>
    private static readonly HashSet<string> RoutesWithoutAccount = new()
    {
        "POST /v1/accounts", "POST /v1/agreements",
        "GET /v1/assets", "GET /v1/assets/{symbol_or_asset_id}", "GET /v1/assets/entry-requirements",
        "GET /v1/assets/fixed_income/us_treasuries", "GET /v1/assets/fixed_income/us_corporates",
        "GET /v1/options/contracts", "GET /v1/options/contracts/{symbol_or_id}", "GET /v1beta1/logos/{symbol}",
        "GET /v1/calendar", "GET /v1/clock", "GET /v2/calendar/{market}", "GET /v2/clock", "GET /v1/country-info",
        "GET /v1/ipos", "GET /v1/ipos/{offering_reference}",
        "GET /v1/corporate_actions/announcements", "GET /v1/corporate_actions/announcements/{id}",
        "GET /v1/wallets/fees/estimate", "GET /v1/wallets/travel-rule/vasps",
        "GET /v1/cash_interest/apr_tiers", "GET /v1/fpsl/tiers", "GET /v1beta1/acats/contrabrokers",
        "GET /v1/oauth/clients/{client_id}", "POST /v1/oauth/authorize", "POST /v1/oauth/token",
        "POST /v1/testing/incoming_wires", "POST /v1beta/demo/banking/funding",
    };

    [Fact]
    public void EveryOtherBrokerRouteIsScopedToAnAccount()
    {
        var unscoped = typeof(BrokerControllerBase).Assembly.GetTypes()
            .Where(t => t.IsSubclassOf(typeof(BrokerControllerBase)) && !t.IsAbstract)
            .SelectMany(t => t.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            .SelectMany(m => m.GetCustomAttributes<HttpMethodAttribute>())
            .SelectMany(a => a.HttpMethods.Select(v => $"{v.ToUpperInvariant()} /{a.Template}"))
            .Where(op => !op.Contains("{" + TokenAuthorizeAttribute.AccountIdRouteKey + "}"))
            .Where(op => !RoutesWithoutAccount.Contains(op))
            .OrderBy(op => op)
            .ToList();

        Assert.True(unscoped.Count == 0,
            "Broker routes with no {account_id} that are not known general routes:\n" + string.Join("\n", unscoped));
    }
}
