// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface.Operations;
using PowerSharp.Agents.TestKit;
using PowerSharp.Agents.Tests.Runs;
using PowerSharp.Ai.TestKit;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Workspaces;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-030")]
public sealed class SnapshotTests
{
    [TestMethod]
    public async Task RunAndCheckpoint_EachTakeASnapshotOfTheSavedDeck()
    {
        await using RunTest test = await RunTest.CreateAsync(new ChatScript()
            .Turn(turn => turn.RespondWithFunctionCalls(RunTest.Apply("call_1", RunTest.SetTitle("slide:256", "By the agent"))))
            .Respond("Done."));
        await test.UserEditAsync("slide:256", "By a person");
        List<AgentEvent> events = await test.RunAsync();
        RunTest.AssertCompleted(events);
        Assert.IsNotNull(await test.Host.CreateCheckpointAsync(await EditOf(test), "  After the agent "));

        IReadOnlyList<WorkspaceSnapshot> snapshots = await test.Host.GetSnapshotsAsync(TestHost.Ann, test.Workspace);

        CollectionAssert.AreEqual((int[])[1, 2], snapshots.Select(item => item.Number).ToArray());
        Assert.AreEqual((SnapshotReason.Run, events[0].RunId, (string?)null, 2), (snapshots[0].Reason, snapshots[0].RunId, snapshots[0].Name, snapshots[0].SlideCount));
        Assert.AreEqual((SnapshotReason.Checkpoint, (string?)null, "After the agent", 2), (snapshots[1].Reason, snapshots[1].RunId, snapshots[1].Name, snapshots[1].SlideCount));
        CollectionAssert.AreEqual((string[])["By a person", "Two"], await SnapshotTitlesAsync(test, 1));
        CollectionAssert.AreEqual((string[])["By the agent", "Two"], await SnapshotTitlesAsync(test, 2));
    }

    [TestMethod]
    public async Task Snapshots_AreBounded_AndNoNumberIsUsedTwice()
    {
        AgentHostOptions options = TestHost.Options();
        await using var host = new AgentHost(options with { Limits = options.Limits with { MaxSnapshotsPerWorkspace = 2 } });
        string workspace = await host.CreateAsync(TestHost.Ann, "One");
        for (int i = 1; i <= 4; i++)
        {
            Assert.IsNotNull(await host.CreateCheckpointAsync(await EditOf(host, workspace), "Mark " + i));
        }

        IReadOnlyList<WorkspaceSnapshot> snapshots = await host.GetSnapshotsAsync(TestHost.Ann, workspace);

        CollectionAssert.AreEqual((string?[])["Mark 3", "Mark 4"], snapshots.Select(item => item.Name).ToArray());
        CollectionAssert.AreEqual((int[])[3, 4], snapshots.Select(item => item.Number).ToArray());
        _ = await TestHost.FailsAsync("PSA4110", async () => await host.RestoreSnapshotAsync(await EditOf(host, workspace), 1));
    }

    [TestMethod]
    public async Task Snapshots_OfAHostThatKeepsNone_AreNotTaken()
    {
        AgentHostOptions options = TestHost.Options();
        await using var host = new AgentHost(options with { Limits = options.Limits with { MaxSnapshotsPerWorkspace = 0 } });
        string workspace = await host.CreateAsync(TestHost.Ann, "One");
        Assert.IsNotNull(await host.CreateCheckpointAsync(await EditOf(host, workspace), "Mark"));
        Assert.IsEmpty(await host.GetSnapshotsAsync(TestHost.Ann, workspace));
    }

    [TestMethod]
    public async Task Restore_IsOneChangeOfAPerson_ThatUndoTakesBack()
    {
        await using var host = new AgentHost(TestHost.Options());
        string workspace = await host.CreateAsync(TestHost.Ann, "One", "Two", "Three");
        Assert.IsNotNull(await host.CreateCheckpointAsync(await EditOf(host, workspace), "Before"));
        _ = await host.ApplyAsync(TestHost.Ann, workspace, """{"op":"deleteSlide","slides":["slide:256","slide:257"]},""" + RunTest.SetTitle("slide:258", "Changed"));
        long version = (await EditOf(host, workspace)).IfMatchVersion!.Value;
        await using IAsyncEnumerator<WorkspaceEvent> events = host.WatchAsync(TestHost.Ann, workspace).GetAsyncEnumerator();
        _ = await events.NextAsync<WorkspaceReset>();

        UserEditResult restored = await host.RestoreSnapshotAsync(await EditOf(host, workspace), 1);

        Assert.IsNull(restored.ErrorCode, string.Join("; ", restored.Apply!.Errors));
        Assert.AreEqual(version, restored.VersionBefore);
        CollectionAssert.AreEqual((string[])["One", "Two", "Three"], await host.TitlesAsync(TestHost.Ann, workspace));
        DeckChange change = (await events.NextAsync<WorkspaceUpdate>()).Change!;
        Assert.AreEqual(ChangeOriginKind.User, change.Origin.Kind);
        Assert.AreEqual((restored.VersionBefore, restored.VersionAfter), (change.VersionBefore, change.VersionAfter));

        UserEditResult undone = await host.UndoAsync(await EditOf(host, workspace));

        Assert.AreEqual(1, undone.Steps);
        CollectionAssert.AreEqual((string[])["Changed"], await host.TitlesAsync(TestHost.Ann, workspace));
        AgentUiState state = await host.GetStateAsync(TestHost.Ann, workspace);
        Assert.AreEqual("slide:258", state.Slides.Single().Ref.ToString());
    }

    [TestMethod]
    public async Task Restore_BringsBackSizeSectionsNotesThemeAndProperties()
    {
        await using var host = new AgentHost(TestHost.Options());
        string workspace = await host.CreateAsync(TestHost.Ann, "One", "Two", "Three");
        _ = await host.ApplyAsync(
            TestHost.Ann,
            workspace,
            """
            {"op":"addSection","name":"Start","firstSlide":"slide:256"},
            {"op":"addSection","name":"End","firstSlide":"slide:258"},
            {"op":"addCustomShow","name":"Short","slides":["slide:258","slide:256"]},
            {"op":"setNotes","slide":"slide:257","text":"Speak slowly."},
            {"op":"setSlideHidden","slides":["slide:258"],"hidden":true},
            {"op":"setProperties","core":{"title":"Plan","subject":"Work"}}
            """);
        string before = await FingerprintAsync(host, workspace);
        Assert.IsNotNull(await host.CreateCheckpointAsync(await EditOf(host, workspace), "Before"));
        _ = await host.ApplyAsync(
            TestHost.Ann,
            workspace,
            """
            {"op":"setSlideSize","preset":"screen4x3","scaling":"none"},
            {"op":"setThemeColors","colors":{"accent1":"#123456"}},
            {"op":"deleteSlide","slides":["slide:256","slide:257","slide:258"]},
            {"op":"setProperties","core":{"title":"Other","subject":null,"category":"New"}}
            """);
        Assert.AreNotEqual(before, await FingerprintAsync(host, workspace));

        UserEditResult restored = await host.RestoreSnapshotAsync(await EditOf(host, workspace), 1);

        Assert.IsNull(restored.ErrorCode, string.Join("; ", restored.Apply!.Errors));
        Assert.AreEqual(before, await FingerprintAsync(host, workspace));
    }

    [TestMethod]
    [DataRow(
        """{"op":"setNotes","slide":"slide:256","text":"Slowly."},{"op":"setThemeColors","master":"notesMaster","colors":{"accent1":"#112233"}}""",
        """{"op":"setThemeColors","master":"notesMaster","colors":{"accent1":"#445566"}},{"op":"deleteElement","targets":["notesMaster/shape:2"]}""",
        DisplayName = "notes master changed")]
    [DataRow("", """{"op":"setNotes","slide":"slide:256","text":"Slowly."}""", DisplayName = "notes master added")]
    [DataRow(
        """{"op":"addSection","name":"Start","firstSlide":"slide:256"},{"op":"addSection","name":"End","firstSlide":"slide:257"},{"op":"addSection","name":"Later"},"""
        + """{"op":"addSection","name":"Between","index":1},{"op":"addSection","name":"First of all","index":0}""",
        """{"op":"deleteSection","section":"section:3"},{"op":"deleteSection","section":"section:4"},{"op":"deleteSection","section":"section:5"},{"op":"renameSection","section":"section:1","name":"Other"}""",
        DisplayName = "empty sections")]
    [DataRow(
        """{"op":"setProperties","core":{"identifier":"A 1","version":"2","contentType":"plan"},"extended":{"company":"Example","manager":"Kim"}}""",
        """{"op":"setProperties","core":{"identifier":null,"version":"3","contentType":"other"},"extended":{"company":"Other","manager":null,"hyperlinkBase":"https://example.com/"}}""",
        DisplayName = "core and extended properties")]
    [DataRow(
        """{"op":"setProperties","custom":{"Text":"one","Number":7,"Large":{"type":"int64","value":5000000000},"Part":0.1,"Whole":{"type":"double","value":3}"""
        + ""","Checked":true,"Day":{"type":"dateTime","value":"2026-12-24T09:30:15Z"},"Same":"same"}}""",
        """{"op":"setProperties","custom":{"Text":"two","Number":{"type":"double","value":7},"Large":null,"Part":0.2,"Whole":3,"Checked":false,"Day":null,"New":"new"}}""",
        DisplayName = "custom properties")]
    public async Task Restore_BringsBackWhatNoSlideHolds_AndUndoTakesItAway(string first, string then)
    {
        await using var host = new AgentHost(TestHost.Options());
        string workspace = await host.CreateAsync(TestHost.Ann, "One", "Two");
        if (first.Length > 0)
        {
            _ = await host.ApplyAsync(TestHost.Ann, workspace, first);
        }

        string before = await RestAsync(host, workspace);
        Assert.IsNotNull(await host.CreateCheckpointAsync(await EditOf(host, workspace), "Before"));
        _ = await host.ApplyAsync(TestHost.Ann, workspace, then);
        string after = await RestAsync(host, workspace);
        Assert.AreNotEqual(before, after);

        UserEditResult restored = await host.RestoreSnapshotAsync(await EditOf(host, workspace), 1);

        Assert.IsNull(restored.ErrorCode, string.Join("; ", restored.Apply!.Errors));
        Assert.AreEqual(before, await RestAsync(host, workspace));

        Assert.AreEqual(1, (await host.UndoAsync(await EditOf(host, workspace))).Steps);
        Assert.AreEqual(after, await RestAsync(host, workspace));
    }

    [TestMethod]
    public async Task Restore_AfterAReload_UsesTheStore()
    {
        using var directory = new TestTempDirectory();
        string workspace;
        using (var stores = FileSystemStores.Open(directory.GetPath("root")))
        {
            await using var host = new AgentHost(TestHost.Options().With(stores));
            workspace = await host.CreateAsync(TestHost.Ann, "One", "Two");
            Assert.IsNotNull(await host.CreateCheckpointAsync(await EditOf(host, workspace), "Before"));
            _ = await host.ApplyAsync(TestHost.Ann, workspace, """{"op":"deleteSlide","slides":["slide:256"]}""");
        }

        using var again = FileSystemStores.Open(directory.GetPath("root"));
        await using var next = new AgentHost(TestHost.Options().With(again));
        CollectionAssert.AreEqual((string[])["Two"], await next.TitlesAsync(TestHost.Ann, workspace));
        Assert.AreEqual(0, (await next.UndoAsync(await EditOf(next, workspace))).Steps, "The history does not survive.");

        Assert.IsNull((await next.RestoreSnapshotAsync(await EditOf(next, workspace), 1)).ErrorCode);

        CollectionAssert.AreEqual((string[])["One", "Two"], await next.TitlesAsync(TestHost.Ann, workspace));
        Assert.AreEqual(1, (await next.UndoAsync(await EditOf(next, workspace))).Steps);
        CollectionAssert.AreEqual((string[])["Two"], await next.TitlesAsync(TestHost.Ann, workspace));
    }

    [TestMethod]
    public async Task Restore_ForAnotherVersionOrWithoutOne_ChangesNothing()
    {
        await using var host = new AgentHost(TestHost.Options());
        string workspace = await host.CreateAsync(TestHost.Ann, "One");
        UserHistoryEdit old = await EditOf(host, workspace);
        Assert.IsNotNull(await host.CreateCheckpointAsync(old, "Before"));
        await host.AddSlideAsync(TestHost.Ann, workspace, "Two");

        UserEditResult stale = await host.RestoreSnapshotAsync(old, 1);

        Assert.AreEqual("PSA3801", stale.ErrorCode);
        Assert.AreEqual(stale.VersionBefore, stale.VersionAfter);
        _ = await TestHost.FailsAsync("PSA4110", async () => await host.RestoreSnapshotAsync(old with { IfMatchVersion = null }, 1));
        foreach (int number in new[] { 0, -1, 2, int.MaxValue })
        {
            _ = await TestHost.FailsAsync("PSA4110", async () => await host.RestoreSnapshotAsync(await EditOf(host, workspace), number));
        }

        CollectionAssert.AreEqual((string[])["One", "Two"], await host.TitlesAsync(TestHost.Ann, workspace));
    }

    [TestMethod]
    [Requirement("FR-AGT-020")]
    public async Task SnapshotsOfSomebodyElse_AreNotFound()
    {
        await using var host = new AgentHost(TestHost.Options());
        string workspace = await host.CreateAsync(TestHost.Ann, "Secret");
        UserHistoryEdit edit = await EditOf(host, workspace);
        Assert.IsNotNull(await host.CreateCheckpointAsync(edit, "Before"));
        string own = await host.CreateAsync(TestHost.Bob, "Mine");

        _ = await TestHost.FailsAsync("PSA4101", async () => await host.GetSnapshotsAsync(TestHost.Bob, workspace));
        _ = await TestHost.FailsAsync("PSA4101", async () => await host.RestoreSnapshotAsync(edit with { Principal = TestHost.Bob }, 1));

        // Neither does the number of another workspace work in one's own.
        Assert.IsEmpty(await host.GetSnapshotsAsync(TestHost.Bob, own));
        long version = (await host.GetStateAsync(TestHost.Bob, own)).Workspace.Version;
        _ = await TestHost.FailsAsync("PSA4110", async () => await host.RestoreSnapshotAsync(new UserHistoryEdit(TestHost.Bob, own, version), 1));

        // An operation of a client cannot name one either.
        _ = await host.ApplyAsync(
            TestHost.Ann, workspace, TestHost.Request("""{"op":"importSlides","source":{"handle":"snapshot:1"},"slides":"all"}"""), null, ApplyStatus.Rejected);
    }

    [TestMethod]
    public async Task StoreThatFails_StopsNoRun_AndIsToldAtACheckpoint()
    {
        var store = new SwitchableWorkspaceStore { RefusesSnapshots = true };
        await using RunTest test = await RunTest.CreateAsync(new AgentTestHost(new ChatScript().Respond("Done."), options => options with { WorkspaceStore = store }));
        RunTest.AssertCompleted(await test.RunAsync());
        Assert.IsEmpty(await test.Host.GetSnapshotsAsync(TestHost.Ann, test.Workspace));
        _ = await TestHost.FailsAsync("PSA4114", async () => await test.Host.CreateCheckpointAsync(await EditOf(test), "Mark"));
    }

    private static async Task<UserHistoryEdit> EditOf(AgentHost host, string workspace)
    {
        return new UserHistoryEdit(TestHost.Ann, workspace, (await host.GetStateAsync(TestHost.Ann, workspace)).Workspace.Version);
    }

    private static Task<UserHistoryEdit> EditOf(RunTest test)
    {
        return EditOf(test.Host, test.Workspace);
    }

    private static async Task<string[]> SnapshotTitlesAsync(RunTest test, int number)
    {
        Stream? deck = await test.Host.Options.WorkspaceStore.OpenSnapshotAsync(TestHost.Ann, test.Workspace, number, CancellationToken.None);
        Assert.IsNotNull(deck);
        return await TestHost.TitlesAsync(deck);
    }

    // What no slide holds.
    private static async Task<string> RestAsync(AgentHost host, string workspace)
    {
        using WorkspaceAccess access = await host.Catalog().AcquireAsync(TestHost.Ann, workspace, exclusive: false, CancellationToken.None);
        return await access.ReadAsync(
            deck => string.Join(
                "\n",
                (string[])
                [
                    $"notes master: {deck.NotesMaster?.Theme.Colors.Accent1} {deck.NotesMaster?.Shapes.Descendants().Count()}",
                    .. deck.Sections.Select(section => $"section: {section.Name} {section.Slides.Count}"),
                    $"core: {deck.Properties.Core.Identifier} {deck.Properties.Core.Version} {deck.Properties.Core.ContentType}",
                    $"extended: {deck.Properties.Extended.Company} {deck.Properties.Extended.Manager} {deck.Properties.Extended.HyperlinkBase}",
                    .. deck.Properties.Custom.OrderBy(property => property.Name, StringComparer.Ordinal).Select(property => $"custom: {property.Name} {property.Value.Kind} {property.Value}"),
                ]),
            CancellationToken.None);
    }

    // What a person sees of a deck, without the IDs, which are other ones in a restored deck.
    private static async Task<string> FingerprintAsync(AgentHost host, string workspace)
    {
        using WorkspaceAccess access = await host.Catalog().AcquireAsync(TestHost.Ann, workspace, exclusive: false, CancellationToken.None);
        return await access.ReadAsync(
            deck => string.Join(
                "\n",
                (string[])
                [
                    $"{deck.SlideSize.Width} {deck.SlideSize.Height} {deck.Properties.Core.Title} {deck.Properties.Core.Subject} {deck.Properties.Core.Category}",
                    .. TestHost.Titles(deck),
                    .. deck.Slides.Select(slide => $"{slide.Hidden} {slide.Notes?.Text} {slide.Layout?.Master?.Theme?.Colors.Accent1}"),
                    .. deck.Sections.Select(section => $"{section.Name} {section.Slides.Count}"),
                    .. deck.CustomShows.Select(show => $"{show.Name} {string.Join(',', show.Slides.Select(slide => deck.Slides.IndexOf(slide)))}"),
                    $"{deck.Masters.Count}",
                ]),
            CancellationToken.None);
    }
}
