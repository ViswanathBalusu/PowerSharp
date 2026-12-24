// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using Microsoft.Extensions.AI;
using PowerSharp.Ai;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Conformance;

/// <summary>Shows that the client of the suite can do what the suite needs, over both transports (T39.17.01).</summary>
[TestClass]
[TestCategory(TestCategories.Integration)]
[Requirement("TR-AIS-002")]
public sealed class HarnessSelfTests
{
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Client_CallsAndFails_AsTheServerSays(bool isHttp)
    {
        await using McpTestHost host = await McpTestHost.StartAsync(isHttp);
        await using McpTestClient client = await host.ConnectAsync();
        _ = await McpTestHost.BuildAsync(client);
        Assert.AreEqual(2, await McpTestHost.SlidesAsync(client));
        Assert.AreEqual("PSA3805", McpTestClient.CodeOf(await client.CallAsync("describe_slide")));
        _ = await client.ErrorAsync("tools/call", """{"name":"no_such_tool"}""", -32602);

        // A wrong expectation is noticed.
        _ = await Assert.ThrowsAsync<AssertFailedException>(() => client.RequestAsync("no/such/method"));
        _ = await Assert.ThrowsAsync<AssertFailedException>(() => client.UseAsync("describe_slide"));
        _ = await Assert.ThrowsAsync<AssertFailedException>(() => client.ErrorAsync("tools/list", "{}", -32601));
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Client_AnswersQuestions_ReadsProgressAndFinishesTasks(bool isHttp)
    {
        await using McpTestHost host = await McpTestHost.StartAsync(isHttp);
        await using McpTestClient client = await host.ConnectAsync(new McpTestFeatures { Elicitation = true, Tasks = true });
        _ = await McpTestHost.BuildAsync(client);
        var asked = new List<string>();
        _ = await client.UseAsync("apply_operations", McpTestHost.DeleteSecond, question =>
        {
            asked.Add(question.Key);
            return McpTestClient.Accept;
        });
        Assert.HasCount(1, asked);
        Assert.AreEqual(1, await McpTestHost.SlidesAsync(client));

        // The end of the call is the end of its notifications.
        McpTestCall call = await client.StartAsync("tools/call", """{"name":"undo","arguments":{}}""", reportsProgress: true);
        JsonElement[] reports = await call.Notifications.ReadAllAsync().ToArrayAsync();
        Assert.IsNotEmpty(reports);
        Assert.IsTrue(call.IsAnswered);
        Assert.IsFalse(McpTestClient.IsError(await call.ResultAsync()));

        Assert.AreEqual("task", McpTestClient.TypeOf(await client.CallOnceAsync("render_contact_sheet")));
        Assert.AreEqual("image", (await client.CallAsync("render_contact_sheet")).GetProperty("content")[0].GetProperty("type").GetString());
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Client_SubscribesAndCancels(bool isHttp)
    {
        var slow = new SlowTool();
        await using McpTestHost host = await McpTestHost.StartAsync(isHttp, new PowerSharpMcpServerOptions { Tools = new ToolsetOptions { AdditionalTools = [slow.Function] } });
        await using McpTestClient client = await host.ConnectAsync();
        (McpTestCall subscription, JsonElement accepted) = await client.ListenAsync("""{"resourcesListChanged":true}""");
        Assert.IsTrue(accepted.GetProperty("resourcesListChanged").GetBoolean());
        _ = await client.UseAsync("create_presentation");
        Assert.AreEqual("notifications/resources/list_changed", (await subscription.NextAsync()).GetProperty("method").GetString());

        McpTestCall call = await client.StartAsync("tools/call", """{"name":"slow","arguments":{}}""");
        await slow.Started;
        await call.CancelAsync();
        await slow.Stopped;
        Assert.IsFalse(call.IsAnswered);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public async Task Client_OfAnOldRevision_MakesTheHandshake(bool isHttp)
    {
        await using McpTestHost host = await McpTestHost.StartAsync(isHttp);
        await using McpTestClient client = await host.ConnectAsync(new McpTestFeatures { LegacyRevision = "2025-11-25" });
        Assert.AreEqual("2025-11-25", client.Handshake.GetProperty("protocolVersion").GetString());
        _ = await McpTestHost.BuildAsync(client);
        Assert.AreEqual(2, await McpTestHost.SlidesAsync(client));
    }

    [TestMethod]
    public async Task Refusal_OfTheEndpoint_IsNoMessage()
    {
        await using McpTestHost host = await McpTestHost.StartAsync(isHttp: true, http: new McpHttpOptions { Path = "/elsewhere" });
        await using McpTestClient client = await host.ConnectAsync();
        McpTestRefusal refusal = await Assert.ThrowsExactlyAsync<McpTestRefusal>(() => client.RequestAsync("tools/list"));
        Assert.AreEqual(System.Net.HttpStatusCode.NotFound, refusal.Status);
    }
}

/// <summary>A tool of the host that works until it is stopped.</summary>
internal sealed class SlowTool
{
    private readonly TaskCompletionSource _started = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource _stopped = new(TaskCreationOptions.RunContinuationsAsynchronously);

    internal SlowTool()
    {
        Function = AIFunctionFactory.Create(RunAsync, "slow", "Works until it is stopped.");
    }

    internal AIFunction Function { get; }

    internal Task Started => _started.Task.WaitAsync(TimeSpan.FromSeconds(60));

    internal Task Stopped => _stopped.Task.WaitAsync(TimeSpan.FromSeconds(60));

    private async Task RunAsync(CancellationToken cancellationToken)
    {
        _ = _started.TrySetResult();
        try
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }
        finally
        {
            _ = _stopped.TrySetResult();
        }
    }
}
