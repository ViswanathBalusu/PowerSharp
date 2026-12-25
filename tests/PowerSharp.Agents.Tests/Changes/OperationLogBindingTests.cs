// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.AgentInterface.History;
using PowerSharp.Ai;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Changes;

/// <summary>The operation log of a workspace: what it says, and that it outlives the deck in memory.</summary>
[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-054")]
public sealed class OperationLogBindingTests
{
    private const string Run = "r_0123456789abcdef0123456789abcdef";
    private const string Question = "i_0123456789abcdef0123456789abcdef";
    private const string Hide = """{"op":"setSlideHidden","slides":["slide:256"],"hidden":true}""";
    private const string Show = """{"op":"setSlideHidden","slides":["slide:256"],"hidden":false}""";

    [TestMethod]
    public async Task ChangesOfEverybody_AreInTheLogAsInTheFeed()
    {
        var clock = new TestClock();
        await using var host = new AgentHost(TestHost.Options(clock));
        string id = await host.CreateAsync(TestHost.Ann, "One");
        long before = (await host.GetStateAsync(TestHost.Ann, id)).Seq;
        (OriginScope Origin, string Operation)[] script =
        [
            (OriginScope.User(ChangeChannel.Web), Hide),
            (OriginScope.Agent(ChangeChannel.AgUi, Run), Show),
            (OriginScope.Agent(ChangeChannel.AgUi, Run, Question), Hide),
            (OriginScope.Agent(ChangeChannel.Mcp), Show),
            (OriginScope.System, Hide),
        ];
        foreach ((OriginScope origin, string operation) in script)
        {
            _ = await host.ApplyAsync(TestHost.Ann, id, operation, origin);
            clock.Advance(TimeSpan.FromSeconds(1));
        }

        IReadOnlyList<OperationLogEntry> log = await host.LogAsync(TestHost.Ann, id);
        Assert.HasCount(script.Length, log);
        await using IAsyncEnumerator<WorkspaceEvent> events = host.WatchAsync(TestHost.Ann, id, before).GetAsyncEnumerator();
        for (int i = 0; i < script.Length; i++)
        {
            DeckChange change = await NextChangeAsync(events);
            OperationLogEntry entry = log[i];
            Assert.AreEqual(SessionCommitKind.Apply, change.Kind);
            Assert.AreEqual(i + 1, entry.Sequence);
            Assert.AreEqual(change.VersionBefore, entry.VersionBefore);
            Assert.AreEqual(change.VersionAfter, entry.VersionAfter);
            Assert.AreEqual(change.Time, entry.Timestamp);
            Assert.AreEqual(script[i].Origin, OriginScope.Parse(entry.Actor));
            Assert.AreEqual(change.Origin, OriginScope.Parse(entry.Actor).ToOrigin(TestHost.Ann));
            Assert.AreEqual("[" + script[i].Operation + "]", entry.OperationsJson);
            Assert.DoesNotContain("ann", entry.Actor!, "The principal is not in the log.");
        }
    }

    [TestMethod]
    public async Task RejectedBatchDryRunAndUndo_LeaveNoEntry()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "One");
        _ = await host.ApplyAsync(TestHost.Ann, id, TestHost.Request(Hide, "\"dryRun\":true,"));
        _ = await host.ApplyAsync(TestHost.Ann, id, TestHost.Request(Hide, "\"ifMatchVersion\":999,"), expected: AgentInterface.Operations.ApplyStatus.Rejected);
        Assert.IsEmpty(await host.LogAsync(TestHost.Ann, id));
        _ = await host.ApplyAsync(TestHost.Ann, id, Hide);
        using (WorkspaceAccess access = await host.Catalog().AcquireAsync(TestHost.Ann, id, exclusive: true, CancellationToken.None))
        {
            Assert.IsNotNull(await access.UndoAsync(OriginScope.User(ChangeChannel.Web), CancellationToken.None));
        }

        Assert.HasCount(1, await host.LogAsync(TestHost.Ann, id));
    }

    [TestMethod]
    [Requirement("FR-ENH-263")]
    public async Task ChangesAfterTheLogWasRemoved_AreStoredAndListed()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "One");
        _ = await host.ApplyAsync(TestHost.Ann, id, Hide);
        _ = await host.ApplyAsync(TestHost.Ann, id, Show);
        Assert.HasCount(2, await host.LogAsync(TestHost.Ann, id));

        // Removes the two entries in memory, which are stored, and leaves no entry itself.
        _ = await host.ApplyAsync(TestHost.Ann, id, """{"op":"sanitizeDocument","categories":["operationLog"]}""");
        _ = await host.ApplyAsync(TestHost.Ann, id, Hide);
        using (WorkspaceAccess access = await host.Catalog().AcquireAsync(TestHost.Ann, id, exclusive: false, CancellationToken.None))
        {
            ChangePage page = await new ChangeList(host.Options.WorkspaceStore).ReadAsync(access, 0, 10, CancellationToken.None);
            Assert.AreEqual(3, page.Total);
            CollectionAssert.AreEqual((long[])[3, 2, 1], page.Changes.Select(change => change.Sequence).ToArray());
        }

        Assert.HasCount(3, await host.LogAsync(TestHost.Ann, id));
        _ = await host.ApplyAsync(TestHost.Ann, id, Show);
        CollectionAssert.AreEqual((long[])[1, 2, 3, 4], (await host.LogAsync(TestHost.Ann, id)).Select(entry => entry.Sequence).ToArray());
    }

    [TestMethod]
    public async Task FileSystem_GoesOnAfterARestart()
    {
        using var directory = new TestTempDirectory();
        string root = directory.GetPath("root");
        string id;
        using (var stores = FileSystemStores.Open(root))
        {
            await using var host = new AgentHost(TestHost.Options().With(stores));
            id = await host.CreateAsync(TestHost.Ann, "One");
            _ = await host.ApplyAsync(TestHost.Ann, id, Hide);
            Assert.HasCount(1, await host.LogAsync(TestHost.Ann, id));
            _ = await host.ApplyAsync(TestHost.Ann, id, Show);
        }

        string file = Directory.EnumerateFiles(root, "oplog.jsonl", SearchOption.AllDirectories).Single();
        Assert.AreEqual(id, Path.GetFileName(Path.GetDirectoryName(file)));
        using (var stores = FileSystemStores.Open(root))
        {
            await using var host = new AgentHost(TestHost.Options().With(stores));
            _ = await host.ApplyAsync(TestHost.Ann, id, Hide, OriginScope.Agent(ChangeChannel.Mcp));
        }

        IReadOnlyList<OperationLogEntry> log = OperationLogJsonl.Parse(await File.ReadAllTextAsync(file));
        CollectionAssert.AreEqual((long[])[1, 2, 3], log.Select(entry => entry.Sequence).ToArray());
        CollectionAssert.AreEqual((string[])["user:web", "user:web", "agent:mcp"], log.Select(entry => entry.Actor).ToArray());
    }

    [TestMethod]
    public async Task LargerThanTheLimit_LosesTheOldestEntries()
    {
        const int Limit = 1_000;
        await using var host = new AgentHost(TestHost.Options() with { Limits = new AgentHostLimits { MaxOperationLogBytes = Limit } });
        string id = await host.CreateAsync(TestHost.Ann, "One");
        for (int i = 1; i <= 20; i++)
        {
            _ = await host.ApplyAsync(TestHost.Ann, id, i % 2 == 0 ? Show : Hide);
            if (i % 3 == 0)
            {
                await host.Workspaces.SaveAsync(TestHost.Ann, id);
            }
        }

        IReadOnlyList<OperationLogEntry> log = await host.LogAsync(TestHost.Ann, id);
        Assert.IsGreaterThan(2, log.Count);
        Assert.IsLessThanOrEqualTo(Limit, Encoding.UTF8.GetByteCount(OperationLogJsonl.ToText(log)));
        CollectionAssert.AreEqual(Enumerable.Range(20 - log.Count + 1, log.Count).Select(number => (long)number).ToArray(), log.Select(entry => entry.Sequence).ToArray());

        // One that is too large by itself is kept all the same.
        _ = await host.ApplyAsync(TestHost.Ann, id, """{"op":"setText","target":"slide:256/shape:2","text":"TEXT"}""".Replace("TEXT", new string('x', 2 * Limit), StringComparison.Ordinal));
        Assert.AreEqual(21, (await host.LogAsync(TestHost.Ann, id)).Single().Sequence);
    }

    [TestMethod]
    public async Task LogThatCannotBeWritten_KeepsNothingElseFromBeingSaved()
    {
        var store = new SwitchableWorkspaceStore();
        await using var host = new AgentHost(TestHost.Options() with { WorkspaceStore = store });
        string id = await host.CreateAsync(TestHost.Ann, "One");
        store.RefusesLog = true;
        await host.AddSlideAsync(TestHost.Ann, id, "Two");
        AgentHostException exception = await TestHost.FailsAsync("PSA4114", async () => await host.Workspaces.SaveAsync(TestHost.Ann, id));
        Assert.DoesNotContain("/srv", exception.Message);
        Assert.AreEqual("PSA4114", (await host.GetStateAsync(TestHost.Ann, id)).Workspace.Error);
        await using (Stream deck = (await store.OpenDeckAsync(TestHost.Ann, id, CancellationToken.None))!)
        {
            using Presentation presentation = await Presentation.LoadAsync(deck);
            Assert.HasCount(2, presentation.Slides);
        }

        store.RefusesLog = false;
        Assert.HasCount(1, await host.LogAsync(TestHost.Ann, id), "The entry comes with the next save, once.");
        Assert.HasCount(1, await host.LogAsync(TestHost.Ann, id));
        Assert.IsTrue((await host.GetStateAsync(TestHost.Ann, id)).Workspace is { Saved: true, Error: null });
    }

    [TestMethod]
    [DataRow("no entry\n")]
    [DataRow("{\"sequence\":1")]
    public async Task DamagedLog_IsReportedAndLeftAsItIs(string content)
    {
        var store = new SwitchableWorkspaceStore();
        var host = new AgentHost(TestHost.Options() with { WorkspaceStore = store });
        string id = await host.CreateAsync(TestHost.Ann, "One");
        _ = await store.WriteLogAsync(TestHost.Ann, id, (target, token) => target.WriteAsync(Encoding.UTF8.GetBytes(content), token), CancellationToken.None);
        _ = await host.ApplyAsync(TestHost.Ann, id, Hide);
        _ = await TestHost.FailsAsync("PSA4114", async () => await host.Workspaces.SaveAsync(TestHost.Ann, id));
        using (var reader = new StreamReader((await store.OpenLogAsync(TestHost.Ann, id, CancellationToken.None))!))
        {
            Assert.AreEqual(content, await reader.ReadToEndAsync());
        }

        _ = await TestHost.FailsAsync("PSA4114", async () => await host.DisposeAsync());
    }

    private static async Task<DeckChange> NextChangeAsync(IAsyncEnumerator<WorkspaceEvent> events)
    {
        while (true)
        {
            // Saving tells the subscribers something as well.
            if ((await events.NextAsync<WorkspaceUpdate>()).Change is { } change)
            {
                return change;
            }
        }
    }
}
