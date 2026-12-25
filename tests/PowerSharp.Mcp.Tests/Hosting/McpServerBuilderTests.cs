// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Net;
using System.Text.Json;
using PowerSharp.Ai;
using PowerSharp.Primitives.Limits;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Hosting;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-093")]
public sealed class McpServerBuilderTests
{
    private static readonly McpHttpOptions s_freePort = new() { Endpoint = new IPEndPoint(IPAddress.Loopback, 0) };

    [TestMethod]
    public async Task Build_WithoutSettings_SpeaksOverStdioAndHasNoFileAccess()
    {
        await using McpServerHost host = new McpServerBuilder().Build();
        Assert.IsTrue(host.IsStdio);
        Assert.IsNull(host.Address);
        Assert.IsEmpty(host.Server.Options.AllowedRoots);

        await host.StartAsync();
        Assert.IsNull(host.Address, "Only HTTP opens a port.");
        await using var client = new TestClient(host.Server, owns: false);
        _ = await client.UseAsync("create_presentation");
        _ = await client.FailAsync("save_presentation", """{"path":"deck.pptx"}""", "PSA0503");
    }

    [TestMethod]
    public async Task Build_WithEverySetting_GivesThemToTheServer()
    {
        using var directory = new TestTempDirectory();
        using var session = new PresentationSession();
        var approval = new Approver();
        await using McpServerHost host = new McpServerBuilder(new PowerSharpMcpServerOptions { AcceptLegacyClients = false })
            .AllowDirectories(directory.Path)
            .AllowDirectories(Path.Combine(directory.Path, "other"))
            .UseLimits(new McpServerLimits { MaxOpenDecks = 2, MaxFileBytes = 1000, MaxRenderPixels = 5000, MaxResultTokens = 300, CallTimeout = TimeSpan.FromMinutes(5), DeckIdleTimeout = TimeSpan.FromMinutes(1), Content = ResourceLimits.Server })
            .UseApproval(approval)
            .UseSessions(new Provider(session))
            .Configure(static options => options with { AllowOverwriteWithoutApproval = true })
            .Build();

        PowerSharpMcpServerOptions options = host.Server.Options;
        Assert.IsFalse(options.AcceptLegacyClients);
        Assert.HasCount(2, options.AllowedRoots);
        Assert.AreEqual(2, options.Session.MaxOpenDecks);
        Assert.AreEqual(1000, options.Session.Limits.MaxInputBytes);
        Assert.AreEqual(ResourceLimits.Server.MaxSlides, options.Session.Limits.MaxSlides);
        Assert.AreEqual(TimeSpan.FromMinutes(5), options.Session.Limits.MaxDuration, "An operation must not end before the call does.");
        Assert.AreEqual(5000, options.Tools.MaxRenderPixels);
        Assert.AreEqual(300, options.Tools.MaxResultTokens);
        Assert.AreEqual(TimeSpan.FromMinutes(5), options.CallTimeout);
        Assert.AreEqual(TimeSpan.FromMinutes(1), options.DeckIdleTimeout);
        Assert.AreSame(approval, options.Tools.Approval);
        Assert.IsTrue(options.AllowOverwriteWithoutApproval);

        await using var client = new TestClient(host.Server, owns: false);
        string deck = (await client.UseAsync("create_presentation")).GetProperty("deck").GetString()!;
        Assert.AreEqual(deck, session.GetDecks().Single().Deck.ToString(), "The deck is in the session of the host.");
    }

    [TestMethod]
    public void Limits_Defaults_AreThoseOfTheServer()
    {
        PowerSharpMcpServerOptions options = McpServerLimits.Default.ApplyTo(PowerSharpMcpServerOptions.Default);
        Assert.AreEqual(PowerSharpMcpServerOptions.Default.Session.Limits, options.Session.Limits);
        Assert.AreEqual(PowerSharpMcpServerOptions.Default.Session.MaxOpenDecks, options.Session.MaxOpenDecks);
        Assert.AreEqual(PowerSharpMcpServerOptions.Default.Tools, options.Tools);
        Assert.AreEqual(PowerSharpMcpServerOptions.Default.CallTimeout, options.CallTimeout);
        Assert.AreEqual(PowerSharpMcpServerOptions.Default.DeckIdleTimeout, options.DeckIdleTimeout);
    }

    [TestMethod]
    public async Task RunAsync_OverHttp_ServesUntilItIsStopped()
    {
        await using McpServerHost host = new McpServerBuilder().UseHttp(s_freePort).Build();
        Assert.IsFalse(host.IsStdio);
        await host.StartAsync();
        Uri address = host.Address!;
        using var stop = new CancellationTokenSource();
        Task run = host.RunAsync(stop.Token);
        Assert.AreEqual(address, host.Address, "The port is not opened twice.");

        await using HttpTestServer client = await HttpTestServer.StartAsync(host.Server, s_freePort);
        using HttpRequestMessage request = client.Request("tools/list");
        request.RequestUri = address;
        JsonElement tools = (await client.SendAsync(request, HttpStatusCode.OK)).GetProperty("result").GetProperty("tools");
        Assert.AreNotEqual(0, tools.GetArrayLength());

        Assert.IsFalse(run.IsCompleted);
        await stop.CancelAsync();
        await run.WaitAsync(TimeSpan.FromSeconds(30));
    }

    [TestMethod]
    public async Task Build_WithBothTransports_SpeaksOverBoth()
    {
        await using McpServerHost host = new McpServerBuilder().UseStdio().UseHttp(s_freePort).Build();
        Assert.IsTrue(host.IsStdio);
        await host.StartAsync();
        Assert.IsNotNull(host.Address);
    }

    [TestMethod]
    public async Task AllowDirectoriesOf_TwoPrincipals_GivesEachItsOwn()
    {
        using var directory = new TestTempDirectory();
        await using McpServerHost host = new McpServerBuilder().AllowDirectoriesOf(principal => principal == "ann" ? [directory.Path] : []).Build();
        await using var ann = new TestClient(host.Server, owns: false, "ann");
        await using var ben = new TestClient(host.Server, owns: false, "ben");
        _ = await ann.UseAsync("create_presentation");
        _ = await ann.UseAsync("save_presentation", """{"path":"deck.pptx"}""");
        _ = await ben.FailAsync("open_presentation", """{"path":"deck.pptx"}""", "PSA0503");
    }

    [TestMethod]
    public void Build_WithInvalidSettings_SaysSoBeforeAnythingRuns()
    {
        _ = Assert.ThrowsExactly<ArgumentException>(static () => new McpServerBuilder().AllowDirectories("decks").Build());
        _ = Assert.ThrowsExactly<ArgumentException>(static () => new McpServerBuilder().UseHttp(new McpHttpOptions { Endpoint = new IPEndPoint(IPAddress.Any, 8931) }).Build());
        _ = Assert.ThrowsExactly<ArgumentException>(static () => new McpServerBuilder().UseHttp(new McpHttpOptions { HostAuthentication = new McpHostAuthentication { PrincipalOf = static _ => null } }).Build());
        _ = Assert.ThrowsExactly<ArgumentException>(static () => new McpServerBuilder().UseLimits(new McpServerLimits { MaxOpenDecks = 0 }));
        _ = Assert.ThrowsExactly<ArgumentException>(static () => new McpServerBuilder().UseLimits(new McpServerLimits { CallTimeout = TimeSpan.Zero }));
        _ = Assert.ThrowsExactly<ArgumentException>(static () => new McpServerBuilder().UseModel(new McpModelOptions { Client = null! }).Build());
    }

    private sealed class Approver : IApprovalHandler
    {
        public ValueTask<ApprovalDecision> RequestApprovalAsync(ApprovalRequest request, CancellationToken cancellationToken)
        {
            return ValueTask.FromResult(ApprovalDecision.Approved);
        }
    }

    private sealed class Provider(PresentationSession session) : IPresentationSessionProvider
    {
        public ValueTask<PresentationSession> GetSessionAsync(string principal, CancellationToken cancellationToken)
        {
            return ValueTask.FromResult(session);
        }
    }
}
