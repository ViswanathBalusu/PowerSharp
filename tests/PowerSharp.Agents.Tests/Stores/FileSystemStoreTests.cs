// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Agents.Stores.FileSystem;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Stores;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-026")]
[Requirement("SR-AGT-042")]
public sealed class FileSystemStoreTests : StoreContractTests, IDisposable
{
    private readonly TestTempDirectory _directory = new();
    private FileSystemStores _stores;

    public FileSystemStoreTests()
    {
        _stores = FileSystemStores.Open(_directory.GetPath("root"));
    }

    private protected override AgentHostOptions Stores => TestHost.Options().With(_stores);

    public void Dispose()
    {
        _stores.Dispose();
        _directory.Dispose();
    }

    [TestMethod]
    [Requirement("FR-AGT-025")]
    public async Task Host_StartedAgain_HasEverything()
    {
        WorkspaceInfo created;
        await using (var before = new AgentHost(Stores))
        {
            created = await before.Workspaces.CreateFromStreamAsync(TestHost.Ann, new MemoryStream(TestHost.Deck(DocumentFormat.Potx, "One")), "Plan");
            _ = await before.Threads.CreateAsync(TestHost.Ann, created.Id, "thread");
            _ = await before.ThreadsOf().AppendAsync(
                TestHost.Ann, created.Id, "thread", (id, now) => [new UserMessage(id(), now, null, "Hello", [])], CancellationToken.None);
            await before.AddSlideAsync(TestHost.Ann, created.Id, "Two");
        }

        Reopen();
        await using var host = new AgentHost(Stores);

        WorkspaceInfo found = (await host.Workspaces.ListAsync(TestHost.Ann)).Single();
        Assert.AreEqual("Plan", found.Title);
        Assert.AreEqual(created.CreatedAt, found.CreatedAt);
        CollectionAssert.AreEqual((string[])["One", "Two"], await host.TitlesAsync(TestHost.Ann, found.Id));
        Assert.AreEqual("Hello", ((UserMessage)(await host.Threads.GetAsync(TestHost.Ann, found.Id, "thread")).Messages.Single()).Text);
        _ = await TestHost.FailsAsync("PSA4110", async () => await host.Threads.CreateAsync(TestHost.Ann, found.Id, "thread"));
        Assert.IsEmpty(await host.Workspaces.ListAsync(TestHost.Bob));
    }

    [TestMethod]
    [DataRow("workspace.json")]
    [DataRow("thread")]
    [DataRow("principal.json")]
    [DataRow("meta.json")]
    public async Task Read_FileOfANewerVersion_FailsAndLeavesItAsItIs(string kind)
    {
        AgentHostOptions stores = Stores;
        const string UploadId = "u_00000000000000000000000000000009";
        await stores.WorkspaceStore.CreateAsync(TestHost.Ann, Record(First, "One"), Write("deck"), default);
        await stores.ThreadStore.SaveAsync(TestHost.Ann, Thread(First, "thread"), default);
        _ = await stores.ArtifactStore.CreateAsync(TestHost.Ann, First, File(UploadId, StoredFileKind.Upload), Write("abc"), default);
        string path = Directory.EnumerateFiles(_directory.Path, "*.json", SearchOption.AllDirectories)
            .Single(file => kind == "thread" ? Path.GetFileName(Path.GetDirectoryName(file)) == "threads" : Path.GetFileName(file) == kind);

        // A later version may have changed everything but the member that says so.
        const string Newer = """{"schemaVersion":2,"else":{"title":"x"}}""";
        await System.IO.File.WriteAllTextAsync(path, Newer);
        Func<Task>[] calls = kind switch
        {
            "workspace.json" =>
            [
                async () => await stores.WorkspaceStore.GetAsync(TestHost.Ann, First, default),
                async () => await stores.WorkspaceStore.UpdateAsync(TestHost.Ann, Record(First, "New"), Write("new"), default),
            ],
            "thread" =>
            [
                async () => await stores.ThreadStore.GetAsync(TestHost.Ann, First, "thread", default),
                async () => await stores.ThreadStore.ListAsync(TestHost.Ann, First, default),
                async () => await stores.ThreadStore.SaveAsync(TestHost.Ann, Thread(First, "thread"), default),
            ],
            "principal.json" => [async () => await stores.WorkspaceStore.CreateAsync(TestHost.Ann, Record(Second, "Two"), Write("deck"), default)],
            _ => [async () => await stores.ArtifactStore.GetAsync(TestHost.Ann, First, UploadId, default)],
        };

        foreach (Func<Task> call in calls)
        {
            StringAssert.Contains((await TestHost.FailsAsync("PSA4114", call)).Message, "newer version");
        }

        Reopen();
        Assert.AreEqual(Newer, await System.IO.File.ReadAllTextAsync(path));
        Assert.AreEqual("deck", await TextAsync(await Stores.WorkspaceStore.OpenDeckAsync(TestHost.Ann, First, default)), "The deck can still be downloaded.");
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("{")]
    [DataRow("null")]
    [DataRow("[]")]
    [DataRow("{}")]
    [DataRow("""{"schemaVersion":0}""")]
    [DataRow("""{"schemaVersion":1}""")]
    [DataRow("""{"schemaVersion":1,"workspace":{"id":"w_00000000000000000000000000000002","title":"x","createdAt":"2026-01-01T00:00:00Z","updatedAt":"2026-01-01T00:00:00Z","deckVersion":1}}""")]
    public async Task Host_DamagedRecord_IsListedDownloadableAndCanBeDeleted(string content)
    {
        await Stores.WorkspaceStore.CreateAsync(TestHost.Ann, Record(First, "Private title"), Write("deck"), default);
        string path = Directory.EnumerateFiles(_directory.Path, "workspace.json", SearchOption.AllDirectories).Single();
        await System.IO.File.WriteAllTextAsync(path, content);
        await using var host = new AgentHost(Stores);

        Assert.IsTrue((await host.Workspaces.ListAsync(TestHost.Ann)).Single() is { Id: First, Title: "", ErrorCode: "PSA4114" });
        AgentHostException exception = await TestHost.FailsAsync("PSA4114", async () => await host.TitlesAsync(TestHost.Ann, First));
        Assert.DoesNotContain(_directory.Path, exception.Message + exception.Hint);
        Assert.AreEqual("deck", await TextAsync(await host.Workspaces.DownloadAsync(TestHost.Ann, First)));
        Assert.AreEqual(content, await System.IO.File.ReadAllTextAsync(path), "The host repairs nothing.");
        await host.Workspaces.DeleteAsync(TestHost.Ann, First);
        Assert.IsEmpty(await host.Workspaces.ListAsync(TestHost.Ann));
        Assert.IsFalse(System.IO.File.Exists(path));
    }

    [TestMethod]
    public async Task Open_LeftoversOfAWrite_AreDeletedAndNothingElse()
    {
        await Stores.WorkspaceStore.CreateAsync(TestHost.Ann, Record(First, "One"), Write("deck"), default);
        string workspace = Path.GetDirectoryName(Directory.EnumerateFiles(_directory.Path, "workspace.json", SearchOption.AllDirectories).Single())!;
        string other = Path.Combine(workspace, "note.txt");
        string incomplete = Path.Combine(Path.GetDirectoryName(workspace)!, Second);
        string[] leftovers = [workspace + ".1.new", workspace + ".2.deleted", Path.Combine(workspace, "uploads", "u.3.new")];
        await System.IO.File.WriteAllTextAsync(other, "x");
        _ = Directory.CreateDirectory(incomplete);
        foreach (string leftover in leftovers)
        {
            _ = Directory.CreateDirectory(leftover);
            await System.IO.File.WriteAllTextAsync(Path.Combine(leftover, "content"), "x");
        }

        await System.IO.File.WriteAllTextAsync(Path.Combine(workspace, "deck.pptx.4.tmp"), "x");

        Reopen();

        Assert.IsFalse(leftovers.Any(Directory.Exists));
        Assert.IsFalse(System.IO.File.Exists(Path.Combine(workspace, "deck.pptx.4.tmp")));
        Assert.IsTrue(System.IO.File.Exists(other));
        Assert.IsTrue(Directory.Exists(incomplete));
        Assert.AreEqual("deck", await TextAsync(await Stores.WorkspaceStore.OpenDeckAsync(TestHost.Ann, First, default)));
    }

    [TestMethod]
    [Requirement("FR-AGT-020")]
    public async Task Create_PrincipalFileOfSomebodyElse_IsRefused()
    {
        await Stores.WorkspaceStore.CreateAsync(TestHost.Ann, Record(First, "One"), Write("deck"), default);
        string path = Directory.EnumerateFiles(_directory.Path, "principal.json", SearchOption.AllDirectories).Single();
        string content = (await System.IO.File.ReadAllTextAsync(path)).Replace(TestHost.Ann.Id, TestHost.Bob.Id, StringComparison.Ordinal);
        await System.IO.File.WriteAllTextAsync(path, content);

        _ = await TestHost.FailsAsync("PSA4114", async () => await Stores.WorkspaceStore.CreateAsync(TestHost.Ann, Record(Second, "Two"), Write("deck"), default));

        Assert.AreEqual(content, await System.IO.File.ReadAllTextAsync(path));
    }

    [TestMethod]
    public async Task Create_PrincipalWithoutAName_CanHaveMoreThanOne()
    {
        var nameless = new Principal("nameless");
        await Stores.WorkspaceStore.CreateAsync(nameless, Record(First, "One"), Write("deck"), default);
        await Stores.WorkspaceStore.CreateAsync(nameless, Record(Second, "Two"), Write("deck"), default);
        await Stores.WorkspaceStore.CreateAsync(nameless with { DisplayName = "Named" }, Record("w_00000000000000000000000000000003", "Three"), Write("deck"), default);

        Assert.HasCount(3, await Stores.WorkspaceStore.ListAsync(nameless, default));
        StringAssert.Contains(
            await System.IO.File.ReadAllTextAsync(Directory.EnumerateFiles(_directory.Path, "principal.json", SearchOption.AllDirectories).Single()), "Named");
    }

    [TestMethod]
    public async Task OpenDeck_ReplacedWhileItIsRead_StaysTheSame()
    {
        await Stores.WorkspaceStore.CreateAsync(TestHost.Ann, Record(First, "One"), Write("before"), default);
        Stream? reader = await Stores.WorkspaceStore.OpenDeckAsync(TestHost.Ann, First, default);

        _ = await Stores.WorkspaceStore.UpdateAsync(TestHost.Ann, Record(First, "One"), Write("after"), default);

        Assert.AreEqual("before", await TextAsync(reader));
        Assert.AreEqual("after", await TextAsync(await Stores.WorkspaceStore.OpenDeckAsync(TestHost.Ann, First, default)));
    }

    private void Reopen()
    {
        _stores.Dispose();
        _stores = FileSystemStores.Open(_directory.GetPath("root"), StoreFiles.Instance);
    }
}
