// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Workspaces;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-032")]
public sealed class WorkspaceDownloadTests
{
    [TestMethod]
    public async Task DownloadAsync_UnsavedChanges_GivesThePresentDeck()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = (await host.Workspaces.CreateAsync(TestHost.Ann)).Id;
        await host.AddSlideAsync(TestHost.Ann, id, "One");

        Stream first = await host.Workspaces.DownloadAsync(TestHost.Ann, id);
        await host.AddSlideAsync(TestHost.Ann, id, "Two");
        Stream second = await host.Workspaces.DownloadAsync(TestHost.Ann, id);

        CollectionAssert.AreEqual((string[])["One"], await TestHost.TitlesAsync(first), "A download does not change under its reader.");
        CollectionAssert.AreEqual(await host.TitlesAsync(TestHost.Ann, id), await TestHost.TitlesAsync(second));
    }

    [TestMethod]
    [Requirement("FR-AGT-027")]
    public async Task DownloadAsync_StoreRefuses_StillGivesTheDeck()
    {
        var store = new SwitchableWorkspaceStore();
        await using var host = new AgentHost(TestHost.Options() with { WorkspaceStore = store });
        string id = (await host.Workspaces.CreateAsync(TestHost.Ann)).Id;
        await host.AddSlideAsync(TestHost.Ann, id, "One");
        store.RefusesUpdates = true;

        CollectionAssert.AreEqual((string[])["One"], await TestHost.TitlesAsync(await host.Workspaces.DownloadAsync(TestHost.Ann, id)));

        Assert.AreEqual("PSA4114", (await host.Workspaces.GetAsync(TestHost.Ann, id)).ErrorCode);
        store.RefusesUpdates = false;
    }

    [TestMethod]
    public async Task DownloadAsync_NotInMemory_DoesNotLoadIt()
    {
        AgentHostOptions options = TestHost.Options();
        string id;
        await using (var before = new AgentHost(options))
        {
            id = (await before.Workspaces.CreateAsync(TestHost.Ann)).Id;
            await before.AddSlideAsync(TestHost.Ann, id, "One");
        }

        await using var host = new AgentHost(options);

        CollectionAssert.AreEqual((string[])["One"], await TestHost.TitlesAsync(await host.Workspaces.DownloadAsync(TestHost.Ann, id)));
        Assert.IsFalse((await host.Workspaces.GetAsync(TestHost.Ann, id)).IsLoaded);
        Assert.AreEqual(0, host.Catalog().OwnerCount);
    }
}
