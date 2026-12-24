// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Stores;

/// <summary>What every set of stores has to do, whatever keeps the data.</summary>
[Requirement("IR-AGT-005")]
[Requirement("FR-AGT-020")]
[Requirement("FR-AGT-025")]
public abstract class StoreContractTests
{
    private protected const string First = "w_00000000000000000000000000000001";
    private protected const string Second = "w_00000000000000000000000000000002";
    private const string Upload = "u_00000000000000000000000000000003";
    private const string Artifact = "a_00000000000000000000000000000004";

    private static readonly DateTimeOffset s_time = new(2026, 2, 3, 4, 5, 6, TimeSpan.Zero);

    private protected abstract AgentHostOptions Stores { get; }

    [TestMethod]
    public async Task Workspaces_CreateUpdateDelete_KeepWhatWasStored()
    {
        IWorkspaceStore store = Stores.WorkspaceStore;
        await store.CreateAsync(TestHost.Ann, Record(First, "One"), Write("deck 1"), default);
        await store.CreateAsync(TestHost.Ann, Record(Second, "Two"), Write("deck 2"), default);

        Assert.AreEqual(Record(First, "One"), await store.GetAsync(TestHost.Ann, First, default));
        Assert.IsTrue(await store.UpdateAsync(TestHost.Ann, Record(First, "New"), null, default));
        Assert.AreEqual("deck 1", await TextAsync(await store.OpenDeckAsync(TestHost.Ann, First, default)));
        Assert.IsTrue(await store.UpdateAsync(TestHost.Ann, Record(First, "Newer"), Write("deck 3"), default));
        Assert.AreEqual("deck 3", await TextAsync(await store.OpenDeckAsync(TestHost.Ann, First, default)));
        Assert.AreEqual("Newer", (await store.GetAsync(TestHost.Ann, First, default))!.Title);
        CollectionAssert.AreEquivalent((string[])[First, Second], (await store.ListAsync(TestHost.Ann, default)).ToArray());

        Assert.IsTrue(await store.DeleteAsync(TestHost.Ann, First, default));

        Assert.IsFalse(await store.DeleteAsync(TestHost.Ann, First, default));
        Assert.IsFalse(await store.UpdateAsync(TestHost.Ann, Record(First, "Back"), Write("back"), default), "An update never brings a deleted workspace back.");
        Assert.IsNull(await store.GetAsync(TestHost.Ann, First, default));
        Assert.IsNull(await store.OpenDeckAsync(TestHost.Ann, First, default));
        Assert.AreEqual(Second, (await store.ListAsync(TestHost.Ann, default)).Single());
    }

    [TestMethod]
    public async Task Workspaces_WriteThatFails_ChangesNothing()
    {
        IWorkspaceStore store = Stores.WorkspaceStore;
        await store.CreateAsync(TestHost.Ann, Record(First, "One"), Write("deck 1"), default);
        async ValueTask Fail(Stream stream, CancellationToken token)
        {
            await stream.WriteAsync("half"u8.ToArray(), token);
            throw new InvalidOperationException("The writer failed.");
        }

        _ = await Assert.ThrowsExactlyAsync<InvalidOperationException>(async () => await store.UpdateAsync(TestHost.Ann, Record(First, "New"), Fail, default));
        _ = await Assert.ThrowsExactlyAsync<InvalidOperationException>(async () => await store.CreateAsync(TestHost.Ann, Record(Second, "Two"), Fail, default));
        using var cancellation = new CancellationTokenSource();
        await cancellation.CancelAsync();
        _ = await Assert.ThrowsAsync<OperationCanceledException>(
            async () => await store.UpdateAsync(TestHost.Ann, Record(First, "New"), Write("deck 2"), cancellation.Token));

        Assert.AreEqual("One", (await store.GetAsync(TestHost.Ann, First, default))!.Title);
        Assert.AreEqual("deck 1", await TextAsync(await store.OpenDeckAsync(TestHost.Ann, First, default)));
        Assert.IsNull(await store.GetAsync(TestHost.Ann, Second, default));
        _ = await TestHost.FailsAsync("PSA4114", async () => await store.CreateAsync(TestHost.Ann, Record(First, "Again"), Write("again"), default));
        Assert.AreEqual("deck 1", await TextAsync(await store.OpenDeckAsync(TestHost.Ann, First, default)));
    }

    [TestMethod]
    [Requirement("FR-AGT-054")]
    public async Task Log_WriteReadDelete_StaysNextToTheDeck()
    {
        IWorkspaceStore store = Stores.WorkspaceStore;
        await store.CreateAsync(TestHost.Ann, Record(First, "One"), Write("deck"), default);
        Assert.IsNull(await store.OpenLogAsync(TestHost.Ann, First, default));
        Assert.IsTrue(await store.WriteLogAsync(TestHost.Ann, First, Write("a\n"), default));
        Assert.IsTrue(await store.WriteLogAsync(
            TestHost.Ann,
            First,
            async (target, token) =>
            {
                // The present log can be read while the next one is written.
                await using Stream present = (await store.OpenLogAsync(TestHost.Ann, First, token))!;
                await present.CopyToAsync(target, token);
                await target.WriteAsync("b\n"u8.ToArray(), token);
            },
            default));
        Assert.IsTrue(await store.UpdateAsync(TestHost.Ann, Record(First, "New"), Write("deck 2"), default));
        _ = await Assert.ThrowsExactlyAsync<InvalidOperationException>(
            async () => await store.WriteLogAsync(TestHost.Ann, First, (_, _) => throw new InvalidOperationException("The writer failed."), default));
        Assert.AreEqual("a\nb\n", await TextAsync(await store.OpenLogAsync(TestHost.Ann, First, default)));
        foreach ((Principal principal, string id) in new[] { (TestHost.Bob, First), (TestHost.Ann, Second), (TestHost.Ann, "../" + First) })
        {
            Assert.IsNull(await store.OpenLogAsync(principal, id, default));
            Assert.IsFalse(await store.WriteLogAsync(principal, id, Write("mine"), default));
        }

        Assert.IsTrue(await store.DeleteAsync(TestHost.Ann, First, default));
        Assert.IsNull(await store.OpenLogAsync(TestHost.Ann, First, default));
        Assert.IsFalse(await store.WriteLogAsync(TestHost.Ann, First, Write("back"), default));
    }

    [TestMethod]
    [Requirement("FR-AGT-030")]
    public async Task Snapshots_WriteListOpenDelete_KeepWhatWasStored()
    {
        IWorkspaceStore store = Stores.WorkspaceStore;
        await store.CreateAsync(TestHost.Ann, Record(First, "One"), Write("deck"), default);
        Assert.IsEmpty(await store.ListSnapshotsAsync(TestHost.Ann, First, default));
        WorkspaceSnapshot run = new(2, s_time, SnapshotReason.Run, 4) { RunId = "r_00000000000000000000000000000005" };
        WorkspaceSnapshot mark = new(10, s_time.AddHours(1), SnapshotReason.Checkpoint, 5) { Name = "Vor dem \u201eGro\u00dfen\u201c" };

        // The numbers order the list, not the text of the names of files.
        Assert.IsTrue(await store.WriteSnapshotAsync(TestHost.Ann, First, mark, Write("ten"), default));
        Assert.IsTrue(await store.WriteSnapshotAsync(TestHost.Ann, First, run, Write("two"), default));

        CollectionAssert.AreEqual((WorkspaceSnapshot[])[run, mark], (await store.ListSnapshotsAsync(TestHost.Ann, First, default)).ToArray());
        Assert.AreEqual("ten", await TextAsync(await store.OpenSnapshotAsync(TestHost.Ann, First, 10, default)));
        Assert.AreEqual("deck", await TextAsync(await store.OpenDeckAsync(TestHost.Ann, First, default)));
        foreach (int number in new[] { 1, 0, -2 })
        {
            Assert.IsNull(await store.OpenSnapshotAsync(TestHost.Ann, First, number, default));
            Assert.IsFalse(await store.DeleteSnapshotAsync(TestHost.Ann, First, number, default));
        }

        // Nobody else has them, and a workspace that is not there gets none.
        Assert.IsEmpty(await store.ListSnapshotsAsync(TestHost.Bob, First, default));
        Assert.IsNull(await store.OpenSnapshotAsync(TestHost.Bob, First, 10, default));
        Assert.IsFalse(await store.DeleteSnapshotAsync(TestHost.Bob, First, 10, default));
        Assert.IsFalse(await store.WriteSnapshotAsync(TestHost.Bob, First, mark, Write("x"), default));
        Assert.IsFalse(await store.WriteSnapshotAsync(TestHost.Ann, Second, mark, Write("x"), default));

        Assert.IsTrue(await store.DeleteSnapshotAsync(TestHost.Ann, First, 2, default));
        Assert.IsNull(await store.OpenSnapshotAsync(TestHost.Ann, First, 2, default));
        Assert.AreEqual(mark, (await store.ListSnapshotsAsync(TestHost.Ann, First, default)).Single());
        Assert.IsTrue(await store.DeleteAsync(TestHost.Ann, First, default));
        Assert.IsEmpty(await store.ListSnapshotsAsync(TestHost.Ann, First, default));
        Assert.IsNull(await store.OpenSnapshotAsync(TestHost.Ann, First, 10, default));
    }

    [TestMethod]
    public async Task Threads_SaveAndRead_KeepEveryKindOfMessage()
    {
        await Stores.WorkspaceStore.CreateAsync(TestHost.Ann, Record(First, "One"), Write("deck"), default);
        IThreadStore store = Stores.ThreadStore;
        AgentThread thread = Thread(First, "thread");
        var messages = (List<ThreadMessage>)thread.Messages;
        await store.SaveAsync(TestHost.Ann, thread with { Messages = [] }, default);
        await store.SaveAsync(TestHost.Ann, thread, default);
        ThreadMessage[] expected = [.. messages];
        messages.Clear();

        AgentThread read = (await store.GetAsync(TestHost.Ann, First, "thread", default))!;

        Assert.AreEqual(thread.Info, read.Info);
        Assert.HasCount(expected.Length, read.Messages);
        for (int i = 0; i < expected.Length; i++)
        {
            // A record compares a list by its identity.
            Assert.AreEqual(Plain(expected[i]), Plain(read.Messages[i]));
        }

        CollectionAssert.AreEqual((string[])["u_1", "u_2"], ((UserMessage)read.Messages[0]).Uploads.ToArray());
        CollectionAssert.AreEqual((ThreadToolCall[])[new("call", "apply_operations", """{"ops":[]}""")], ((AssistantMessage)read.Messages[1]).ToolCalls.ToArray());
        Assert.IsTrue(read.Messages[2].IsDetached);
        Assert.AreEqual(thread.Info, (await store.ListAsync(TestHost.Ann, First, default)).Single());
        Assert.AreEqual(First, await store.FindWorkspaceAsync(TestHost.Ann, "thread", default));
        Assert.IsNull(await store.GetAsync(TestHost.Ann, First, "Thread", default));
        await store.SaveAsync(TestHost.Ann, Thread(First, "other"), default);
        Assert.IsFalse(await store.DeleteAsync(TestHost.Bob, First, "other", default));
        Assert.IsTrue(await store.DeleteAsync(TestHost.Ann, First, "other", default));
        Assert.IsFalse(await store.DeleteAsync(TestHost.Ann, First, "other", default));
        Assert.IsNull(await store.GetAsync(TestHost.Ann, First, "other", default));
        Assert.IsNotNull(await store.GetAsync(TestHost.Ann, First, "thread", default));
        await store.DeleteWorkspaceAsync(TestHost.Ann, First, default);
        await store.DeleteWorkspaceAsync(TestHost.Ann, First, default);
        Assert.IsEmpty(await store.ListAsync(TestHost.Ann, First, default));
        Assert.IsNull(await store.FindWorkspaceAsync(TestHost.Ann, "thread", default));
    }

    [TestMethod]
    public async Task Artifacts_CreateListDelete_CountAndHashTheContent()
    {
        await Stores.WorkspaceStore.CreateAsync(TestHost.Ann, Record(First, "One"), Write("deck"), default);
        IArtifactStore store = Stores.ArtifactStore;

        StoredFile upload = await store.CreateAsync(TestHost.Ann, First, File(Upload, StoredFileKind.Upload), Write("abc"), default);
        StoredFile artifact = await store.CreateAsync(TestHost.Ann, First, File(Artifact, StoredFileKind.Artifact), Write(string.Empty), default);

        Assert.AreEqual(3, upload.Size);
        Assert.AreEqual("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", upload.Sha256);
        Assert.AreEqual(0, artifact.Size);
        Assert.AreEqual(upload, (await store.ListAsync(TestHost.Ann, First, StoredFileKind.Upload, default)).Single());
        Assert.AreEqual(artifact, (await store.ListAsync(TestHost.Ann, First, StoredFileKind.Artifact, default)).Single());
        Assert.AreEqual(upload, await store.GetAsync(TestHost.Ann, First, Upload, default));
        Assert.AreEqual("abc", await TextAsync(await store.OpenAsync(TestHost.Ann, First, Upload, default)));
        Assert.IsTrue(await store.DeleteAsync(TestHost.Ann, First, Upload, default));
        Assert.IsFalse(await store.DeleteAsync(TestHost.Ann, First, Upload, default));
        Assert.IsNull(await store.OpenAsync(TestHost.Ann, First, Upload, default));
        await store.DeleteWorkspaceAsync(TestHost.Ann, First, default);
        Assert.IsNull(await store.GetAsync(TestHost.Ann, First, Artifact, default));
    }

    [TestMethod]
    [Requirement("FR-AGT-167")]
    public async Task Artifacts_DeleteBefore_TakesOldArtifactsOfEverybodyAndNoUpload()
    {
        AgentHostOptions stores = Stores;
        IArtifactStore store = stores.ArtifactStore;
        const string Young = "a_00000000000000000000000000000005";
        foreach (Principal principal in new[] { TestHost.Ann, TestHost.Bob })
        {
            await stores.WorkspaceStore.CreateAsync(principal, Record(First, "One"), Write("deck"), default);
            _ = await store.CreateAsync(principal, First, File(Upload, StoredFileKind.Upload), Write("abc"), default);
            _ = await store.CreateAsync(principal, First, File(Artifact, StoredFileKind.Artifact), Write("old"), default);
            _ = await store.CreateAsync(principal, First, File(Young, StoredFileKind.Artifact) with { CreatedAt = s_time.AddTicks(1) }, Write("young"), default);
        }

        await store.DeleteArtifactsBeforeAsync(s_time, default);
        Assert.IsNotNull(await store.GetAsync(TestHost.Ann, First, Artifact, default), "Before the time, and not at it.");
        await store.DeleteArtifactsBeforeAsync(s_time.AddTicks(1), default);

        foreach (Principal principal in new[] { TestHost.Ann, TestHost.Bob })
        {
            Assert.AreEqual(Young, (await store.ListAsync(principal, First, StoredFileKind.Artifact, default)).Single().Id);
            Assert.HasCount(1, await store.ListAsync(principal, First, StoredFileKind.Upload, default));
        }
    }

    [TestMethod]
    public async Task EveryStore_OtherPrincipalOrWorkspace_FindsNothing()
    {
        AgentHostOptions stores = Stores;
        await stores.WorkspaceStore.CreateAsync(TestHost.Ann, Record(First, "One"), Write("deck"), default);
        await stores.WorkspaceStore.CreateAsync(TestHost.Ann, Record(Second, "Two"), Write("deck"), default);
        await stores.ThreadStore.SaveAsync(TestHost.Ann, Thread(First, "thread"), default);
        _ = await stores.ArtifactStore.CreateAsync(TestHost.Ann, First, File(Upload, StoredFileKind.Upload), Write("abc"), default);

        foreach ((Principal principal, string workspace) in new[] { (TestHost.Bob, First), (new Principal(TestHost.Ann.Id.ToUpperInvariant()), First), (TestHost.Ann, Second) })
        {
            if (principal != TestHost.Ann)
            {
                Assert.IsEmpty(await stores.WorkspaceStore.ListAsync(principal, default));
                Assert.IsNull(await stores.WorkspaceStore.GetAsync(principal, workspace, default));
                Assert.IsNull(await stores.WorkspaceStore.OpenDeckAsync(principal, workspace, default));
                Assert.IsFalse(await stores.WorkspaceStore.UpdateAsync(principal, Record(workspace, "Mine"), Write("mine"), default));
                Assert.IsFalse(await stores.WorkspaceStore.DeleteAsync(principal, workspace, default));
                Assert.IsNull(await stores.ThreadStore.FindWorkspaceAsync(principal, "thread", default));
            }

            Assert.IsEmpty(await stores.ThreadStore.ListAsync(principal, workspace, default));
            Assert.IsNull(await stores.ThreadStore.GetAsync(principal, workspace, "thread", default));
            await stores.ThreadStore.DeleteWorkspaceAsync(principal, workspace, default);
            Assert.IsEmpty(await stores.ArtifactStore.ListAsync(principal, workspace, StoredFileKind.Upload, default));
            Assert.IsNull(await stores.ArtifactStore.GetAsync(principal, workspace, Upload, default));
            Assert.IsNull(await stores.ArtifactStore.OpenAsync(principal, workspace, Upload, default));
            Assert.IsFalse(await stores.ArtifactStore.DeleteAsync(principal, workspace, Upload, default));
            await stores.ArtifactStore.DeleteWorkspaceAsync(principal, workspace, default);
        }

        Assert.AreEqual("One", (await stores.WorkspaceStore.GetAsync(TestHost.Ann, First, default))!.Title);
        Assert.HasCount(1, await stores.ThreadStore.ListAsync(TestHost.Ann, First, default));
        Assert.HasCount(1, await stores.ArtifactStore.ListAsync(TestHost.Ann, First, StoredFileKind.Upload, default));
    }

    [TestMethod]
    public async Task EveryStore_TextThatIsNoId_IsNotFound()
    {
        AgentHostOptions stores = Stores;
        await stores.WorkspaceStore.CreateAsync(TestHost.Ann, Record(First, "One"), Write("deck"), default);
        foreach (string id in (string[])["", ".", "..", "../" + First, First + "/", First.ToUpperInvariant(), "/etc", "a\0b"])
        {
            Assert.IsNull(await stores.WorkspaceStore.GetAsync(TestHost.Ann, id, default));
            Assert.IsNull(await stores.WorkspaceStore.OpenDeckAsync(TestHost.Ann, id, default));
            Assert.IsFalse(await stores.WorkspaceStore.DeleteAsync(TestHost.Ann, id, default));
            Assert.IsEmpty(await stores.ThreadStore.ListAsync(TestHost.Ann, id, default));
            Assert.IsNull(await stores.ThreadStore.GetAsync(TestHost.Ann, First, id, default));
            Assert.IsNull(await stores.ThreadStore.FindWorkspaceAsync(TestHost.Ann, id, default));
            Assert.IsNull(await stores.ArtifactStore.OpenAsync(TestHost.Ann, First, id, default));
            Assert.IsNull(await stores.ArtifactStore.OpenAsync(TestHost.Ann, id, Upload, default));
            Assert.IsFalse(await stores.ArtifactStore.DeleteAsync(TestHost.Ann, First, id, default));
        }

        Assert.IsNotNull(await stores.WorkspaceStore.GetAsync(TestHost.Ann, First, default));
    }

    private protected static WorkspaceRecord Record(string id, string title)
    {
        return new WorkspaceRecord(id, title, s_time, s_time.AddDays(1), 7);
    }

    private protected static Func<Stream, CancellationToken, ValueTask> Write(string text)
    {
        return (stream, token) => stream.WriteAsync(System.Text.Encoding.UTF8.GetBytes(text), token);
    }

    private protected static async Task<string> TextAsync(Stream? stream)
    {
        Assert.IsNotNull(stream);
        using var reader = new StreamReader(stream);
        return await reader.ReadToEndAsync();
    }

    private protected static StoredFile File(string id, StoredFileKind kind)
    {
        return new StoredFile(id, kind, "../name.png", "image/png", s_time, DeckVersion: kind == StoredFileKind.Artifact ? 3 : null);
    }

    private protected static AgentThread Thread(string workspace, string id)
    {
        var messages = new List<ThreadMessage>
        {
            new UserMessage("m_1", s_time, "r_1", "Text", ["u_1", "u_2"]),
            new AssistantMessage("m_2", s_time, "r_1", "\u00e4", [new ThreadToolCall("call", "apply_operations", """{"ops":[]}""")]),
            new ToolResultMessage("m_3", s_time, "r_1", "call", "{}", IsError: true) { IsDetached = true },
            new InteractionMessage("m_4", s_time, null, "i_1", InteractionKind.Choice, "Which?", InteractionStatus.Cancelled),
        };
        return new AgentThread(new ThreadInfo(id, workspace, s_time, s_time, messages.Count), messages);
    }

    private static ThreadMessage Plain(ThreadMessage message)
    {
        return message switch
        {
            UserMessage user => user with { Uploads = [] },
            AssistantMessage assistant => assistant with { ToolCalls = [] },
            _ => message,
        };
    }
}

[TestClass]
[TestCategory(TestCategories.Unit)]
public sealed class InMemoryStoreTests : StoreContractTests
{
    private protected override AgentHostOptions Stores { get; } = TestHost.Options();
}
