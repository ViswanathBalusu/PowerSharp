// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Workspaces;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-027")]
public sealed class SavePointTests
{
    private static readonly TimeSpan s_second = TimeSpan.FromSeconds(1);

    [TestMethod]
    public async Task Change_FiveSecondsAfterTheLast_IsSaved()
    {
        var clock = new TestClock();
        var store = new SwitchableWorkspaceStore();
        await using var host = new AgentHost(TestHost.Options(clock) with { WorkspaceStore = store });
        string id = (await host.Workspaces.CreateAsync(TestHost.Ann)).Id;
        await host.AddSlideAsync(TestHost.Ann, id, "One");
        await AdvanceAsync(host, clock, 4 * s_second);
        await host.AddSlideAsync(TestHost.Ann, id, "Two");
        await AdvanceAsync(host, clock, 4 * s_second);
        Assert.AreEqual(0, store.Updates, "The time starts anew with each change.");

        await AdvanceAsync(host, clock, s_second);

        WorkspaceInfo saved = await host.Workspaces.GetAsync(TestHost.Ann, id);
        Assert.IsFalse(saved.HasUnsavedChanges);
        Assert.AreEqual(clock.GetUtcNow(), saved.UpdatedAt);
        Assert.AreEqual(saved.DeckVersion, (await store.GetAsync(TestHost.Ann, id, default))!.DeckVersion);
        CollectionAssert.AreEqual((string[])["One", "Two"], await TestHost.TitlesAsync((await store.OpenDeckAsync(TestHost.Ann, id, default))!));
        int updates = store.Updates;
        await AdvanceAsync(host, clock, 60 * s_second);
        await host.Workspaces.SaveAsync(TestHost.Ann, id);
        Assert.AreEqual(updates, store.Updates, "Without a change there is nothing to save.");
    }

    [TestMethod]
    public async Task UndoAndAnotherChange_SameNumberOfChanges_IsStillSaved()
    {
        var store = new SwitchableWorkspaceStore();
        await using var host = new AgentHost(TestHost.Options() with { WorkspaceStore = store });
        string id = (await host.Workspaces.CreateAsync(TestHost.Ann)).Id;
        await host.AddSlideAsync(TestHost.Ann, id, "One");
        await host.Workspaces.SaveAsync(TestHost.Ann, id);
        using (WorkspaceAccess access = await host.Catalog().AcquireAsync(TestHost.Ann, id, exclusive: true, CancellationToken.None))
        {
            Assert.IsNotNull(await access.UndoAsync(OriginScope.User(ChangeChannel.Web), CancellationToken.None));
        }

        await host.AddSlideAsync(TestHost.Ann, id, "Other");
        Assert.IsTrue((await host.Workspaces.GetAsync(TestHost.Ann, id)).HasUnsavedChanges);
        await host.Workspaces.SaveAsync(TestHost.Ann, id);

        CollectionAssert.AreEqual((string[])["Other"], await TestHost.TitlesAsync((await store.OpenDeckAsync(TestHost.Ann, id, default))!));
    }

    [TestMethod]
    public async Task Save_StoreFails_KeepsTheDeckReportsAndTriesAgain()
    {
        var clock = new TestClock();
        var store = new SwitchableWorkspaceStore { RefusesUpdates = true };
        await using var host = new AgentHost(TestHost.Options(clock) with { WorkspaceStore = store });
        string id = (await host.Workspaces.CreateAsync(TestHost.Ann)).Id;
        await host.AddSlideAsync(TestHost.Ann, id, "One");

        AgentHostException exception = await TestHost.FailsAsync("PSA4114", async () => await host.Workspaces.SaveAsync(TestHost.Ann, id));
        Assert.DoesNotContain("/srv", exception.Message + exception.Hint);
        await AdvanceAsync(host, clock, 9 * s_second);
        Assert.AreEqual(1, store.Updates, "After a failure the time is doubled.");
        await AdvanceAsync(host, clock, s_second);
        Assert.AreEqual(2, store.Updates);

        WorkspaceInfo info = await host.Workspaces.GetAsync(TestHost.Ann, id);
        Assert.IsTrue(info is { ErrorCode: "PSA4114", HasUnsavedChanges: true, IsLoaded: true });
        CollectionAssert.AreEqual((string[])["One"], await host.TitlesAsync(TestHost.Ann, id));

        store.RefusesUpdates = false;
        await AdvanceAsync(host, clock, 20 * s_second);
        info = await host.Workspaces.GetAsync(TestHost.Ann, id);
        Assert.IsTrue(info is { ErrorCode: null, HasUnsavedChanges: false });
    }

    [TestMethod]
    public async Task DisposeAsync_UnsavedChanges_AreSaved()
    {
        AgentHostOptions options = TestHost.Options();
        var host = new AgentHost(options);
        string ann = (await host.Workspaces.CreateAsync(TestHost.Ann)).Id;
        string bob = (await host.Workspaces.CreateAsync(TestHost.Bob)).Id;
        await host.AddSlideAsync(TestHost.Ann, ann, "Of Ann");
        await host.AddSlideAsync(TestHost.Bob, bob, "Of Bob");

        await host.DisposeAsync();

        CollectionAssert.AreEqual((string[])["Of Ann"], await TestHost.TitlesAsync((await options.WorkspaceStore.OpenDeckAsync(TestHost.Ann, ann, default))!));
        CollectionAssert.AreEqual((string[])["Of Bob"], await TestHost.TitlesAsync((await options.WorkspaceStore.OpenDeckAsync(TestHost.Bob, bob, default))!));
    }

    [TestMethod]
    public async Task DisposeAsync_StoreFails_SaysSo()
    {
        var store = new SwitchableWorkspaceStore();
        var host = new AgentHost(TestHost.Options() with { WorkspaceStore = store });
        string id = (await host.Workspaces.CreateAsync(TestHost.Ann)).Id;
        await host.AddSlideAsync(TestHost.Ann, id, "One");
        store.RefusesUpdates = true;

        _ = await TestHost.FailsAsync("PSA4114", async () => await host.DisposeAsync());

        _ = await Assert.ThrowsExactlyAsync<ObjectDisposedException>(async () => await host.Workspaces.ListAsync(TestHost.Ann));
    }

    private static async Task AdvanceAsync(AgentHost host, TestClock clock, TimeSpan time)
    {
        clock.Advance(time);
        await host.Catalog().WhenIdleAsync();
    }
}
