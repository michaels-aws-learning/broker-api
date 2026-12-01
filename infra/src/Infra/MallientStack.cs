using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Amazon.CDK;
using Amazon.CDK.AWS.APIGateway;
using Amazon.CDK.AWS.Lambda;
using Constructs;

namespace Infra
{
    public class MallientStack : Stack
    {
        public string _envName { get; set; }
        public Dictionary<string, string> _envVariables { get; set; }

        public MallientStack(Construct scope, string id, string envName, Dictionary<string, string> envVars, IStackProps props = null)
                    : base(scope, id, props)
        {
            _envName = envName;
            _envVariables = envVars;
        }

        /// <summary>Secrets Manager secret with the MongoDB Atlas credentials, when the mongoSecretName context is not given.</summary>
        internal const string DefaultMongoAtlasSecretName = "MongoAtlasCredentials";

        /// <summary>Lambda environment variable that sets <c>MongoAtlas:SecretName</c> (overrides appsettings.json).</summary>
        internal const string MongoAtlasSecretNameVariable = "MongoAtlas__SecretName";

        /// <summary>
        /// The MongoDB Atlas credentials secret: the <c>mongoSecretName</c> CDK context (set by deploy.yml), or
        /// <see cref="DefaultMongoAtlasSecretName"/>. Secret JSON: { "Username": "...", "Password": "...", "Host": "cluster0.xxxxx.mongodb.net" }
        /// or { "ConnectionString": "mongodb+srv://..." }. Create it before deploying.
        /// </summary>
        internal string MongoAtlasSecretName
        {
            get
            {
                var name = Node.TryGetContext("mongoSecretName") as string;
                return string.IsNullOrWhiteSpace(name) ? DefaultMongoAtlasSecretName : name.Trim();
            }
        }

        /// <summary>ARN pattern for a secret by name (Secrets Manager appends a random 6-character suffix).</summary>
        internal string SecretArn(string secretName) => $"arn:aws:secretsmanager:{Region}:{Account}:secret:{secretName}-??????";

        internal static string ResolveAsset(string rel)
        {
            var workspace = System.Environment.GetEnvironmentVariable("GITHUB_WORKSPACE")
                           ?? Directory.GetCurrentDirectory();
            var full = Path.GetFullPath(Path.Combine(workspace, rel));
            if (!Directory.Exists(full) && !File.Exists(full))
                throw new Exception($"[CDK] Missing Lambda asset at: {full}");
            return full;
        }

        /// <summary>Creates the .NET Lambda function described by <paramref name="lambda"/> and stores it on <c>lambda.Function</c>.</summary>
        internal Function AddFunction(FunctionStack lambda)
        {
            lambda.Function = new Function(this, id: $"{lambda.StackName}Lambda", new FunctionProps
            {
                FunctionName = lambda.StackName,
                Runtime = Runtime.DOTNET_10,
                Code = Code.FromAsset(lambda.CodeLocation),
                Handler = lambda.Handler,
                Timeout = Duration.Seconds(lambda.TimeoutDuration),
                MemorySize = lambda.MemorySize,
                Environment = lambda.EnvironmentVariables
            });
            return lambda.Function;
        }

        /// <summary>Allowed browser origins, from the CORS_ORIGINS environment variable (corsOrigins CDK context).</summary>
        internal static string[] CorsOrigins(Dictionary<string, string> envVars)
        {
            // Browsers reject "*" when credentials are allowed, so CORS needs the explicit origin list.
            envVars.TryGetValue("CORS_ORIGINS", out var corsOriginsValue);
            var corsOrigins = (corsOriginsValue ?? "")
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (corsOrigins.Length == 0)
                throw new Exception("[CDK] corsOrigins context is required (comma-separated list of allowed origins).");
            return corsOrigins;
        }

        /// <summary>
        /// Puts <c>lambda.Function</c> behind a proxy REST API with a stage named after the environment, CORS
        /// preflight for <paramref name="corsOrigins"/>, and CORS headers on API Gateway's own 4XX/5XX responses.
        /// </summary>
        internal LambdaRestApi AddRestApi(FunctionStack lambda, string[] corsOrigins, string[] binaryMediaTypes = null, string[] extraAllowHeaders = null)
        {
            var api = new LambdaRestApi(this, $"{lambda.StackName}ApiEndpoint", new LambdaRestApiProps
            {
                Handler = lambda.Function,
                Deploy = true,
                BinaryMediaTypes = binaryMediaTypes,
                // Stage matches the environment: https://{id}.execute-api.{region}.amazonaws.com/{dev|prod}/...
                DeployOptions = new StageOptions { StageName = _envName },
                DefaultCorsPreflightOptions = new CorsOptions
                {
                    AllowOrigins = corsOrigins,
                    AllowMethods = new[] { "GET", "POST", "PUT", "DELETE", "OPTIONS" },
                    AllowHeaders = new[]
                    {
                        "Content-Type","Authorization","X-Amz-Date","X-Amz-Security-Token","X-Amz-User-Agent","X-Api-Key"
                    }.Concat(extraAllowHeaders ?? System.Array.Empty<string>()).ToArray(),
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

            return api;
        }

        internal enum LambdaTriggerType
        {
            None, Api, S3, Schedule, EventBridge, DynamoDB, SNS, WebSocket, SQS, SES, Glue, Other
        }

        internal class FunctionStack
        {
            internal string StackName { get; set; }
            internal string Path { get; set; }
            internal double TimeoutDuration { get; set; }
            internal int MemorySize { get; set; }
            internal string Handler { get; set; }
            internal LambdaTriggerType TriggerType { get; set; } = LambdaTriggerType.None;
            internal Dictionary<string, string>? TriggerDetails { get; set; }
            internal string CodeLocation { get; set; }
            internal string CodeKeyEnv { get; set; }
            internal string CodeVerEnv { get; set; }
            internal Function Function { get; set; }
            internal Dictionary<string, string> EnvironmentVariables { get; set; }
        }

    }
}