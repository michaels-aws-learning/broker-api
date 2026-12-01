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
        internal MarketSearchLambdaStack(Construct scope, string id, string envName, Dictionary<string, string> envVars, IStackProps props = null)
            : base(scope, id, envName, envVars, props)
        {
            var secretName = MongoAtlasSecretName;

            // Own copy: the shared dictionary is also used by the other stacks.
            var environment = new Dictionary<string, string>(envVars)
            {
                [MongoAtlasSecretNameVariable] = secretName,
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

            // Only the Atlas credentials secret, the same one named in the environment variable above.
            lambda.Function.AddToRolePolicy(new PolicyStatement(new PolicyStatementProps
            {
                Actions = new[] { "secretsmanager:GetSecretValue" },
                Resources = new[] { SecretArn(secretName) }
            }));

            AddRestApi(lambda, CorsOrigins(envVars));
        }
    }
}
