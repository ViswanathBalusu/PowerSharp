// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Operations;
using PowerSharp.Agents.Tests.Runs;
using PowerSharp.Ai;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Edits;

/// <summary>What a person changes directly: with a version or not at all, and seen by everybody.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-163")]
public sealed class UserEditTests
{
    private const string Rename = """{"op":"setText","target":"slide:256/shape:2","text":"Mine"}""";

    [TestMethod]
    public async Task Edit_IsAppliedToldAndLoggedAsTheOneOfAPerson()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "One");
        AgentUiState state = await host.GetStateAsync(TestHost.Ann, id);
        UserEditResult result = await host.ApplyUserEditAsync(Edit(id, Rename, state.Workspace.Version, "agent:api:r_x"));
        Assert.AreEqual(ApplyStatus.Applied, result.Apply!.Status);
        Assert.IsNull(result.ErrorCode);
        Assert.AreEqual(state.Workspace.Version, result.VersionBefore);
        Assert.IsGreaterThan(result.VersionBefore, result.VersionAfter);

        AgentUiState after = await host.GetStateAsync(TestHost.Ann, id);
        Assert.AreEqual(result.VersionAfter, after.Workspace.Version);
        Assert.IsTrue(after.Workspace.CanUndo);
        Assert.AreEqual("Mine", after.Slides[0].Title);
        DeckChange change = await ChangeAfterAsync(host, id, state.Seq);
        Assert.AreEqual(new ChangeOrigin(ChangeOriginKind.User, ChangeChannel.Web, null, TestHost.Ann), change.Origin);
        Assert.AreEqual("user:web", (await host.LogAsync(TestHost.Ann, id)).Single().Actor, "What the request says about its origin does not count.");
    }

    [TestMethod]
    public async Task StaleOrMissingVersion_ChangesNothing()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "One");
        long version = (await host.GetStateAsync(TestHost.Ann, id)).Workspace.Version;
        _ = await host.ApplyUserEditAsync(Edit(id, Rename, version));
        AgentUiState state = await host.GetStateAsync(TestHost.Ann, id);
        var missing = new UserHistoryEdit(TestHost.Ann, id, null);
        var stale = new UserHistoryEdit(TestHost.Ann, id, version);

        UserEditResult edit = await host.ApplyUserEditAsync(Edit(id, Rename.Replace("Mine", "Other", StringComparison.Ordinal), version));
        Assert.AreEqual("PSA3801", edit.ErrorCode);
        Assert.AreEqual(ApplyStatus.Rejected, edit.Apply!.Status);
        foreach (UserEditResult result in new[] { await host.UndoAsync(stale), await host.RedoAsync(stale), await host.UndoToCheckpointAsync(stale, "x") })
        {
            Assert.AreEqual(new UserEditResult(state.Workspace.Version, state.Workspace.Version) { ErrorCode = "PSA3801" }, result);
        }

        Assert.IsNull(await host.CreateCheckpointAsync(stale, "x"));
        foreach (Func<Task> call in (Func<Task>[])
        [
            async () => await host.ApplyUserEditAsync(Edit(id, Rename, null)),
            async () => await host.UndoAsync(missing),
            async () => await host.RedoAsync(missing),
            async () => await host.UndoToCheckpointAsync(missing, "x"),
            async () => await host.CreateCheckpointAsync(missing, "x"),
        ])
        {
            Assert.AreEqual("/ifMatchVersion", (await TestHost.FailsAsync("PSA4110", call)).RequestPointer);
        }

        Assert.AreEqual(state, await host.GetStateAsync(TestHost.Ann, id));
        Assert.IsEmpty(await host.GetCheckpointsAsync(TestHost.Ann, id));
    }

    [TestMethod]
    public async Task RejectedBatch_ChangesNothingAndSaysWhy()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "One");
        AgentUiState state = await host.GetStateAsync(TestHost.Ann, id);
        UserEditResult result = await host.ApplyUserEditAsync(
            Edit(id, Rename + """,{"op":"setText","target":"slide:999/shape:2","text":"None"}""", state.Workspace.Version));
        Assert.AreEqual("PSA3803", result.ErrorCode);
        Assert.AreEqual(result.VersionBefore, result.VersionAfter);
        Assert.AreEqual(state, await host.GetStateAsync(TestHost.Ann, id));
    }

    [TestMethod]
    public async Task UndoAndRedo_GoAcrossChangesOfAgentAndPerson()
    {
        await using RunTest test = await RunTest.CreateAsync(
            new ChatScript().Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("a", RunTest.SetTitle("slide:256", "Agent")))).Respond("Done."));
        RunTest.AssertCompleted(await test.RunAsync());
        AgentHost host = test.Host;
        AgentUiState state = await test.StateAsync();
        long version = (await host.ApplyUserEditAsync(new UserEdit(
            TestHost.Ann, test.Workspace, TestHost.Request(RunTest.SetTitle("slide:257", "Person"), $"\"ifMatchVersion\":{state.Workspace.Version},"), ChangeChannel.Web))).VersionAfter;
        long seq = (await test.StateAsync()).Seq;

        UserEditResult undo = await host.UndoAsync(new UserHistoryEdit(TestHost.Ann, test.Workspace, version, ChangeChannel.Web), steps: 5);
        Assert.AreEqual(2, undo.Steps, "There are no more.");
        Assert.AreEqual(version + 2, undo.VersionAfter);
        CollectionAssert.AreEqual((string[])["One", "Two"], await test.TitlesAsync());
        DeckChange change = await ChangeAfterAsync(host, test.Workspace, seq);
        Assert.AreEqual(SessionCommitKind.Undo, change.Kind);
        Assert.AreEqual(new ChangeOrigin(ChangeOriginKind.User, ChangeChannel.Web, null, TestHost.Ann), change.Origin);
        Assert.IsTrue((await test.StateAsync()).Workspace is { CanUndo: false, CanRedo: true });

        UserEditResult nothing = await host.UndoAsync(new UserHistoryEdit(TestHost.Ann, test.Workspace, undo.VersionAfter));
        Assert.AreEqual(new UserEditResult(undo.VersionAfter, undo.VersionAfter), nothing);
        UserEditResult redo = await host.RedoAsync(new UserHistoryEdit(TestHost.Ann, test.Workspace, undo.VersionAfter));
        Assert.AreEqual(1, redo.Steps);
        CollectionAssert.AreEqual((string[])["Agent", "Two"], await test.TitlesAsync());
        redo = await host.RedoAsync(new UserHistoryEdit(TestHost.Ann, test.Workspace, redo.VersionAfter), steps: 100);
        Assert.AreEqual(1, redo.Steps);
        CollectionAssert.AreEqual((string[])["Agent", "Person"], await test.TitlesAsync());
        foreach (int steps in (int[])[0, 101])
        {
            Assert.AreEqual("/steps", (await TestHost.FailsAsync(
                "PSA4110", async () => await host.UndoAsync(new UserHistoryEdit(TestHost.Ann, test.Workspace, redo.VersionAfter), steps))).RequestPointer);
        }
    }

    [TestMethod]
    public async Task Checkpoint_BringsItsStateBack()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "One");
        long version = await host.EditAsync(id, "First");
        WorkspaceCheckpoint checkpoint = (await host.CreateCheckpointAsync(new UserHistoryEdit(TestHost.Ann, id, version), " Draft 1 "))!;
        Assert.AreEqual(new WorkspaceCheckpoint("Draft 1", version), checkpoint);
        AgentUiState state = await host.GetStateAsync(TestHost.Ann, id);
        Assert.AreEqual(version, state.Workspace.Version, "A checkpoint is no change.");
        _ = await host.EditAsync(id, "Second");
        version = await host.EditAsync(id, "Third");
        CollectionAssert.AreEqual(new[] { checkpoint }, (await host.GetCheckpointsAsync(TestHost.Ann, id)).ToArray());

        UserEditResult back = await host.UndoToCheckpointAsync(new UserHistoryEdit(TestHost.Ann, id, version), "Draft 1");
        Assert.AreEqual(2, back.Steps);
        CollectionAssert.AreEqual((string[])["First"], await host.TitlesAsync(TestHost.Ann, id));
        Assert.AreEqual(0, (await host.UndoToCheckpointAsync(new UserHistoryEdit(TestHost.Ann, id, back.VersionAfter), "Draft 1")).Steps);

        // Before the checkpoint there is no way to it by undo.
        long before = (await host.UndoAsync(new UserHistoryEdit(TestHost.Ann, id, back.VersionAfter))).VersionAfter;
        foreach (string name in (string[])["Draft 1", "draft 1", ""])
        {
            Assert.AreEqual("/name", (await TestHost.FailsAsync(
                "PSA4110", async () => await host.UndoToCheckpointAsync(new UserHistoryEdit(TestHost.Ann, id, before), name))).RequestPointer);
        }

        CollectionAssert.AreEqual((string[])["One"], await host.TitlesAsync(TestHost.Ann, id));
        long after = (await host.RedoAsync(new UserHistoryEdit(TestHost.Ann, id, before), steps: 3)).VersionAfter;
        Assert.AreEqual(2, (await host.UndoToCheckpointAsync(new UserHistoryEdit(TestHost.Ann, id, after), "Draft 1")).Steps, "A redo brings it back within reach.");
    }

    [TestMethod]
    public async Task Checkpoints_HaveNamesAndALimit()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "One");
        var edit = new UserHistoryEdit(TestHost.Ann, id, (await host.GetStateAsync(TestHost.Ann, id)).Workspace.Version);
        foreach (string name in (string[])["", " ", "a\nb", new string('x', 201)])
        {
            Assert.AreEqual("/name", (await TestHost.FailsAsync("PSA4110", async () => await host.CreateCheckpointAsync(edit, name))).RequestPointer);
        }

        for (int i = 0; i < AgentHost.MaxCheckpoints; i++)
        {
            Assert.IsNotNull(await host.CreateCheckpointAsync(edit, "Point " + i));
        }

        _ = await TestHost.FailsAsync("PSA4110", async () => await host.CreateCheckpointAsync(edit, "One more"));
        Assert.IsNotNull(await host.CreateCheckpointAsync(edit, "Point 3"), "It moves; there are not more.");
        Assert.HasCount(AgentHost.MaxCheckpoints, await host.GetCheckpointsAsync(TestHost.Ann, id));
    }

    [TestMethod]
    public async Task ForeignPrincipal_FindsNothing()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "One");
        var edit = new UserHistoryEdit(TestHost.Bob, id, 1);
        foreach (Func<Task> call in (Func<Task>[])
        [
            async () => await host.ApplyUserEditAsync(new UserEdit(TestHost.Bob, id, TestHost.Request(Rename, "\"ifMatchVersion\":1,"))),
            async () => await host.UndoAsync(edit),
            async () => await host.RedoAsync(edit),
            async () => await host.CreateCheckpointAsync(edit, "x"),
            async () => await host.UndoToCheckpointAsync(edit, "x"),
            async () => await host.GetCheckpointsAsync(TestHost.Bob, id),
        ])
        {
            _ = await TestHost.FailsAsync("PSA4101", call);
        }
    }

    [TestMethod]
    public async Task ImportFromAnotherWorkspace_IsRefused()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "One");
        string other = await host.CreateAsync(TestHost.Ann, "Secret");
        long version = (await host.GetStateAsync(TestHost.Ann, id)).Workspace.Version;
        foreach (string source in new[] { other, Workspace.HandleOf(other).ToString() })
        {
            UserEditResult result = await host.ApplyUserEditAsync(Edit(id, $$"""{"op":"importSlides","source":{"handle":"{{source}}"},"slides":["slide:256"]}""", version));
            Assert.AreEqual(ApplyStatus.Rejected, result.Apply!.Status);
        }

        CollectionAssert.AreEqual((string[])["One"], await host.TitlesAsync(TestHost.Ann, id));
    }

    private static UserEdit Edit(string id, string operations, long? version, string? actor = null)
    {
        ApplyRequest request = TestHost.Request(operations);
        return new UserEdit(TestHost.Ann, id, new ApplyRequest(request.Operations, request.Options with { IfMatchVersion = version, Actor = actor }), ChangeChannel.Web);
    }

    private static async Task<DeckChange> ChangeAfterAsync(AgentHost host, string id, long seq)
    {
        await using IAsyncEnumerator<WorkspaceEvent> events = host.WatchAsync(TestHost.Ann, id, seq).GetAsyncEnumerator();
        while (true)
        {
            if ((await events.NextAsync<WorkspaceUpdate>()).Change is { } change)
            {
                return change;
            }
        }
    }
}

file static class Steps
{
    /// <summary>Gives the first slide a title, and returns the version of the deck after that.</summary>
    internal static async Task<long> EditAsync(this AgentHost host, string id, string title)
    {
        long version = (await host.GetStateAsync(TestHost.Ann, id)).Workspace.Version;
        ApplyRequest request = TestHost.Request(RunTest.SetTitle("slide:256", title), $"\"ifMatchVersion\":{version},");
        return (await host.ApplyUserEditAsync(new UserEdit(TestHost.Ann, id, request))).VersionAfter;
    }
}
