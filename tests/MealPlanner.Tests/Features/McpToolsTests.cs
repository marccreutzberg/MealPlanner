using System.Reflection;
using System.Text.Json;
using MealPlanner.Api.Mcp;
using Microsoft.Extensions.DependencyInjection;
using ModelContextProtocol.Server;

namespace MealPlanner.Tests.Features;

/// <summary>
/// The MCP server builds every tool's schema when it starts; one parameter it cannot describe takes all tools down.
/// </summary>
public class McpToolsTests
{
    private static readonly MethodInfo[] ToolMethods = [.. typeof(ShoppingListTools).Assembly.GetTypes()
        .Where(t => t.GetCustomAttribute<McpServerToolTypeAttribute>() is not null)
        .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Instance))
        .Where(m => m.GetCustomAttribute<McpServerToolAttribute>() is not null)];

    [Fact]
    public void Every_tool_builds_with_a_unique_name_and_only_its_own_inputs()
    {
        var options = new McpServerToolCreateOptions { Services = new HandlersAreServices() };

        var tools = ToolMethods.Select(m => McpServerTool.Create(m, _ => null!, options).ProtocolTool).ToList();

        Assert.Equal(52, tools.Count);
        Assert.Equal(tools.Count, tools.Select(t => t.Name).Distinct().Count());
        foreach (var tool in tools)
        {
            var properties = tool.InputSchema.GetProperty("properties").EnumerateObject().Select(p => p.Name).ToList();
            Assert.DoesNotContain("handler", properties);
            Assert.DoesNotContain("trips", properties);
        }
        var kind = tools.Single(t => t.Name == "forget_learned").InputSchema.GetProperty("properties").GetProperty("kind");
        Assert.Contains("Variant", kind.GetRawText());
    }

    /// <summary>Handlers and services come from DI, so they must not show up as tool inputs.</summary>
    private sealed class HandlersAreServices : IServiceProvider, IServiceProviderIsService
    {
        public object? GetService(Type serviceType) => serviceType == typeof(IServiceProviderIsService) ? this : null;

        public bool IsService(Type serviceType) =>
            serviceType.Assembly == typeof(ShoppingListTools).Assembly && serviceType.IsClass
            && (serviceType.Name == "Handler" || serviceType.Name.EndsWith("Service", StringComparison.Ordinal));
    }
}
