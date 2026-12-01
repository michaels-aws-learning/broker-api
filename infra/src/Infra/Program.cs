using Amazon.CDK;
using System;
using System.Collections.Generic;
using System.Linq;

namespace Infra
{
    sealed class Program
    {
        public static void Main(string[] args)
        {
            var app = new App();
            string environmentInput = (string)app.Node.TryGetContext("env") ?? "development";
            string authority = (string)app.Node.TryGetContext("authority") ?? "";
            string audience = (string)app.Node.TryGetContext("audience") ?? "";
            string dbcredentials = (string)app.Node.TryGetContext("dbcredentials") ?? "";
            string SecretName = (string)app.Node.TryGetContext("secretName") ?? "";
            string auth0url = (string)app.Node.TryGetContext("auth0url") ?? "";
            string auth0ManagementSecretName = (string)app.Node.TryGetContext("auth0ManagementSecretName") ?? "";

            // Normalize environment name
            string env = environmentInput.ToLower() switch
            {
                "production" => "prod",
                "development" => "dev",
                "testing" => "test",
                _ => environmentInput.ToLower() // fallback to original if unrecognized
            };

            Console.WriteLine($"Deploying to Environment: {env}");

            string accountId = (string)app.Node.TryGetContext("accountId");
            Console.WriteLine($"AccountID: {accountId}");

            Dictionary<string, string> envVars = new Dictionary<string, string>()
            {
                { "ENV", env },
                { "AUTHORITY", authority },
                { "AUDIENCE", audience },
                { "DB_CREDENTIALS", dbcredentials },
                { "Auth0_URL", auth0url },
                { "CORS_ORIGINS", (string)app.Node.TryGetContext("corsOrigins") ?? "" },
                { "SECRET_NAME", SecretName },
                { "Auth0_MANAGEMENT_SECRET_NAME", auth0ManagementSecretName }

                // add other environment variables as needed
            };

            var stackEnv = new Amazon.CDK.Environment
            {
                Account = accountId,
                Region = "us-east-1"
            };

            new LambdaStack(app, $"AccountLambdaStack-{env}", env, envVars, new StackProps { Env = stackEnv });

            new MarketDataLambdaStack(app, $"MarketDataLambdaStack-{env}", env, envVars, new StackProps { Env = stackEnv });

            new MarketSearchLambdaStack(app, $"MarketSearchLambdaStack-{env}", env, envVars, new StackProps { Env = stackEnv });

            new AssetSyncLambdaStack(app, $"AssetSyncLambdaStack-{env}", env, envVars, new StackProps { Env = stackEnv });

            app.Synth();
        }
    }
}
