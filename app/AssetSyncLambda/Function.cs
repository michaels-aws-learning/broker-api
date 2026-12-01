using Amazon.Lambda.Core;
using Amazon.Lambda.RuntimeSupport;
using Amazon.Lambda.Serialization.SystemTextJson;
using AssetSyncLambda;
using AssetSyncLambda.Sync;
using Microsoft.Extensions.DependencyInjection;

// Nightly Alpaca -> MongoDB asset sync, invoked by an EventBridge Scheduler schedule at 03:00 America/New_York
// (infra AssetSyncLambdaStack). The event payload is not used, so the function can also be run by hand with any input.

// Built once per container: HTTP connection pools, cached credentials/tokens and the Mongo client are reused
// if the container is still warm for the next run.
var services = ServiceRegistration.BuildServiceProvider(ServiceRegistration.BuildConfiguration());

// Stop this long before the Lambda timeout, so a run that overruns still logs why and how far it got.
var shutdownMargin = TimeSpan.FromSeconds(15);

var handler = async (Stream _, ILambdaContext context) =>
{
    var budget = context.RemainingTime - shutdownMargin;
    using var cts = new CancellationTokenSource(budget > TimeSpan.Zero ? budget : context.RemainingTime);

    var sync = services.GetRequiredService<AssetSyncService>();
    return await sync.RunAsync(cts.Token);
};

await LambdaBootstrapBuilder.Create(handler, new DefaultLambdaJsonSerializer())
        .Build()
        .RunAsync();
