// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Operations;
using PowerSharp.Ai;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Changes;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-050")]
public sealed class ChangeFeedTests
{
    private static readonly string[] s_two = ["slide:256", "slide:257"];

    [TestMethod]
    public async Task ElementChange_NamesTheElementAndItsSlide()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "One", "Two");

        DeckChange change = await ChangeAsync(host, id, """{"op":"setText","target":"slide:257/shape:2","text":"Other"}""");

        CollectionAssert.AreEqual((string[])["slide:257/shape:2"], Texts(change.Changed));
        CollectionAssert.AreEqual((string[])["slide:257"], Texts(change.Slides));
        Assert.IsEmpty(change.Created);
        Assert.IsEmpty(change.Deleted);
        Assert.AreEqual(SessionCommitKind.Apply, change.Kind);
        Assert.IsGreaterThan(change.VersionBefore, change.VersionAfter);
        Assert.AreEqual(host.Options.TimeProvider.GetUtcNow(), change.Time);
    }

    [TestMethod]
    public async Task SlideChanges_NameTheSlidesThatAreNewOrGoneOrElsewhere()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "One", "Two");

        DeckChange added = await ChangeAsync(host, id, """{"op":"addSlide","layout":{"type":"titleOnly"}}""");
        Assert.Contains("slide:258", Texts(added.Created));
        CollectionAssert.AreEqual((string[])["slide:258"], Texts(added.Slides), "The others stay where they are.");

        DeckChange moved = await ChangeAsync(host, id, """{"op":"moveSlide","slides":["slide:258"],"position":0}""");
        CollectionAssert.AreEqual((string[])["slide:258", "slide:256", "slide:257"], Texts(moved.Slides), "Every slide has another number.");

        DeckChange deleted = await ChangeAsync(host, id, """{"op":"deleteSlide","slides":["slide:256"]}""");
        Assert.Contains("slide:256", Texts(deleted.Deleted));
        CollectionAssert.AreEqual((string[])["slide:257"], Texts(deleted.Slides), "Only what is still there and has moved up.");
    }

    [TestMethod]
    public async Task DeckChange_AffectsEverySlide()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "One", "Two");

        DeckChange change = await ChangeAsync(host, id, """{"op":"setSlideSize","width":"10in","height":"10in","scaling":"ensureFit"}""");

        CollectionAssert.AreEqual(s_two, Texts(change.Slides));
    }

    [TestMethod]
    public async Task Changes_AreCountedAndUndoAndRedoAreChanges()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "One");
        DeckChange first = await ChangeAsync(host, id, """{"op":"setText","target":"slide:256/shape:2","text":"Other"}""");
        long after = (await host.GetStateAsync(TestHost.Ann, id)).Seq;
        using (WorkspaceAccess access = await host.Catalog().AcquireAsync(TestHost.Ann, id, exclusive: true, CancellationToken.None))
        {
            Assert.IsNotNull(await access.UndoAsync(OriginScope.User(ChangeChannel.Web), CancellationToken.None));
            Assert.IsNotNull(await access.RedoAsync(OriginScope.User(ChangeChannel.Web), CancellationToken.None));
        }

        await using IAsyncEnumerator<WorkspaceEvent> events = host.WatchAsync(TestHost.Ann, id, after).GetAsyncEnumerator();
        DeckChange undo = (await events.NextAsync<WorkspaceUpdate>()).Change!;
        DeckChange redo = (await events.NextAsync<WorkspaceUpdate>()).Change!;

        Assert.IsTrue(undo is { Kind: SessionCommitKind.Undo } && redo is { Kind: SessionCommitKind.Redo });
        CollectionAssert.AreEqual((long[])[first.Sequence + 1, first.Sequence + 2], (long[])[undo.Sequence, redo.Sequence]);
        CollectionAssert.AreEqual((string[])["slide:256"], Texts(undo.Slides));
        Assert.IsTrue(undo.VersionBefore == first.VersionAfter && redo.VersionAfter > undo.VersionAfter && undo.VersionAfter > first.VersionAfter, "Undoing makes a new version as well.");
    }

    [TestMethod]
    public async Task DryRunAndRejectedBatch_AreNoChanges()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "One");
        AgentUiState before = await host.GetStateAsync(TestHost.Ann, id);

        ApplyRequest dryRun = TestHost.Request("""{"op":"deleteSlide","slides":["slide:256"]}""", "\"dryRun\":true,");
        _ = await host.ApplyAsync(TestHost.Ann, id, dryRun);
        ApplyRequest wrong = TestHost.Request("""{"op":"setSlideHidden","slides":["slide:256"],"hidden":true},{"op":"deleteSlide","slides":["slide:999"]}""");
        _ = await host.ApplyAsync(TestHost.Ann, id, wrong, expected: ApplyStatus.Rejected);

        Assert.AreSame(before, await host.GetStateAsync(TestHost.Ann, id));
    }

    internal static string[] Texts(IEnumerable<AgentInterface.ElementRef> refs)
    {
        return [.. refs.Select(item => item.ToString())];
    }

    private static async Task<DeckChange> ChangeAsync(AgentHost host, string id, string operation)
    {
        long before = (await host.GetStateAsync(TestHost.Ann, id)).Seq;
        _ = await host.ApplyAsync(TestHost.Ann, id, operation);
        await using IAsyncEnumerator<WorkspaceEvent> events = host.WatchAsync(TestHost.Ann, id, before).GetAsyncEnumerator();
        return (await events.NextAsync<WorkspaceUpdate>()).Change!;
    }
}
