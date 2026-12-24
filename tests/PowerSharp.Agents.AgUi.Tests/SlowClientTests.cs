// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Agents.TestKit;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.AgUi.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-510")]
public sealed class SlowClientTests
{
    [TestMethod]
    public async Task Client_ThatDoesNotRead_LosesItsRunAndLearnsOfIt()
    {
        // The server holds 4 KB for the client and the host 20 events. The model says far more than that.
        string[] chunks = [.. Enumerable.Range(0, 2_000).Select(i => "word " + i + " ")];
        await using AgUiTest test = await AgUiTest.CreateAsync(
            new ChatScript().Turn(turn => turn.StreamText(chunks)),
            options => options with { Limits = AgentHostLimits.Default with { MaxQueuedEvents = 20 } },
            bufferSize: 4 * 1024);
        using HttpResponseMessage response = await test.SendAsync(test.Input("Tell me everything.").ToJsonString());
        Assert.IsTrue(
            await Task.Run(() => SpinWait.SpinUntil(() => test.StateAsync().GetAwaiter().GetResult().Run is { State: RunState.Cancelled }, AgUiTest.Patience)),
            "The run does not wait for a client that does not read.");
        var stream = AgUiStream.Read(await response.Content.ReadAsStringAsync().WaitAsync(AgUiTest.Patience), AgUiTest.Thread, "client-run-1");
        Assert.AreEqual("cancelled", stream.Outcome);
        CollectionAssert.AreEqual((string[])["STATE_SNAPSHOT", "MESSAGES_SNAPSHOT", "RUN_FINISHED"], stream.Types[^3..], "What was lost is made good by snapshots.");
        Assert.AreEqual("cancelled", stream.State!.Value.GetProperty("run").GetProperty("state").GetString());
    }
}
