// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Workspaces;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-028")]
public sealed class UnloadReloadTests
{
    [TestMethod]
    public async Task Idle_ThirtyMinutes_UnloadsAndLoadsAgainWithoutHistory()
    {
        var clock = new TestClock();
        await using var host = new AgentHost(TestHost.Options(clock));
        string id = (await host.Workspaces.CreateAsync(TestHost.Ann)).Id;
        await host.AddSlideAsync(TestHost.Ann, id, "One");
        await AdvanceAsync(host, clock, minutes: 29);
        Assert.IsTrue((await host.Workspaces.GetAsync(TestHost.Ann, id)) is { IsLoaded: true, CanUndo: true });

        await AdvanceAsync(host, clock, minutes: 2);

        Assert.IsTrue((await host.Workspaces.GetAsync(TestHost.Ann, id)) is { IsLoaded: false, CanUndo: false, CanRedo: false, HasUnsavedChanges: false });
        Assert.AreEqual(0, host.Catalog().OwnerCount, "The session of a principal goes with its last workspace.");
        CollectionAssert.AreEqual((string[])["One"], await host.TitlesAsync(TestHost.Ann, id));
        Assert.IsTrue((await host.Workspaces.GetAsync(TestHost.Ann, id)) is { IsLoaded: true, CanUndo: false, CanRedo: false });
    }

    [TestMethod]
    public async Task Idle_InUseOrNotSaved_StaysInMemory()
    {
        var clock = new TestClock();
        var store = new SwitchableWorkspaceStore();
        await using var host = new AgentHost(TestHost.Options(clock) with { WorkspaceStore = store });
        string used = (await host.Workspaces.CreateAsync(TestHost.Ann)).Id;
        string unsaved = (await host.Workspaces.CreateAsync(TestHost.Ann)).Id;
        await host.AddSlideAsync(TestHost.Ann, unsaved, "One");
        store.RefusesUpdates = true;

        using (await host.Catalog().AcquireAsync(TestHost.Ann, used, exclusive: false, CancellationToken.None))
        {
            await AdvanceAsync(host, clock, minutes: 40);
        }

        Assert.IsTrue((await host.Workspaces.GetAsync(TestHost.Ann, used)).IsLoaded);
        CollectionAssert.AreEqual((string[])["One"], await host.TitlesAsync(TestHost.Ann, unsaved));
        store.RefusesUpdates = false;
    }

    [TestMethod]
    public async Task Load_DeckThatIsNone_IsReportedKeptAndDownloadable()
    {
        byte[] damaged = [1, 2, 3, 4];
        var store = new SwitchableWorkspaceStore();
        AgentHostOptions options = TestHost.Options() with { WorkspaceStore = store };
        string id;
        await using (var before = new AgentHost(options))
        {
            id = (await before.Workspaces.CreateAsync(TestHost.Ann, "Plan")).Id;
        }

        store.Deck = damaged;
        await using var host = new AgentHost(options);

        AgentHostException exception = await TestHost.FailsAsync("PSA4114", async () => await host.TitlesAsync(TestHost.Ann, id));
        _ = await TestHost.FailsAsync("PSA4114", async () => await host.TitlesAsync(TestHost.Ann, id));

        StringAssert.Contains(exception.Message, "can be downloaded");
        Assert.AreEqual(1, store.DeckReads, "The file is not read again for each call.");
        Assert.AreEqual("PSA4114", (await host.Workspaces.GetAsync(TestHost.Ann, id)).ErrorCode);
        using var copy = new MemoryStream();
        await using (Stream stored = await host.Workspaces.DownloadAsync(TestHost.Ann, id))
        {
            await stored.CopyToAsync(copy);
        }

        CollectionAssert.AreEqual(damaged, copy.ToArray());
        Assert.AreEqual("New", (await host.Workspaces.RenameAsync(TestHost.Ann, id, "New")).Title);
        await host.Workspaces.DeleteAsync(TestHost.Ann, id);
        Assert.IsEmpty(await host.Workspaces.ListAsync(TestHost.Ann));
    }

    private static async Task AdvanceAsync(AgentHost host, TestClock clock, int minutes)
    {
        for (int i = 0; i < minutes; i++)
        {
            clock.Advance(TimeSpan.FromMinutes(1));
            await host.Catalog().WhenIdleAsync();
        }
    }
}
