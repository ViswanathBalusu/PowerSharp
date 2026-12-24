// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Agents.TestKit;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.A2A.Tests;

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
        await using A2ATest test = await A2ATest.CreateAsync(A2ATest.Delete().Respond("Done."));
        System.Text.Json.JsonElement asked = await test.SendAsync(test.Message("Delete it."));
        System.Text.Json.JsonElement done = await test.SendAsync(test.Message([A2ATest.Answer(A2ATest.QuestionOf(asked), """{"approved":true}""")], taskId: A2ATest.IdOf(asked)));
        Assert.AreEqual(TaskStates.Completed, A2ATest.StateOf(done));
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
        Assert.AreEqual("PowerSharp.Agents.A2A", typeof(AssemblyMarker).Assembly.GetName().Name);
        Assert.IsFalse(typeof(AssemblyMarker).IsVisible, "AssemblyMarker must stay internal; this project sees it through InternalsVisibleTo.");
    }
}
