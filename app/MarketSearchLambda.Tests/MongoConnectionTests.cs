using Mallient.Common.Errors;
using Mallient.Common.Mongo;
using MarketSearchLambda.Mongo;
using Microsoft.Extensions.Options;
using MongoDB.Driver;
using Xunit;

namespace MarketSearchLambda.Tests;

public class MongoConnectionTests
{
    [Fact]
    public void AssemblesAnAtlasSrvConnectionStringFromTheSecretParts()
    {
        var cs = MongoAtlasClientProvider.BuildConnectionString(
            new MongoAtlasSecrets { Username = "search_user", Password = "p@ss:w/rd%", Host = "cluster0.abcde.mongodb.net" },
            "MarketSearchLambda");

        Assert.Equal(
            "mongodb+srv://search_user:p%40ss%3Aw%2Frd%25@cluster0.abcde.mongodb.net/?retryWrites=true&w=majority&appName=MarketSearchLambda",
            cs);
        var url = new MongoUrl(cs);
        Assert.Equal("search_user", url.Username);
        Assert.Equal("p@ss:w/rd%", url.Password);
    }

    [Theory]
    [InlineData("mongodb+srv://cluster0.abcde.mongodb.net/")]
    [InlineData(" cluster0.abcde.mongodb.net ")]
    public void AcceptsAHostWithSchemeOrWhitespace(string host)
    {
        var cs = MongoAtlasClientProvider.BuildConnectionString(
            new MongoAtlasSecrets { Username = "u", Password = "p", Host = host }, "app");

        Assert.StartsWith("mongodb+srv://u:p@cluster0.abcde.mongodb.net/?", cs);
    }

    [Fact]
    public void AFullConnectionStringIsUsedAsIs()
    {
        var cs = MongoAtlasClientProvider.BuildConnectionString(
            new MongoAtlasSecrets { ConnectionString = "mongodb://localhost:27017", Username = "ignored", Host = "ignored" }, "app");

        Assert.Equal("mongodb://localhost:27017", cs);
    }

    [Fact]
    public async Task ConfiguredPartsTakePriorityOverTheSecret()
    {
        var provider = Provider(new MongoAtlasOptions { Username = "u", Password = "p", Host = "h", SecretName = "Unused" });

        var secrets = await provider.GetAsync();

        Assert.Equal(("u", "p", "h"), (secrets.Username, secrets.Password, secrets.Host));
    }

    [Fact]
    public async Task IncompleteConfigurationWithoutASecretIs503Configuration()
    {
        var provider = Provider(new MongoAtlasOptions { Username = "u", SecretName = null });

        await Assert.ThrowsAsync<UpstreamConfigurationException>(() => provider.GetAsync().AsTask());
    }

    [Fact]
    public async Task CollectionUsesTheConfiguredDatabaseAndCollection()
    {
        // Creating a MongoClient does not connect, so this needs no server.
        var collection = await Collection(new()
        {
            ["MongoAtlas:DatabaseName"] = "WS_Monday_Markets",
            ["MongoAtlas:CollectionName"] = "AssetList",
            ["MongoAtlas:ConnectionString"] = "mongodb://localhost:27017",
        }).GetAsync();

        Assert.Equal("WS_Monday_Markets", collection.CollectionNamespace.DatabaseNamespace.DatabaseName);
        Assert.Equal("AssetList", collection.CollectionNamespace.CollectionName);
        Assert.Equal(TimeSpan.FromSeconds(10), collection.Database.Client.Settings.ServerSelectionTimeout);
        Assert.Equal("MarketSearchLambda", collection.Database.Client.Settings.ApplicationName);
    }

    [Fact]
    public async Task InvalidConnectionStringIs503Configuration()
    {
        var collection = Collection(new()
        {
            ["MongoAtlas:DatabaseName"] = "db",
            ["MongoAtlas:CollectionName"] = "c",
            ["MongoAtlas:ConnectionString"] = "not-a-connection-string",
        });

        await Assert.ThrowsAsync<UpstreamConfigurationException>(() => collection.GetAsync().AsTask());
    }

    [Theory]
    [InlineData("MongoAtlas:DatabaseName")]
    [InlineData("MongoAtlas:CollectionName")]
    public async Task MissingDatabaseOrCollectionNameIs503Configuration(string missingKey)
    {
        var settings = new Dictionary<string, string?>
        {
            ["MongoAtlas:DatabaseName"] = "db",
            ["MongoAtlas:CollectionName"] = "c",
            ["MongoAtlas:ConnectionString"] = "mongodb://localhost:27017",
        };
        settings.Remove(missingKey);

        await Assert.ThrowsAsync<UpstreamConfigurationException>(() => Collection(settings).GetAsync().AsTask());
    }

    [Fact]
    public void SecretNameFromTheLambdaEnvironmentOverridesAppSettings()
    {
        // The CDK stacks set MongoAtlas__SecretName on the function; the Lambda host reads environment variables
        // after appsettings.json, so the deployed value must win.
        const string variable = "MongoAtlas__SecretName";
        var previous = Environment.GetEnvironmentVariable(variable);
        Environment.SetEnvironmentVariable(variable, "FromLambdaEnvironment");
        try
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["MongoAtlas:SecretName"] = "FromAppSettings" })
                .AddEnvironmentVariables()
                .Build();
            var services = new ServiceCollection().AddLogging().AddMongoAssetSearch(configuration).BuildServiceProvider();

            Assert.Equal("FromLambdaEnvironment", services.GetRequiredService<IOptions<MongoAtlasOptions>>().Value.SecretName);
        }
        finally
        {
            Environment.SetEnvironmentVariable(variable, previous);
        }
    }

    private static MongoAtlasCredentialsProvider Provider(MongoAtlasOptions options)
        => new(Options.Create(options));

    /// <summary>The collection as the Lambda's own DI registration builds it, from the given configuration.</summary>
    private static IMongoAssetCollection Collection(Dictionary<string, string?> settings)
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(settings).Build();
        var services = new ServiceCollection().AddLogging().AddMongoAssetSearch(configuration).BuildServiceProvider();
        return services.GetRequiredService<IMongoAssetCollection>();
    }
}
