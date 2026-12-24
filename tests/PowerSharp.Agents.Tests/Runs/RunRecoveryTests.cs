// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Agents.TestKit;
using PowerSharp.Agents.Tests.Interactions;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Runs;

/// <summary>Runs that a restart of the host broke off.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-091")]
public sealed class RunRecoveryTests
{
    private readonly Dictionary<string, FileSystemStores> _stores = [];

    public TestContext TestContext { get; set; } = null!;

    [TestCleanup]
    public void Close()
    {
        foreach (FileSystemStores stores in _stores.Values)
        {
            stores.Dispose();
        }

        foreach (string folder in (string[])[Folder("a"), Folder("b")])
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    [TestMethod]
    public async Task Load_SavedWhileARunWaited_FailsTheRunAndLetsAnotherStart()
    {
        await using RunTest first = await RunTest.CreateAsync(new AgentTestHost(Ask(), options => options.With(Stores("a"))));
        (List<AgentEvent> asked, Interaction question) = await first.AskAsync();
        Copy("a", "b");
        await using var second = new AgentTestHost(Ask(), options => options.With(Stores("b")) with { IdSource = new LaterIds() });
        AgentUiState state = await second.Host.GetStateAsync(TestHost.Ann, first.Workspace);
        Assert.AreEqual(asked[0].RunId, state.Run!.Id);
        Assert.AreEqual(RunState.Failed, state.Run.State);
        Assert.IsEmpty(state.Interactions);

        // Who comes back to the run hears what happened to it, and nobody can answer its question any more.
        List<AgentEvent> events = await RunTest.ReadAsync(second.Host.AttachAsync(TestHost.Ann, asked[0].RunId, asked[^1].Sequence));
        Assert.AreEqual("PSA4114", Assert.IsInstanceOfType<RunFailed>(events[^1]).Code);
        _ = await TestHost.FailsAsync("PSA4104", () => RunTest.ReadAsync(second.Host.ResumeRunAsync(
            new ResumeRequest(TestHost.Ann, asked[0].RunId, [InteractionSteps.Answer(question.Id, InteractionSteps.Yes)]))));

        // The open call has a result, so a model takes the conversation.
        IReadOnlyList<ThreadMessage> messages = (await second.Host.Threads.GetAsync(TestHost.Ann, first.Workspace, first.Thread)).Messages;
        ToolResultMessage result = messages.OfType<ToolResultMessage>().Single();
        Assert.AreEqual("a", result.ToolCallId);
        Assert.IsTrue(result.IsError);
        List<AgentEvent> next = await RunTest.ReadAsync(second.Host.StartRunAsync(first.Request("Once more.")));
        Assert.AreNotEqual(question.Id, InteractionSteps.GetQuestion(next).Id);
        CollectionAssert.AreEqual((string[])["One", "Two"], await second.Host.TitlesAsync(TestHost.Ann, first.Workspace));
    }

    [TestMethod]
    public async Task Load_SavedWhileARunWorked_FailsTheRunOnce()
    {
        await using RunTest first = await RunTest.CreateAsync(new AgentTestHost(new ChatScript().Turn(turn => turn.WaitForCancellation()), options => options.With(Stores("a"))));
        (IAsyncEnumerator<AgentEvent> running, RunStarted started) = await first.StartSilentAsync();
        Copy("a", "b");
        await running.DisposeAsync();
        await using (var second = new AgentTestHost(new ChatScript(), options => options.With(Stores("b"))))
        {
            AgentUiState state = await second.Host.GetStateAsync(TestHost.Ann, first.Workspace);
            Assert.AreEqual(started.RunId, state.Run!.Id);
            Assert.AreEqual(RunState.Failed, state.Run.State);
            Assert.HasCount(1, (await second.Host.Threads.GetAsync(TestHost.Ann, first.Workspace, first.Thread)).Messages);
        }

        // The note is gone, so the next restart finds a workspace without a run.
        await using var third = new AgentTestHost(new ChatScript().Respond("Hello."), options => options.With(Stores("b")) with { IdSource = new LaterIds() });
        Assert.IsNull((await third.Host.GetStateAsync(TestHost.Ann, first.Workspace)).Run);
        RunTest.AssertCompleted(await RunTest.ReadAsync(third.Host.StartRunAsync(first.Request())));
    }

    [TestMethod]
    public async Task Load_AfterARunThatEnded_KnowsOfNoRun()
    {
        FileSystemStores stores = Stores("a");
        await using (RunTest first = await RunTest.CreateAsync(new AgentTestHost(new ChatScript().Respond("Hello."), options => options.With(stores))))
        {
            RunTest.AssertCompleted(await first.RunAsync());
            Assert.IsNull((await stores.Workspaces.GetAsync(TestHost.Ann, first.Workspace, CancellationToken.None))!.Run);
        }
    }

    [TestMethod]
    public async Task Load_ThreadStoreFails_StillOpensTheWorkspace()
    {
        var store = new InMemoryWorkspaceStore();
        string workspace;
        await using (var host = new AgentHost(TestHost.Options() with { WorkspaceStore = store }))
        {
            workspace = await host.CreateAsync(TestHost.Ann, "One");
        }

        WorkspaceRecord record = (await store.GetAsync(TestHost.Ann, workspace, CancellationToken.None))!;
        var run = new StoredRun("r_000000000000000000000000000000ff", "t_that_is_gone", ChangeChannel.Web, record.CreatedAt);
        Assert.IsTrue(await store.UpdateAsync(TestHost.Ann, record with { Run = run }, null, CancellationToken.None));
        await using var next = new AgentHost(TestHost.Options() with { WorkspaceStore = store });
        AgentUiState state = await next.GetStateAsync(TestHost.Ann, workspace);
        Assert.AreEqual(run.Id, state.Run!.Id);
        Assert.AreEqual(ChangeChannel.Web, state.Run.Channel);
        Assert.IsNull((await store.GetAsync(TestHost.Ann, workspace, CancellationToken.None))!.Run);
    }

    private static ChatScript Ask()
    {
        return new ChatScript().Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("a", InteractionSteps.DeleteFirst)));
    }

    private string Folder(string name)
    {
        return Path.Combine(TestContext.TestRunDirectory!, "recovery-" + TestContext.TestName + "-" + name);
    }

    private FileSystemStores Stores(string name)
    {
        // One host has a folder at a time; the next one of a test gets the stores of the one before.
        if (!_stores.TryGetValue(name, out FileSystemStores? stores))
        {
            _stores.Add(name, stores = FileSystemStores.Open(Folder(name)));
        }

        return stores;
    }

    // Takes the files as they are at this moment, as if the machine had stopped.
    private void Copy(string from, string to)
    {
        foreach (string file in Directory.EnumerateFiles(Folder(from), "*", SearchOption.AllDirectories))
        {
            string target = Path.Combine(Folder(to), Path.GetRelativePath(Folder(from), file));
            _ = Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if (Path.GetFileName(file) != "lock")
            {
                File.Copy(file, target);
            }
        }
    }

    /// <summary>The IDs of a host that was started again: none of them was used before.</summary>
    private sealed class LaterIds : IIdSource
    {
        private long _last = 1_000;

        public UInt128 NextValue(EntityKind kind)
        {
            return (UInt128)Interlocked.Increment(ref _last);
        }
    }
}
