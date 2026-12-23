// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Changes;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-051")]
public sealed class OriginTests
{
    private const string Run = "r_0123456789abcdef0123456789abcdef";
    private const string Hide = """{"op":"setSlideHidden","slides":["slide:256"],"hidden":true}""";

    [TestMethod]
    public async Task UserAndAgent_AreTold()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "One");

        ChangeOrigin user = await OriginOfAsync(host, id, OriginScope.User(ChangeChannel.Web), Hide);
        ChangeOrigin run = await OriginOfAsync(host, id, OriginScope.Agent(ChangeChannel.AgUi, Run), Hide.Replace("true", "false", StringComparison.Ordinal));
        ChangeOrigin door = await OriginOfAsync(host, id, OriginScope.Agent(ChangeChannel.Mcp), Hide);

        Assert.IsTrue(user is { Kind: ChangeOriginKind.User, Channel: ChangeChannel.Web, RunId: null });
        Assert.IsTrue(run is { Kind: ChangeOriginKind.Agent, Channel: ChangeChannel.AgUi, RunId: Run });
        Assert.IsTrue(door is { Kind: ChangeOriginKind.Agent, Channel: ChangeChannel.Mcp, RunId: null });
        Assert.AreEqual(TestHost.Ann, run.Principal);
    }

    [TestMethod]
    public async Task ChangeOfTheHost_IsOfTheSystem()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "One");

        ChangeOrigin origin = await OriginOfAsync(host, id, OriginScope.System, Hide);

        Assert.IsTrue(origin is { Kind: ChangeOriginKind.System, Channel: ChangeChannel.Api, RunId: null });
        Assert.AreEqual(TestHost.Ann, origin.Principal);
    }

    [TestMethod]
    public async Task ActorOfARequest_IsIgnored()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "One");
        var request = new AgentInterface.Operations.ApplyRequest(
            TestHost.Request(Hide).Operations, new AgentInterface.Operations.ApplyOptions { Actor = "user:web" });
        long before = (await host.GetStateAsync(TestHost.Ann, id)).Seq;
        _ = await host.ApplyAsync(TestHost.Ann, id, request, OriginScope.Agent(ChangeChannel.A2A, Run));

        await using IAsyncEnumerator<WorkspaceEvent> events = host.WatchAsync(TestHost.Ann, id, before).GetAsyncEnumerator();
        ChangeOrigin origin = (await events.NextAsync<WorkspaceUpdate>()).Change!.Origin;

        Assert.IsTrue(origin is { Kind: ChangeOriginKind.Agent, Channel: ChangeChannel.A2A, RunId: Run });
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("test")]
    [DataRow("user")]
    [DataRow("User:Web")]
    [DataRow("user:0")]
    [DataRow("0:web")]
    [DataRow("user:web:r_0123456789abcdef0123456789abcdef")]
    [DataRow("agent:agui:r_1")]
    [DataRow("agent:agui:")]
    [DataRow("agent:agui:r_0123456789abcdef0123456789abcdef:x")]
    public void Parse_TagThatTheHostDidNotWrite_IsTheSystem(string? tag)
    {
        Assert.AreEqual(OriginScope.System, OriginScope.Parse(tag));
    }

    [TestMethod]
    public void Parse_TagsOfTheHost_GivesTheSame()
    {
        foreach (ChangeChannel channel in Enum.GetValues<ChangeChannel>())
        {
            foreach (OriginScope scope in (OriginScope[])[OriginScope.User(channel), OriginScope.Agent(channel), OriginScope.Agent(channel, Run)])
            {
                Assert.AreEqual(scope, OriginScope.Parse(scope.ToTag()));
            }
        }

        Assert.AreEqual("agent:agui:" + Run, OriginScope.Agent(ChangeChannel.AgUi, Run).ToTag());
        Assert.AreEqual(OriginScope.System, OriginScope.Parse(OriginScope.System.ToTag()));
        _ = Assert.ThrowsExactly<ArgumentException>(() => OriginScope.Agent(ChangeChannel.Web, "r_1:x"));
    }

    private static async Task<ChangeOrigin> OriginOfAsync(AgentHost host, string id, OriginScope origin, string operation)
    {
        long before = (await host.GetStateAsync(TestHost.Ann, id)).Seq;
        _ = await host.ApplyAsync(TestHost.Ann, id, operation, origin);
        await using IAsyncEnumerator<WorkspaceEvent> events = host.WatchAsync(TestHost.Ann, id, before).GetAsyncEnumerator();
        return (await events.NextAsync<WorkspaceUpdate>()).Change!.Origin;
    }
}
