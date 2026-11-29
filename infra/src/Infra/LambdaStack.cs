using System.Collections.Generic;
using Amazon.CDK;
using Amazon.CDK.AWS.IAM;
using Amazon.CDK.AWS.SQS;
using Constructs;

namespace Infra
{
    /// <summary>AlpacaLambda (Alpaca Broker API proxy) behind its own REST API.</summary>
    public class LambdaStack : MallientStack
    {
        internal LambdaStack(Construct scope, string id, string envName, Dictionary<string, string> envVars, IStackProps props = null)
            : base(scope, id, envName, envVars, props)
        {
            var lambda = new FunctionStack
            {
                StackName = $"Alpaca_{envName}",
                Path = "alpaca",
                TimeoutDuration = 60,
                MemorySize = 512,
                CodeLocation = "../app/AlpacaLambda/bin/Release/net10.0/linux-x64/publish",
                Handler = $"AlpacaLambda::AlpacaLambda.LambdaEntryPoint::FunctionHandlerAsync",
                EnvironmentVariables = envVars,
                TriggerType = LambdaTriggerType.Api,
                TriggerDetails = new() { { "Path", "/contacts" }, { "Method", "ANY" } },
            };

            AddFunction(lambda);

            var outboundQueue = Queue.FromQueueArn(this, "OutboundEmailQueue",
                $"arn:aws:sqs:{Region}:{Account}:mallient-email-outbound-{envName}-queue");

            outboundQueue.GrantSendMessages(lambda.Function);

            lambda.Function.AddToRolePolicy(new PolicyStatement(new PolicyStatementProps
            {
                Actions = new[] { "ssm:GetParameter", "ssm:GetParameters" },
                Resources = new[] { "*" }
            }));

            lambda.Function.AddToRolePolicy(new PolicyStatement(new PolicyStatementProps
            {
                Actions = new[] { "secretsmanager:GetSecretValue" },
                Resources = new[] { "*" }
            }));

            lambda.Function.AddToRolePolicy(new PolicyStatement(new PolicyStatementProps
            {
                Actions = new[]
                {
                    "dynamodb:DescribeTable",
                    "dynamodb:GetItem",
                    "dynamodb:PutItem",
                    "dynamodb:UpdateItem",
                    "dynamodb:DeleteItem",
                    "dynamodb:Query",
                    "dynamodb:Scan"
                },
                Resources = new[]
                {
                    $"arn:aws:dynamodb:{Region}:{Account}:table/BrandConfig",
                    $"arn:aws:dynamodb:{Region}:{Account}:table/BrandConfig/index/*"
                }
            }));

            AddRestApi(lambda, CorsOrigins(envVars));
        }
    }
}
