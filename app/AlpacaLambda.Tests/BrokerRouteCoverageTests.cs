using System.Reflection;
using AlpacaLambda.Controllers;
using Mallient.Common.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Xunit;

namespace AlpacaLambda.Tests;

/// <summary>
/// Guards that the explicit route allowlist matches the Alpaca Broker API spec exactly:
/// nothing missing, nothing extra, and every broker controller requires a token.
/// </summary>
public class BrokerRouteCoverageTests
{
    private static readonly Type[] BrokerControllers = typeof(BrokerControllerBase).Assembly.GetTypes()
        .Where(t => t.IsSubclassOf(typeof(BrokerControllerBase)) && !t.IsAbstract)
        .ToArray();

    private static HashSet<string> ExposedOperations()
    {
        var ops = new List<string>();
        foreach (var controller in BrokerControllers)
        {
            foreach (var method in controller.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            {
                foreach (var attr in method.GetCustomAttributes<HttpMethodAttribute>())
                {
                    foreach (var verb in attr.HttpMethods)
                        ops.Add($"{verb.ToUpperInvariant()} /{attr.Template}");
                }
            }
        }

        var duplicates = ops.GroupBy(o => o).Where(g => g.Count() > 1).Select(g => g.Key).ToList();
        Assert.True(duplicates.Count == 0, "Duplicate routes: " + string.Join(", ", duplicates));
        return ops.ToHashSet();
    }

    private static HashSet<string> SpecOperations() =>
        File.ReadAllLines("BrokerApiOperations.txt")
            .Select(l => l.Trim())
            .Where(l => l.Length > 0 && !l.StartsWith('#'))
            .ToHashSet();

    [Fact]
    public void EveryBrokerApiOperationIsExposed()
    {
        var missing = SpecOperations().Except(ExposedOperations()).OrderBy(x => x).ToList();
        Assert.True(missing.Count == 0, "Missing Broker API operations:\n" + string.Join("\n", missing));
    }

    [Fact]
    public void NoRoutesBeyondTheBrokerApiSpec()
    {
        var extra = ExposedOperations().Except(SpecOperations()).OrderBy(x => x).ToList();
        Assert.True(extra.Count == 0, "Routes not in the Broker API spec:\n" + string.Join("\n", extra));
    }

    [Fact]
    public void EveryBrokerControllerRequiresAToken()
    {
        Assert.NotEmpty(BrokerControllers);
        foreach (var controller in BrokerControllers)
        {
            Assert.NotNull(controller.GetCustomAttribute<TokenAuthorizeAttribute>(inherit: true));
            Assert.NotNull(controller.GetCustomAttribute<RouteAttribute>(inherit: true));
        }
    }
}
