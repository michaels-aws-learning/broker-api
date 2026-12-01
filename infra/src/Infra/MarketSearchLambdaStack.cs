using System.Collections.Generic;
using Amazon.CDK;
using Amazon.CDK.AWS.IAM;
using Constructs;

namespace Infra
{
    /// <summary>
    /// MarketSearchLambda (asset search over MongoDB Atlas) behind its own REST API. Same function, stage and CORS
    /// setup as <see cref="MarketDataLambdaStack"/>; it only needs to read its Atlas credentials secret.
    /// </summary>
    public class MarketSearchLambdaStack : MallientStack
    {
        /// <summary>
        /// Secrets Manager secret JSON: { "Username": "...", "Password": "...", "Host": "cluster0.xxxxx.mongodb.net" }
        /// or { "ConnectionString": "mongodb+srv://..." }. Create it before deploying.
        /// </summary>
        internal const string SecretName = "MongoAtlasCredentials";

        internal MarketSearchLambdaStack(Construct scope, string id, string envName, Dictionary<string, string> envVars, IStackProps props = null)
            : base(scope, id, envName, envVars, props)
        {
            // Own copy: the shared dictionary is also used by the other stacks.
            var environment = new Dictionary<string, string>(envVars)
            {
                ["MongoAtlas__SecretName"] = SecretName,
            };

            var lambda = new FunctionStack
            {
                StackName = $"MarketSearch_{envName}",
                Path = "marketsearch",
                TimeoutDuration = 30,
                MemorySize = 512,
                CodeLocation = "../app/MarketSearchLambda/bin/Release/net10.0/linux-x64/publish",
                Handler = "MarketSearchLambda::MarketSearchLambda.LambdaEntryPoint::FunctionHandlerAsync",
                EnvironmentVariables = environment,
                TriggerType = LambdaTriggerType.Api,
            };

            AddFunction(lambda);

            // Only the Atlas credentials secret (Secrets Manager appends a random 6-character suffix to the ARN).
            lambda.Function.AddToRolePolicy(new PolicyStatement(new PolicyStatementProps
            {
                Actions = new[] { "secretsmanager:GetSecretValue" },
                Resources = new[] { $"arn:aws:secretsmanager:{Region}:{Account}:secret:{SecretName}-??????" }
            }));

            AddRestApi(lambda, CorsOrigins(envVars));
        }
    }
}
