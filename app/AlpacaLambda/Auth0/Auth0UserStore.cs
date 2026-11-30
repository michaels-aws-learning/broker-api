using System.Text.Json;
using Auth0.ManagementApi;

namespace AlpacaLambda.Auth0;

/// <summary>Reads and writes the brokerage account link on the caller's Auth0 user (<c>app_metadata</c>).</summary>
public interface IAuth0UserStore
{
    /// <summary>The Alpaca account id already linked to the user, or null when there is none.</summary>
    Task<string?> GetAlpacaAccountIdAsync(string userId, CancellationToken ct);

    /// <summary>Saves the Alpaca account on the user's app_metadata (other app_metadata keys are kept).</summary>
    Task LinkAlpacaAccountAsync(string userId, string accountId, string? accountNumber, CancellationToken ct);
}

public sealed class Auth0UserStore(IManagementApiClient management) : IAuth0UserStore
{
    /// <summary>app_metadata key holding the Alpaca account id (UUID). Copy it into the access token with an Auth0 Action.</summary>
    public const string AccountIdKey = "alpaca_account_id";
    public const string AccountNumberKey = "alpaca_account_number";
    public const string OnboardingStatusKey = "onboarding_status";
    public const string OnboardingComplete = "complete";

    public async Task<string?> GetAlpacaAccountIdAsync(string userId, CancellationToken ct)
    {
        var user = await management.Users.GetAsync(userId, new GetUserRequestParameters(), options: null, cancellationToken: ct);
        if (user.AppMetadata == null || !user.AppMetadata.TryGetValue(AccountIdKey, out var value) || value == null)
            return null;

        var id = value is JsonElement { ValueKind: JsonValueKind.String } json ? json.GetString() : value.ToString();
        return string.IsNullOrWhiteSpace(id) ? null : id;
    }

    public async Task LinkAlpacaAccountAsync(string userId, string accountId, string? accountNumber, CancellationToken ct)
    {
        // Auth0 merges top-level app_metadata keys on PATCH, so this does not wipe other keys.
        var metadata = new Dictionary<string, object>
        {
            [AccountIdKey] = accountId,
            [OnboardingStatusKey] = OnboardingComplete,
        };
        if (!string.IsNullOrWhiteSpace(accountNumber))
            metadata[AccountNumberKey] = accountNumber;

        await management.Users.UpdateAsync(userId, new UpdateUserRequestContent { AppMetadata = metadata }, options: null, cancellationToken: ct);
    }
}

/// <summary>
/// Supplies Management API tokens via Auth0's client-credentials provider (which caches and renews them),
/// created on first use so credentials are only read from Secrets Manager when Auth0 is actually called.
/// </summary>
internal sealed class LazyClientCredentialsTokenProvider(Auth0CredentialsProvider credentials, string domain) : ITokenProvider
{
    private ClientCredentialsTokenProvider? _inner;

    public async Task<string> GetTokenAsync(CancellationToken cancellationToken)
    {
        var inner = _inner;
        if (inner == null)
        {
            var creds = await credentials.GetAsync(cancellationToken);
            Interlocked.CompareExchange(ref _inner, new ClientCredentialsTokenProvider(domain, creds.ClientId, creds.ClientSecret), null);
            inner = _inner!;
        }
        return await inner.GetTokenAsync(cancellationToken);
    }
}
