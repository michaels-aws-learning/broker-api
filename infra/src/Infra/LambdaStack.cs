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
                CodeLocation = "../app/AlpacaLambda/bin/Release/net10.0/linux-x64/publish",
                Handler = $"AlpacaLambda::AlpacaLambda.LambdaEntryPoint::FunctionHandlerAsync",
                EnvironmentVariables = envVars,
                TriggerType = LambdaTriggerType.Api,
                TriggerDetails = new() { { "Path", "/contacts" }, { "Method", "ANY" } },
            };

            lambda.Function = new Amazon.CDK.AWS.Lambda.Function(this, id: $"{lambda.StackName}Lambda", new Amazon.CDK.AWS.Lambda.FunctionProps
            {
                FunctionName = lambda.StackName,
                Runtime = Runtime.DOTNET_10,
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

            // Browsers reject "*" when credentials are allowed, so CORS needs the explicit origin list.
            // CORS_ORIGINS comes from the corsOrigins CDK context (comma-separated).
            envVars.TryGetValue("CORS_ORIGINS", out var corsOriginsValue);
            var corsOrigins = (corsOriginsValue ?? "")
                .Split(',', System.StringSplitOptions.RemoveEmptyEntries | System.StringSplitOptions.TrimEntries);
            if (corsOrigins.Length == 0)
                throw new System.Exception("[CDK] corsOrigins context is required (comma-separated list of allowed origins).");

            var api = new LambdaRestApi(this, $"{lambda.StackName}ApiEndpoint", new LambdaRestApiProps
            {
                Handler = lambda.Function,
                Deploy = true,
                // Stage matches the environment: https://{id}.execute-api.{region}.amazonaws.com/{dev|prod}/...
                DeployOptions = new StageOptions { StageName = envName },
                DefaultCorsPreflightOptions = new CorsOptions
                {
                    AllowOrigins = corsOrigins,
                    AllowMethods = new[] { "GET", "POST", "PUT", "DELETE", "OPTIONS" },
                    AllowHeaders = new[]
                    {
                        "Content-Type","Authorization","X-Amz-Date","X-Amz-Security-Token","X-Amz-User-Agent","X-Api-Key"
                    },
                    AllowCredentials = true
                }
            });

            // Ensure API Gateway's own 4XX/5XX errors (e.g. Forbidden, throttling, Lambda failures) include CORS,
            // otherwise the browser hides the real error behind a CORS failure.
            // Gateway responses can't pick from a list, so: one origin -> send it; several -> echo the caller's
            // Origin (these responses only ever carry API Gateway's generic error message).
            var headers = new Dictionary<string, string>
            {
                ["Access-Control-Allow-Origin"] = corsOrigins.Length == 1 ? $"'{corsOrigins[0]}'" : "method.request.header.Origin",
                ["Vary"] = "'Origin'",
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
