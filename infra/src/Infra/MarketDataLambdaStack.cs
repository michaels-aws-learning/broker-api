using System.Collections.Generic;
using Amazon.CDK;
using Amazon.CDK.AWS.IAM;
using Constructs;

namespace Infra
{
    /// <summary>
    /// MarketDataLambda (Alpaca Market Data API proxy) behind its own REST API. Same function, stage and CORS
    /// setup as <see cref="LambdaStack"/>; it only needs to read its Alpaca API key secret.
    /// </summary>
    public class MarketDataLambdaStack : MallientStack
    {
        /// <summary>
        /// Secrets Manager secret JSON: { "ClientId": "...", "ClientSecret": "..." } (Broker OAuth2 client credentials, AuthScheme=OAuth)
        /// or { "ApiKeyId": "...", "ApiSecretKey": "..." } (key-pair schemes). Create it before deploying.
        /// </summary>
        internal const string SecretName = "AlpacaClientCredentials";

        /// <summary>
        /// Google News RSS settings (the <c>GoogleNews</c> section of MarketDataLambda's appsettings.json, same defaults).
        /// Set on the function as <c>GoogleNews__{Key}</c>, which overrides appsettings.json, so the deployed values are
        /// visible in the Lambda console. Each can be overridden per deploy with CDK context <c>googleNews:{Key}</c>,
        /// e.g. <c>--context googleNews:CacheMinutes=10</c>.
        /// </summary>
        internal static readonly IReadOnlyDictionary<string, string> GoogleNewsDefaults = new Dictionary<string, string>
        {
            ["BaseUrl"] = "https://news.google.com/rss/search",
            ["QueryFormat"] = "{0} stock",
            ["Language"] = "en-US",
            ["Country"] = "US",
            ["Edition"] = "US:en",
            ["TimeoutSeconds"] = "10",
            ["CacheMinutes"] = "5",
        };

        internal MarketDataLambdaStack(Construct scope, string id, string envName, Dictionary<string, string> envVars, IStackProps props = null)
            : base(scope, id, envName, envVars, props)
        {
            // Own copy: the shared dictionary is also used by the other stacks.
            var environment = new Dictionary<string, string>(envVars)
            {
                ["AlpacaMarketData__SecretName"] = SecretName,
            };
            foreach (var (key, defaultValue) in GoogleNewsDefaults)
            {
                var value = Node.TryGetContext($"googleNews:{key}")?.ToString();
                environment[$"GoogleNews__{key}"] = string.IsNullOrWhiteSpace(value) ? defaultValue : value.Trim();
            }

            var lambda = new FunctionStack
            {
                StackName = $"MarketData_{envName}",
                Path = "marketdata",
                TimeoutDuration = 60,
                MemorySize = 512,
                CodeLocation = "../app/MarketDataLambda/bin/Release/net10.0/linux-x64/publish",
                Handler = "MarketDataLambda::MarketDataLambda.LambdaEntryPoint::FunctionHandlerAsync",
                EnvironmentVariables = environment,
                TriggerType = LambdaTriggerType.Api,
            };

            AddFunction(lambda);

            // Only the Market Data API key secret (Secrets Manager appends a random 6-character suffix to the ARN).
            lambda.Function.AddToRolePolicy(new PolicyStatement(new PolicyStatementProps
            {
                Actions = new[] { "secretsmanager:GetSecretValue" },
                Resources = new[] { $"arn:aws:secretsmanager:{Region}:{Account}:secret:{SecretName}-??????" }
            }));

            // GET /api/v1beta1/logos/{symbol} returns image/png. API Gateway only decodes the Lambda's base64 body
            // back to binary when the request's Accept header matches one of these types.
            AddRestApi(lambda, CorsOrigins(envVars), binaryMediaTypes: new[] { "image/*" },
                // Optional per-end-user usage reporting header, forwarded to Alpaca.
                extraAllowHeaders: new[] { "End-User-Id" });
        }
    }
}
