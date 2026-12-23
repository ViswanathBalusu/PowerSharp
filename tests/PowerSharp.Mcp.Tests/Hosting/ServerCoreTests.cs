// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using System.Text.Json;
using PowerSharp.Ai;
using PowerSharp.Mcp.Hosting;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Hosting;

/// <summary>Decision D-012 stays behind <see cref="IMcpServerCore"/>: the server works with a core that has no SDK.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-090")]
public sealed class ServerCoreTests
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly;

    [TestMethod]
    public async Task Run_FakeCore_ServesTheApplicationWithoutAProtocol()
    {
        var core = new FakeCore();
        using var server = new PowerSharpMcpServer(new PowerSharpMcpServerOptions(), core);
        await server.RunAsync(Stream.Null, Stream.Null, "someone", CancellationToken.None);
        Assert.AreEqual("someone", core.Principal);
        Assert.IsGreaterThan(15, core.ToolCount);
        Assert.IsFalse(core.Result!.IsError);
    }

    [TestMethod]
    public void Sdk_TypesOfThePackage_StayInTheCoreAndTheProtocolFolder()
    {
        string[] others = ["PowerSharp.Mcp", "PowerSharp.Mcp.Server", "PowerSharp.Mcp.Sandbox", "PowerSharp.Mcp.Prompts"];
        foreach (Type type in typeof(IMcpApplication).Assembly.GetTypes().Where(type => others.Contains(type.Namespace) || type.IsAssignableTo(typeof(IMcpApplication)) || type == typeof(IMcpServerCore)))
        {
            IEnumerable<Type> used = type.GetMethods(All)
                .SelectMany(static method => method.GetParameters().Select(static item => item.ParameterType).Append(method.ReturnType))
                .Concat(type.GetFields(All).Select(static field => field.FieldType));
            Assert.IsFalse(used.Any(static item => item.Assembly.GetName().Name!.StartsWith("ModelContextProtocol", StringComparison.Ordinal)), type.FullName);
        }
    }

    [TestMethod]
    public void Options_Mistakes_AreRefusedAtOnce()
    {
        _ = Assert.Throws<ArgumentException>(static () => new PowerSharpMcpServer(new PowerSharpMcpServerOptions { AllowedRoots = ["decks"] }));
        _ = Assert.Throws<ArgumentException>(static () => new PowerSharpMcpServer(new PowerSharpMcpServerOptions { Tools = new ToolsetOptions { Exclude = ["save_presentatoin"] } }));
        using var session = new PresentationSession();
        _ = Assert.Throws<ArgumentException>(() => new PowerSharpMcpServer(new PowerSharpMcpServerOptions { Tools = new ToolsetOptions { Session = session } }));
    }

    private sealed class FakeCore : IMcpServerCore
    {
        public Task RunAsync(IMcpApplication application, McpHttpRequest request, IMcpHttpReply reply, CancellationToken cancellationToken)
        {
            throw new NotSupportedException();
        }

        internal string? Principal { get; private set; }

        internal int ToolCount { get; private set; }

        internal McpToolResult? Result { get; private set; }

        public async Task RunAsync(IMcpApplication application, string principal, Stream input, Stream output, CancellationToken cancellationToken)
        {
            Principal = principal;
            var caller = new McpCaller(principal, "2026-07-28");
            ToolCount = (await application.ListToolsAsync(caller, null, cancellationToken)).Items.Count;
            Result = await application.CallToolAsync(caller, "create_presentation", new Dictionary<string, JsonElement>(), cancellationToken);
        }
    }
}
