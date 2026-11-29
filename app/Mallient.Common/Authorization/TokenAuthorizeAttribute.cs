using Mallient.Common.Errors;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Text.Json;

namespace Mallient.Common.Authorization;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false)]
public sealed class TokenAuthorizeAttribute : Attribute, IAsyncAuthorizationFilter
{
    // ---- configure these per environment ----
    public string Authority { get; init; } =
        Environment.GetEnvironmentVariable("AUTHORITY") ?? "https://dev-zgvcq8szzwfk74wn.us.auth0.com";

    // Use env-var so dev/prod can differ cleanly
    public string? ApiAudience { get; init; } =
        Environment.GetEnvironmentVariable("AUDIENCE") ?? "https://dev-zgvcq8szzwfk74wn.us.auth0.com/api/v2/";

    // Optional: if you also want to accept another audience (e.g., legacy)
    //public string? ClientIdAudience { get; init; } = Environment.GetEnvironmentVariable("AUDIENCE");

    // Optional nested Mallient JWT (unchanged behavior)
    public string? MallientNestedHmacSecret { get; init; } = null;

    // Treat constructor params as REQUIRED PERMISSIONS now
    public string[] Permissions { get; }
    public bool RequireAll { get; init; } = false;

    public TokenAuthorizeAttribute(params string[] permissions) =>
        Permissions = permissions ?? Array.Empty<string>();

    // ---- OIDC config cache (ConfigurationManager caches and refreshes the discovery doc / JWKS itself) ----
    private static readonly object _sync = new();
    private static ConfigurationManager<OpenIdConnectConfiguration>? _cm;

    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var http = context.HttpContext;
        var logger = (ILogger?)http.RequestServices?.GetService<ILogger<TokenAuthorizeAttribute>>() ?? NullLogger.Instance;

        var token = ReadBearerToken(http.Request);
        if (token == null)
        {
            context.Result = Unauthorized(http, ErrorCodes.Unauthorized);
            return;
        }

        // Auth0 returns an encrypted (JWE, 5-segment) access token when the client asks for one without an
        // audience. It is only usable at Auth0's /userinfo and can never be validated here, so say so clearly
        // instead of failing later with "IDX10609: Decryption failed".
        if (IsEncryptedToken(token))
        {
            logger.LogWarning(
                "Rejected bearer token: it is an encrypted (JWE) token, not a signed JWT. The client requested the " +
                "access token without an audience; it must request it with audience {Audience} (issuer {Authority}). {Method} {Path}",
                ApiAudience, Authority, http.Request.Method, http.Request.Path.Value);
            context.Result = Unauthorized(http, ErrorCodes.InvalidToken, EncryptedTokenDescription);
            return;
        }

        ClaimsPrincipal? principal;
        try
        {
            principal = await ValidateTokenAsync(token, logger, http.RequestAborted);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Discovery document / signing keys could not be loaded: our problem, not the caller's.
            logger.LogError(ex, "Unable to load OpenID configuration from {Authority}", Authority);
            context.Result = ApiProblem.Result(http, StatusCodes.Status503ServiceUnavailable, ErrorCodes.AuthServiceUnavailable);
            return;
        }

        if (principal == null)
        {
            context.Result = Unauthorized(http, ErrorCodes.InvalidToken);
            return;
        }

        if (Permissions.Length == 0) return; // no specific permission required

        var userPerms = GetPermissions(principal, token);
        bool ok = RequireAll
            ? Permissions.All(p => userPerms.Contains(p, StringComparer.OrdinalIgnoreCase))
            : Permissions.Any(p => userPerms.Contains(p, StringComparer.OrdinalIgnoreCase));

        if (!ok)
        {
            logger.LogInformation("Caller {Subject} lacks required permission(s) {Permissions} for {Method} {Path}",
                principal.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? principal.FindFirst("sub")?.Value,
                string.Join(RequireAll ? " and " : " or ", Permissions), http.Request.Method, http.Request.Path.Value);

            context.Result = ApiProblem.Result(http, StatusCodes.Status403Forbidden, ErrorCodes.Forbidden);
        }
    }

    private static string? ReadBearerToken(HttpRequest request)
    {
        var header = request.Headers.Authorization.FirstOrDefault();
        if (string.IsNullOrWhiteSpace(header)) return null;

        const string scheme = "Bearer ";
        if (!header.StartsWith(scheme, StringComparison.OrdinalIgnoreCase)) return null;

        var token = header[scheme.Length..].Trim();
        return token.Length == 0 ? null : token;
    }

    /// <summary>RFC 6750 error_description for an encrypted token. Deliberately names no audience or issuer values.</summary>
    internal const string EncryptedTokenDescription =
        "The access token is encrypted (JWE). Request the access token with this API's audience.";

    /// <summary>A JWE compact token has 5 segments (header.key.iv.ciphertext.tag); a signed JWT has 3.</summary>
    internal static bool IsEncryptedToken(string token) => token.Count(c => c == '.') == 4;

    private static Microsoft.AspNetCore.Mvc.ObjectResult Unauthorized(HttpContext http, string errorCode, string? description = null)
    {
        http.Response.Headers.WWWAuthenticate = errorCode != ErrorCodes.InvalidToken
            ? "Bearer"
            : description == null
                ? "Bearer error=\"invalid_token\""
                : $"Bearer error=\"invalid_token\", error_description=\"{description}\"";
        return ApiProblem.Result(http, StatusCodes.Status401Unauthorized, errorCode);
    }

    /// <summary>
    /// Unverified issuer/audience/expiry/algorithm of a rejected token, for the log line. IdentityModel hides
    /// these values as PII in its exception messages, which leaves "wrong audience" and "expired" indistinguishable.
    /// None of them is secret (they are readable by anyone holding the token); the signature and claims are not logged.
    /// </summary>
    private static string DescribeUnverified(JwtSecurityTokenHandler handler, string token)
    {
        try
        {
            var jwt = handler.ReadJwtToken(token);
            return $"iss={jwt.Issuer}, aud=[{string.Join(", ", jwt.Audiences)}], exp={jwt.ValidTo:O}, alg={jwt.Header.Alg}";
        }
        catch (Exception ex) when (ex is ArgumentException or SecurityTokenException)
        {
            return "unreadable";
        }
    }

    /// <summary>
    /// Returns the validated principal, or null when the token itself is bad (malformed, expired, wrong
    /// audience/issuer/signature). Throws when the identity provider's configuration cannot be loaded.
    /// </summary>
    private async Task<ClaimsPrincipal?> ValidateTokenAsync(string token, ILogger logger, CancellationToken ct)
    {
        var handler = new JwtSecurityTokenHandler();
        if (!handler.CanReadToken(token))
        {
            logger.LogInformation("Rejected bearer token: not a readable JWT");
            return null;
        }

        var cm = GetConfigurationManager(Authority);
        var cfg = await cm.GetConfigurationAsync(ct);

        var validAudiences = new List<string>();
        if (!string.IsNullOrWhiteSpace(ApiAudience)) validAudiences.Add(ApiAudience.Trim());
        //if (!string.IsNullOrWhiteSpace(ClientIdAudience)) validAudiences.Add(ClientIdAudience!.Trim());

        // accept both with and without trailing slash
        validAudiences = validAudiences
            .SelectMany(a => new[] { a.TrimEnd('/'), a.TrimEnd('/') + "/" })
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var parameters = new TokenValidationParameters
        {
            ValidIssuers = new[] { Authority.TrimEnd('/'), Authority.TrimEnd('/') + "/" },
            ValidAudiences = validAudiences,
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,                  // enforce exp
            ClockSkew = TimeSpan.FromMinutes(2),
            ValidateIssuerSigningKey = true,
            IssuerSigningKeys = cfg.SigningKeys,
            NameClaimType = "name",
            RoleClaimType = "permissions"             // lets built-ins treat permissions like roles if needed
        };

        try
        {
            return handler.ValidateToken(token, parameters, out _);
        }
        catch (SecurityTokenSignatureKeyNotFoundException)
        {
            // Signing key rotated since we cached the JWKS: refresh once and retry.
            cm.RequestRefresh();
            var refreshed = await cm.GetConfigurationAsync(ct);
            parameters.IssuerSigningKeys = refreshed.SigningKeys;

            try
            {
                return handler.ValidateToken(token, parameters, out _);
            }
            catch (Exception ex) when (ex is SecurityTokenException or ArgumentException)
            {
                logger.LogInformation("Rejected bearer token after signing-key refresh: {Reason} (token {Token}; expected iss {Authority}, aud {Audience})",
                    ex.Message, DescribeUnverified(handler, token), Authority, ApiAudience);
                return null;
            }
        }
        catch (Exception ex) when (ex is SecurityTokenException or ArgumentException)
        {
            // Expected for expired/forged tokens; log the reason without a stack trace.
            logger.LogInformation("Rejected bearer token: {Reason} (token {Token}; expected iss {Authority}, aud {Audience})",
                ex.Message, DescribeUnverified(handler, token), Authority, ApiAudience);
            return null;
        }
    }

    private static ConfigurationManager<OpenIdConnectConfiguration> GetConfigurationManager(string authority)
    {
        if (_cm != null) return _cm;
        lock (_sync)
        {
            return _cm ??= new ConfigurationManager<OpenIdConnectConfiguration>(
                authority.TrimEnd('/') + "/.well-known/openid-configuration",
                new OpenIdConnectConfigurationRetriever());
        }
    }

    internal HashSet<string> GetPermissions(ClaimsPrincipal principal, string rawToken)
    {
        var perms = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // 1) Auth0 RBAC: "permissions" (usually multiple claims of same type, or an array)
        foreach (var c in principal.Claims.Where(c => c.Type == "permissions"))
            AppendAsSet(perms, c.Value);

        // 2) Namespaced custom: "https://mallient.com/permissions" (if you add via Actions)
        foreach (var c in principal.Claims.Where(c => c.Type == "https://mallient.com/permissions"))
            AppendAsSet(perms, c.Value);

        // 3) Fallback: OAuth "scope" (space-separated)
        var scope = principal.Claims.FirstOrDefault(c => c.Type == "scope")?.Value;
        if (!string.IsNullOrWhiteSpace(scope))
        {
            foreach (var s in scope.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                perms.Add(s);
        }

        // 4) Optional: legacy nested Mallient JWT that may carry permissions
        var nested = principal.Claims.FirstOrDefault(c => c.Type == "https://mallient.com")?.Value;
        if (!string.IsNullOrEmpty(nested))
        {
            foreach (var p in ExtractPermissionsFromNestedMallientToken(nested, MallientNestedHmacSecret))
                perms.Add(p);
        }

        return perms;
    }

    private static void AppendAsSet(HashSet<string> set, string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return;

        // If the claim serialized as JSON array
        if (value.TrimStart().StartsWith("["))
        {
            try
            {
                var arr = JsonSerializer.Deserialize<string[]>(value);
                if (arr is { Length: > 0 }) foreach (var r in arr) set.Add(r);
                return;
            }
            catch (JsonException) { /* not a JSON array; fall through */ }
        }

        // Otherwise treat as comma-separated or single value
        foreach (var r in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            set.Add(r);
    }

    private static IEnumerable<string> ExtractPermissionsFromNestedMallientToken(string jwt, string? hmacSecret)
    {
        var handler = new JwtSecurityTokenHandler();

        try
        {
            JwtSecurityToken t;

            if (!string.IsNullOrEmpty(hmacSecret))
            {
                var parms = new TokenValidationParameters
                {
                    ValidateIssuer = false,
                    ValidateAudience = false,
                    ValidateLifetime = false,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(hmacSecret))
                };
                handler.ValidateToken(jwt, parms, out var st);
                t = (JwtSecurityToken)st;
            }
            else
            {
                t = handler.ReadJwtToken(jwt);
            }

            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var c in t.Claims.Where(c => c.Type == "permissions" || c.Type == "https://mallient.com/permissions"))
                AppendAsSet(set, c.Value);

            var scope = t.Claims.FirstOrDefault(c => c.Type == "scope")?.Value;
            if (!string.IsNullOrWhiteSpace(scope))
            {
                foreach (var s in scope.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    set.Add(s);
            }

            return set;
        }
        catch
        {
            return Array.Empty<string>();
        }
    }
}
