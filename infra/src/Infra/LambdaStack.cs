using System.Collections.Generic;
using Amazon.CDK;
using Amazon.CDK.AWS.APIGateway;
using Amazon.CDK.AWS.IAM;
using Amazon.CDK.AWS.Lambda;
using Amazon.CDK.AWS.SQS;
using Constructs;

namespace Infra
{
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
                CodeLocation = "../app/AlpacaLambda/bin/Release/net8.0/linux-x64/publish",
                Handler = $"AlpacaLambda::AlpacaLambda.LambdaEntryPoint::FunctionHandlerAsync",
                EnvironmentVariables = envVars,
                TriggerType = LambdaTriggerType.Api,
                TriggerDetails = new() { { "Path", "/contacts" }, { "Method", "ANY" } },
            };

            lambda.Function = new Amazon.CDK.AWS.Lambda.Function(this, id: $"{lambda.StackName}Lambda", new Amazon.CDK.AWS.Lambda.FunctionProps
            {
                FunctionName = lambda.StackName,
                Runtime = Runtime.DOTNET_8,
                Code = Code.FromAsset(lambda.CodeLocation),
                Handler = lambda.Handler,
                Timeout = Duration.Seconds(lambda.TimeoutDuration),
                MemorySize = lambda.MemorySize,
                Environment = lambda.EnvironmentVariables
            });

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

            var api = new LambdaRestApi(this, $"{lambda.StackName}ApiEndpoint", new LambdaRestApiProps
            {
                Handler = lambda.Function,
                Deploy = true,
                DefaultCorsPreflightOptions = new CorsOptions
                {
                    // Explicit origin because AllowCredentials is true
                    AllowOrigins = new[] { "*" },
                    AllowMethods = new[] { "GET", "POST", "PUT", "DELETE", "OPTIONS" },
                    AllowHeaders = new[]
                    {
                        "Content-Type","Authorization","X-Amz-Date","X-Amz-Security-Token","X-Amz-User-Agent","X-Api-Key"
                    },
                    AllowCredentials = true
                }
            });

            // Ensure 4XX/5XX include CORS
            var headers = new Dictionary<string, string>
            {
                //["Access-Control-Allow-Origin"] = $"'{feOrigin}'",
                ["Access-Control-Allow-Headers"] = "'Content-Type,Authorization,X-Amz-Date,X-Api-Key,X-Amz-Security-Token'",
                ["Access-Control-Allow-Methods"] = "'GET,POST,PUT,DELETE,OPTIONS'",
                ["Access-Control-Allow-Credentials"] = "'true'"
            };
            _ = new GatewayResponse(this, $"{lambda.StackName}Cors4xx", new GatewayResponseProps
            {
                RestApi = api,
                Type = ResponseType_.DEFAULT_4XX,
                ResponseHeaders = headers
            });
            _ = new GatewayResponse(this, $"{lambda.StackName}Cors5xx", new GatewayResponseProps
            {
                RestApi = api,
                Type = ResponseType_.DEFAULT_5XX,
                ResponseHeaders = headers
            });
        }
    }
}
