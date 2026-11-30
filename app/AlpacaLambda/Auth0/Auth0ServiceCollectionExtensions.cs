using Auth0.ManagementApi;
using Mallient.Common.Authorization;
using Microsoft.Extensions.Options;

namespace AlpacaLambda.Auth0;

public static class Auth0ServiceCollectionExtensions
{
    public static IServiceCollection AddAuth0Management(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<Auth0ManagementOptions>(configuration.GetSection(Auth0ManagementOptions.SectionName));
        services.PostConfigure<Auth0ManagementOptions>(o =>
        {
            // Default to the tenant that issues our callers' tokens: the same authority [TokenAuthorize] validates
            // against (AUTHORITY, or its built-in dev default), e.g. https://dev-xyz.us.auth0.com.
            var issuer = configuration["AUTHORITY"] is { Length: > 0 } configured ? configured : new TokenAuthorizeAttribute().Authority;
            if (string.IsNullOrWhiteSpace(o.Domain) && Uri.TryCreate(issuer, UriKind.Absolute, out var authority))
                o.Domain = authority.Host;
        });

        services.AddSingleton<Auth0CredentialsProvider>();
        services.AddSingleton<IManagementApiClient>(sp =>
        {
            var options = sp.GetRequiredService<IOptions<Auth0ManagementOptions>>().Value;
            if (string.IsNullOrWhiteSpace(options.Domain))
                throw new InvalidOperationException(
                    $"Auth0 domain is not configured. Set {Auth0ManagementOptions.SectionName}:Domain or AUTHORITY.");

            var domain = options.Domain.Trim();
            return new ManagementClient(new ManagementClientOptions
            {
                Domain = domain,
                TokenProvider = new LazyClientCredentialsTokenProvider(sp.GetRequiredService<Auth0CredentialsProvider>(), domain),
                Timeout = TimeSpan.FromSeconds(options.TimeoutSeconds),
                MaxRetries = 2,
            });
        });
        services.AddSingleton<IAuth0UserStore, Auth0UserStore>();

        return services;
    }
}
