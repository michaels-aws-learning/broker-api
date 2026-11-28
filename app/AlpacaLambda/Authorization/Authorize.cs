using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Text.Json;

namespace Authorization;

[AttributeUsage(AttributeTargets.Class | AttributeTargets.Method, AllowMultiple = false)]
public sealed class TokenAuthorizeAttribute : Attribute, IAuthorizationFilter
{
    // ---- configure these per environment ----
    public string Authority { get; init; } =
        Environment.GetEnvironmentVariable("AUTHORITY") ?? "https://auth-dev.wsmonday.com/";

    // Use env-var so dev/prod can differ cleanly
    public string? ApiAudience { get; init; } =
        Environment.GetEnvironmentVariable("API_AUDIENCE") ?? "https://api.wsmonday.com";

    // Optional: if you also want to accept another audience (e.g., legacy)
    //public string? ClientIdAudience { get; init; } = Environment.GetEnvironmentVariable("AUDIENCE");

    // Optional nested Mallient JWT (unchanged behavior)
    public string? MallientNestedHmacSecret { get; init; } = null;

    // Treat constructor params as REQUIRED PERMISSIONS now
    public string[] Permissions { get; }
    public bool RequireAll { get; init; } = false;

    public TokenAuthorizeAttribute(params string[] permissions) =>
        Permissions = permissions ?? Array.Empty<string>();

    // ---- OIDC config cache ----
    private static readonly object _sync = new();
    private static ConfigurationManager<OpenIdConnectConfiguration>? _cm;
    private static OpenIdConnectConfiguration? _cfg;
    private static DateTimeOffset _loadedAt;

    public void OnAuthorization(AuthorizationFilterContext context)
    {
        var token = context.HttpContext.Request.Headers["Authorization"]
            .FirstOrDefault()?.Replace("Bearer ", "", StringComparison.OrdinalIgnoreCase)?.Trim();

        if (string.IsNullOrWhiteSpace(token))
        {
            context.Result = new UnauthorizedResult();
            return;
        }

        if (!TryValidateAndBuildPrincipal(token, out var principal))
        {
            context.Result = new UnauthorizedResult();
            return;
        }

        if (Permissions.Length == 0) return; // no specific permission required

        var userPerms = GetPermissions(principal!, token);
        bool ok = RequireAll
            ? Permissions.All(p => userPerms.Contains(p, StringComparer.OrdinalIgnoreCase))
            : Permissions.Any(p => userPerms.Contains(p, StringComparer.OrdinalIgnoreCase));

        if (!ok) context.Result = new ForbidResult();
    }

    private bool TryValidateAndBuildPrincipal(string token, out ClaimsPrincipal? principal)
    {
        principal = null;
        var handler = new JwtSecurityTokenHandler();
        if (!handler.CanReadToken(token)) return false;

        var cfg = GetOidcConfiguration(Authority);

        var validAudiences = new List<string>();
        if (!string.IsNullOrWhiteSpace(ApiAudience)) validAudiences.Add(ApiAudience.Trim());
        //if (!string.IsNullOrWhiteSpace(ClientIdAudience)) validAudiences.Add(ClientIdAudience!.Trim());

        // accept both with and without trailing slash
        var snapshot = validAudiences.ToArray();
        var variants = snapshot.Select(a => a.TrimEnd('/') + "/").ToArray();
        validAudiences.AddRange(variants);
        validAudiences = validAudiences.Distinct(StringComparer.Ordinal).ToList();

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
            principal = handler.ValidateToken(token, parameters, out _);
            return true;
        }
        catch (SecurityTokenSignatureKeyNotFoundException)
        {
            // refresh JWKS once (key rotation)
            _cfg = null;
            var refreshed = GetOidcConfiguration(Authority);
            parameters.IssuerSigningKeys = refreshed.SigningKeys;
            principal = handler.ValidateToken(token, parameters, out _);
            return true;
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.ToString());
            return false;
        }
    }

    private static OpenIdConnectConfiguration GetOidcConfiguration(string authority)
    {
        var stale = _cfg == null || (DateTimeOffset.UtcNow - _loadedAt) > TimeSpan.FromHours(24);
        if (_cm == null || stale)
        {
            lock (_sync)
            {
                if (_cm == null)
                {
                    _cm = new ConfigurationManager<OpenIdConnectConfiguration>(
                        authority.TrimEnd('/') + "/.well-known/openid-configuration",
                        new OpenIdConnectConfigurationRetriever());
                }
                if (stale)
                {
                    _cfg = _cm.GetConfigurationAsync(default).GetAwaiter().GetResult();
                    _loadedAt = DateTimeOffset.UtcNow;
                }
            }
        }
        return _cfg!;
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
            catch { /* ignore */ }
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