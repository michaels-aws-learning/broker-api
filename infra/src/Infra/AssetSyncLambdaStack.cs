using System.Collections.Generic;
using Amazon.CDK;
using Amazon.CDK.AWS.IAM;
using Amazon.CDK.AWS.Scheduler;
using Amazon.CDK.AWS.Scheduler.Targets;
using Constructs;

namespace Infra
{
    /// <summary>
    /// AssetSyncLambda: copies the Alpaca Broker asset list into the MongoDB Atlas AssetList collection (the one
    /// <see cref="MarketSearchLambdaStack"/> searches) once a night at 03:00 New York time. No API; it is only
    /// invoked by the schedule (or by hand from the console).
    /// </summary>
    public class AssetSyncLambdaStack : MallientStack
    {
        /// <summary>Broker API OAuth client secret JSON: { "ClientId": "...", "ClientSecret": "..." } (shared with AlpacaLambda).</summary>
        internal const string DefaultAlpacaSecretName = "AlpacaClientCredentials";

        internal AssetSyncLambdaStack(Construct scope, string id, string envName, Dictionary<string, string> envVars, IStackProps props = null)
            : base(scope, id, envName, envVars, props)
        {
            envVars.TryGetValue("SECRET_NAME", out var alpacaSecretName);
            if (string.IsNullOrWhiteSpace(alpacaSecretName))
                alpacaSecretName = DefaultAlpacaSecretName;

            // Own copy: the shared dictionary is also used by the other stacks.
            var environment = new Dictionary<string, string>(envVars)
            {
                ["MongoAtlas__SecretName"] = MarketSearchLambdaStack.SecretName,
                ["AlpacaBroker__SecretName"] = alpacaSecretName,
            };

            var lambda = new FunctionStack
            {
                StackName = $"AssetSync_{envName}",
                Path = "assetsync",
                // The us_equity list is tens of thousands of assets; the first run inserts all of them.
                TimeoutDuration = 300,
                MemorySize = 1024,
                CodeLocation = "../app/AssetSyncLambda/bin/Release/net10.0/linux-x64/publish",
                // Top-level statements: the handler is the assembly name.
                Handler = "AssetSyncLambda",
                EnvironmentVariables = environment,
                TriggerType = LambdaTriggerType.Schedule,
            };

            AddFunction(lambda);

            // Only its two secrets (Secrets Manager appends a random 6-character suffix to the ARN).
            lambda.Function.AddToRolePolicy(new PolicyStatement(new PolicyStatementProps
            {
                Actions = new[] { "secretsmanager:GetSecretValue" },
                Resources = new[]
                {
                    $"arn:aws:secretsmanager:{Region}:{Account}:secret:{MarketSearchLambdaStack.SecretName}-??????",
                    $"arn:aws:secretsmanager:{Region}:{Account}:secret:{alpacaSecretName}-??????",
                }
            }));

            // EventBridge Scheduler (not an EventBridge rule) so the time follows New York daylight saving.
            _ = new Schedule(this, $"{lambda.StackName}Nightly", new ScheduleProps
            {
                ScheduleName = $"{lambda.StackName}-nightly",
                Description = "Sync Alpaca assets into MongoDB Atlas AssetList at 03:00 America/New_York",
                Schedule = ScheduleExpression.Cron(new CronOptionsWithTimezone
                {
                    Minute = "0",
                    Hour = "3",
                    TimeZone = TimeZone.AMERICA_NEW_YORK,
                }),
                // The sync is idempotent, so a retried delivery is harmless.
                Target = new LambdaInvoke(lambda.Function, new ScheduleTargetBaseProps
                {
                    RetryAttempts = 2,
                    MaxEventAge = Duration.Hours(1),
                }),
            });
        }
    }
}
