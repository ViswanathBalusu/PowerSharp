// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Agents.TestKit;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.AgUi.Tests;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("IR-ARC-001")]
public sealed class SmokeTests
{
    private static readonly NetworkGuard s_network = new();

    /// <summary>Compiles the paths that the tests use once, so that the first test does not pay for them out of its own time limit.</summary>
    [AssemblyInitialize]
    public static async Task WarmUpAsync(TestContext context)
    {
        await using AgUiTest test = await AgUiTest.CreateAsync(
            new ChatScript().Turn(turn => turn.RespondWithFunctionCalls(AgUiTest.Apply("a", AgUiTest.SetTitle("slide:256", "New")))).Respond("Done."));
        Assert.AreEqual("success", (await test.StreamAsync(test.Input("Hi"))).Outcome);
        context.CancellationToken.ThrowIfCancellationRequested();
    }

    /// <summary>No test of this project may reach another machine (TR-AGT-001).</summary>
    [GlobalTestCleanup]
    public static void VerifyNetwork(TestContext context)
    {
        _ = context;
        s_network.Verify();
    }

    [AssemblyCleanup]
    public static void EndGuard()
    {
        s_network.Dispose();
    }

    [TestMethod]
    public void AssemblyMarker_OwnTestProject_IsReachableAndInternal()
    {
        Assert.AreEqual("PowerSharp.Agents.AgUi", typeof(AssemblyMarker).Assembly.GetName().Name);
        Assert.IsFalse(typeof(AssemblyMarker).IsVisible, "AssemblyMarker must stay internal; this project sees it through InternalsVisibleTo.");
    }
}
