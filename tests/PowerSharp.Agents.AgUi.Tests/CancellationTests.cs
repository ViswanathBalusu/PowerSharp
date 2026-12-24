// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Agents.TestKit;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.AgUi.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-211")]
public sealed class CancellationTests
{
    [TestMethod]
    public async Task Client_ThatClosesTheStream_CancelsItsRun()
    {
        await using AgUiTest test = await AgUiTest.CreateAsync(new ChatScript().Turn(turn => turn.WaitForCancellation()).Respond("Hello again."));
        HttpResponseMessage response = await test.SendAsync(test.Input("Hi").ToJsonString());
        await WaitAsync(() => test.Kit.Client.ConsumedTurnCount == 1);
        response.Dispose();
        await WaitAsync(() => test.StateAsync().GetAwaiter().GetResult().Run is { State: RunState.Cancelled });

        // The workspace is free for the next run.
        Assert.AreEqual("success", (await test.StreamAsync(test.Input("Hi again", "client-run-2", await test.HistoryAsync(), "message-2"))).Outcome);
    }

    [TestMethod]
    public async Task Cancel_ThroughAnotherDoor_EndsTheStream()
    {
        await using AgUiTest test = await AgUiTest.CreateAsync(new ChatScript().Turn(turn => turn.WaitForCancellation()));
        Task<AgUiStream> reading = test.StreamAsync(test.Input("Hi"));
        await WaitAsync(() => test.Kit.Client.ConsumedTurnCount == 1);
        await test.Host.CancelRunAsync(AgUiTest.Ann, (await test.StateAsync()).Run!.Id);
        Assert.AreEqual("cancelled", (await reading).Outcome);
    }

    private static async Task WaitAsync(Func<bool> condition)
    {
        Assert.IsTrue(await Task.Run(() => SpinWait.SpinUntil(condition, AgUiTest.Patience)));
    }
}
