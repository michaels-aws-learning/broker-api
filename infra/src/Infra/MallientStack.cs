using System;
using System.Collections.Generic;
using System.IO;
using Amazon.CDK;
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

        internal static string ResolveAsset(string rel)
        {
            var workspace = System.Environment.GetEnvironmentVariable("GITHUB_WORKSPACE")
                           ?? Directory.GetCurrentDirectory();
            var full = Path.GetFullPath(Path.Combine(workspace, rel));
            if (!Directory.Exists(full) && !File.Exists(full))
                throw new Exception($"[CDK] Missing Lambda asset at: {full}");
            return full;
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