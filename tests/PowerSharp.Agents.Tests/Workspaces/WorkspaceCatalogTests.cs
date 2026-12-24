// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Workspaces;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-020")]
[Requirement("FR-AGT-021")]
[Requirement("SR-AGT-041")]
public sealed class WorkspaceCatalogTests
{
    private const string Missing = "w_ffffffffffffffffffffffffffffffff";

    [TestMethod]
    public async Task CreateAsync_Empty_HasATitleATimeAndADeck()
    {
        var clock = new TestClock();
        await using var host = new AgentHost(TestHost.Options(clock));

        WorkspaceInfo untitled = await host.Workspaces.CreateAsync(TestHost.Ann);
        clock.Advance(TimeSpan.FromSeconds(1));
        WorkspaceInfo plan = await host.Workspaces.CreateAsync(TestHost.Ann, "  Plan \ud83d\ude80 ");

        Assert.AreEqual("w_00000000000000000000000000000001", untitled.Id);
        Assert.AreEqual("Untitled", untitled.Title);
        Assert.AreEqual("Plan \ud83d\ude80", plan.Title);
        Assert.AreEqual(clock.GetUtcNow(), plan.CreatedAt);
        Assert.IsTrue(plan is { IsLoaded: true, HasUnsavedChanges: false, CanUndo: false, CanRedo: false, ErrorCode: null });
        Assert.IsEmpty(await host.TitlesAsync(TestHost.Ann, plan.Id));
        CollectionAssert.AreEqual((WorkspaceInfo[])[untitled, plan], (await host.Workspaces.ListAsync(TestHost.Ann)).ToArray());
        await host.AddSlideAsync(TestHost.Ann, plan.Id, "One");
        WorkspaceInfo changed = await host.Workspaces.GetAsync(TestHost.Ann, plan.Id);
        Assert.IsTrue(changed is { HasUnsavedChanges: true, CanUndo: true });
        Assert.IsGreaterThan(plan.DeckVersion, changed.DeckVersion);
    }

    [TestMethod]
    [Requirement("FR-AGT-358")]
    public async Task CreateAsync_AtTheLimit_IsRefusedAlsoAtTheSameTime()
    {
        AgentHostOptions options = TestHost.Options();
        await using var host = new AgentHost(options with { Limits = options.Limits with { MaxWorkspacesPerPrincipal = 3 } });

        async Task<string?> CreateAsync()
        {
            try
            {
                return (await host.Workspaces.CreateAsync(TestHost.Ann)).Id;
            }
            catch (AgentHostException exception) when (exception is { IsTooLarge: true } && exception.Code.ToString() == "PSA4110")
            {
                return null;
            }
        }

        string?[] made = await Task.WhenAll(Enumerable.Range(0, 12).Select(_ => Task.Run(CreateAsync)));
        Assert.IsLessThanOrEqualTo(3, made.Count(id => id is not null));
        while (await CreateAsync() is not null)
        {
        }

        IReadOnlyList<WorkspaceInfo> present = await host.Workspaces.ListAsync(TestHost.Ann);
        Assert.HasCount(3, present);
        _ = await host.Workspaces.CreateAsync(TestHost.Bob);
        await host.Workspaces.DeleteAsync(TestHost.Ann, present[0].Id);
        Assert.IsNotNull(await CreateAsync());
        Assert.IsNull(await CreateAsync());
    }

    [TestMethod]
    [DataRow(DocumentFormat.Pptx, false)]
    [DataRow(DocumentFormat.Potx, true)]
    [DataRow(DocumentFormat.PptxFlatXml, true)]
    public async Task CreateFromStreamAsync_AnyFormat_StoresPptxAndKeepsAnotherOriginal(DocumentFormat format, bool isKept)
    {
        AgentHostOptions options = TestHost.Options();
        await using var host = new AgentHost(options);
        byte[] deck = TestHost.Deck(format, "One", "Two");

        WorkspaceInfo info = await host.Workspaces.CreateFromStreamAsync(
            TestHost.Ann, TestStreams.NonSeekable(new MemoryStream(deck)), fileName: "C:\\decks\\../Year\n Plan.v2.potx");

        Assert.AreEqual("Year Plan.v2", info.Title);
        CollectionAssert.AreEqual((string[])["One", "Two"], await host.TitlesAsync(TestHost.Ann, info.Id));
        CollectionAssert.AreEqual((string[])["One", "Two"], await TestHost.TitlesAsync((await options.WorkspaceStore.OpenDeckAsync(TestHost.Ann, info.Id, default))!));
        IReadOnlyList<StoredFile> uploads = await options.ArtifactStore.ListAsync(TestHost.Ann, info.Id, StoredFileKind.Upload, default);
        Assert.HasCount(isKept ? 1 : 0, uploads);
        if (isKept)
        {
            Assert.AreEqual("Year Plan.v2.potx", uploads[0].Name);
            Assert.AreEqual(deck.Length, uploads[0].Size);
            Assert.AreEqual(DeckFormats.Of(format).MediaType, uploads[0].MediaType);
            using var copy = new MemoryStream();
            await (await options.ArtifactStore.OpenAsync(TestHost.Ann, info.Id, uploads[0].Id, default))!.CopyToAsync(copy);
            CollectionAssert.AreEqual(deck, copy.ToArray());
        }
    }

    [TestMethod]
    [Requirement("FR-AGT-164")]
    public async Task CreateFromStreamAsync_UnreadableOrTooLarge_IsRefusedAndLeavesNothing()
    {
        AgentHostOptions options = TestHost.Options();
        await using var host = new AgentHost(options with { Limits = new AgentHostLimits { MaxDeckUploadBytes = 1000 } });

        AgentHostException text = await TestHost.FailsAsync(
            "PSA4112", async () => await host.Workspaces.CreateFromStreamAsync(TestHost.Ann, new MemoryStream("secret notes"u8.ToArray()), fileName: "private.pptx"));
        _ = await TestHost.FailsAsync("PSA4112", async () => await host.Workspaces.CreateFromStreamAsync(TestHost.Ann, new MemoryStream(new byte[1001])));
        _ = await Assert.ThrowsAsync<IOException>(
            async () => await host.Workspaces.CreateFromStreamAsync(TestHost.Ann, TestStreams.FailAfter(new MemoryStream(new byte[900]), 100)));

        Assert.DoesNotContain("private", text.Message + text.Hint);
        Assert.IsEmpty(await host.Workspaces.ListAsync(TestHost.Ann));
        Assert.AreEqual(0, host.Catalog().OwnerCount);
    }

    [TestMethod]
    public async Task CreateFromStreamAsync_OriginalCannotBeKept_TakesTheWorkspaceBack()
    {
        AgentHostOptions options = TestHost.Options() with { ArtifactStore = new FailingArtifactStore() };
        await using var host = new AgentHost(options);

        _ = await TestHost.FailsAsync(
            "PSA4114", async () => await host.Workspaces.CreateFromStreamAsync(TestHost.Ann, new MemoryStream(TestHost.Deck(DocumentFormat.Potx, "One"))));

        Assert.IsEmpty(await options.WorkspaceStore.ListAsync(TestHost.Ann, default));
    }

    [TestMethod]
    public async Task CreateFromTemplateAsync_ByItsId_CopiesTheTemplate()
    {
        byte[] deck = TestHost.Deck(DocumentFormat.Potx, "Agenda");
        AgentHostOptions options = TestHost.Options() with
        {
            Templates =
            [
                new WorkspaceTemplate("board", "Board meeting", _ => ValueTask.FromResult<Stream>(new MemoryStream(deck))),
                new WorkspaceTemplate("broken", "Broken", _ => throw new FileNotFoundException("/srv/templates/broken.potx")),
                new WorkspaceTemplate("text", "Text", _ => ValueTask.FromResult<Stream>(new MemoryStream([1, 2, 3]))),
            ],
        };
        await using var host = new AgentHost(options);

        WorkspaceInfo first = await host.Workspaces.CreateFromTemplateAsync(TestHost.Ann, "board");
        WorkspaceInfo second = await host.Workspaces.CreateFromTemplateAsync(TestHost.Bob, "board", "Mine");
        await host.AddSlideAsync(TestHost.Ann, first.Id, "Added");

        Assert.AreEqual("Board meeting", first.Title);
        CollectionAssert.AreEqual((string[])["Agenda"], await host.TitlesAsync(TestHost.Bob, second.Id));
        AgentHostException unknown = await TestHost.FailsAsync("PSA4110", async () => await host.Workspaces.CreateFromTemplateAsync(TestHost.Ann, "../board"));
        Assert.AreEqual("/templateId", unknown.RequestPointer);
        Assert.DoesNotContain("..", unknown.Message);
        foreach (string id in (string[])["broken", "text"])
        {
            AgentHostException failed = await TestHost.FailsAsync("PSA4114", async () => await host.Workspaces.CreateFromTemplateAsync(TestHost.Ann, id));
            Assert.DoesNotContain("/srv", failed.Message + failed.Hint);
        }
    }

    [TestMethod]
    [DataRow("")]
    [DataRow("  ")]
    [DataRow("a\nb")]
    [DataRow("a\u202eb")]
    public async Task Titles_NotForDisplay_AreRefused(string title)
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = (await host.Workspaces.CreateAsync(TestHost.Ann, new string('x', 200))).Id;

        Assert.AreEqual("/title", (await TestHost.FailsAsync("PSA4110", async () => await host.Workspaces.CreateAsync(TestHost.Ann, title))).RequestPointer);
        _ = await TestHost.FailsAsync("PSA4110", async () => await host.Workspaces.RenameAsync(TestHost.Ann, id, title));
        _ = await TestHost.FailsAsync("PSA4110", async () => await host.Workspaces.RenameAsync(TestHost.Ann, id, new string('x', 201)));
        _ = await TestHost.FailsAsync("PSA4110", async () => await host.Workspaces.RenameAsync(TestHost.Ann, id, "a\ud800"));
    }

    [TestMethod]
    public async Task RenameAsync_OwnWorkspace_ChangesTheStoredTitle()
    {
        var clock = new TestClock();
        AgentHostOptions options = TestHost.Options(clock);
        await using var host = new AgentHost(options);
        WorkspaceInfo created = await host.Workspaces.CreateAsync(TestHost.Ann, "Before");
        clock.Advance(TimeSpan.FromMinutes(1));

        WorkspaceInfo renamed = await host.Workspaces.RenameAsync(TestHost.Ann, created.Id, "After");

        Assert.AreEqual(created with { Title = "After", UpdatedAt = clock.GetUtcNow() }, renamed);
        Assert.AreEqual("After", (await options.WorkspaceStore.GetAsync(TestHost.Ann, created.Id, default))!.Title);
    }

    [TestMethod]
    [Requirement("FR-AGT-029")]
    public async Task DeleteAsync_OwnWorkspace_RemovesEverythingOfItAndNothingElse()
    {
        AgentHostOptions options = TestHost.Options();
        await using var host = new AgentHost(options);
        byte[] potx = TestHost.Deck(DocumentFormat.Potx, "One");
        string gone = (await host.Workspaces.CreateFromStreamAsync(TestHost.Ann, new MemoryStream(potx))).Id;
        string kept = (await host.Workspaces.CreateFromStreamAsync(TestHost.Ann, new MemoryStream(potx))).Id;
        _ = await host.Threads.CreateAsync(TestHost.Ann, gone, "gone");
        _ = await host.Threads.CreateAsync(TestHost.Ann, kept, "kept");
        await host.AddSlideAsync(TestHost.Ann, gone, "Unsaved");

        await host.Workspaces.DeleteAsync(TestHost.Ann, gone);

        Assert.AreEqual(kept, (await host.Workspaces.ListAsync(TestHost.Ann)).Single().Id);
        Assert.IsNull(await options.WorkspaceStore.OpenDeckAsync(TestHost.Ann, gone, default));
        Assert.IsEmpty(await options.ThreadStore.ListAsync(TestHost.Ann, gone, default));
        Assert.IsEmpty(await options.ArtifactStore.ListAsync(TestHost.Ann, gone, StoredFileKind.Upload, default));
        Assert.HasCount(1, await options.ThreadStore.ListAsync(TestHost.Ann, kept, default));
        Assert.HasCount(1, await options.ArtifactStore.ListAsync(TestHost.Ann, kept, StoredFileKind.Upload, default));
        _ = await TestHost.FailsAsync("PSA4101", async () => await host.Workspaces.DeleteAsync(TestHost.Ann, gone));
        _ = await TestHost.FailsAsync("PSA4101", async () => await host.TitlesAsync(TestHost.Ann, gone));
    }

    [TestMethod]
    public async Task EveryMember_ForeignMissingAndMalformedIds_FailInTheSameWay()
    {
        AgentHostOptions options = TestHost.Options();
        await using var host = new AgentHost(options);
        string id = (await host.Workspaces.CreateAsync(TestHost.Ann, "Secret plan")).Id;
        _ = await host.Threads.CreateAsync(TestHost.Ann, id, "thread");
        Func<string, Task>[] calls =
        [
            async value => await host.Workspaces.GetAsync(TestHost.Bob, value),
            async value => await host.Workspaces.RenameAsync(TestHost.Bob, value, "Mine"),
            async value => await host.Workspaces.DeleteAsync(TestHost.Bob, value),
            async value => await host.Workspaces.SaveAsync(TestHost.Bob, value),
            async value => await host.Workspaces.DownloadAsync(TestHost.Bob, value),
            async value => await host.TitlesAsync(TestHost.Bob, value),
            async value => await host.Threads.CreateAsync(TestHost.Bob, value),
            async value => await host.Threads.ListAsync(TestHost.Bob, value),
            async value => await host.Threads.GetAsync(TestHost.Bob, value, "thread"),
        ];

        foreach (Func<string, Task> call in calls)
        {
            var seen = new HashSet<string>();
            foreach (string value in (string[])[id, Missing, "", "../" + id, id.ToUpperInvariant(), "w_1/../../x"])
            {
                AgentHostException exception = await TestHost.FailsAsync("PSA4101", () => call(value));
                Assert.IsNull(exception.InnerException);
                Assert.IsNull(exception.RequestPointer);
                _ = seen.Add(exception.Message + "|" + exception.Hint);
            }

            Assert.HasCount(1, seen, "A difference would tell that the workspace exists.");
        }

        Assert.IsEmpty(await host.Workspaces.ListAsync(TestHost.Bob));
        Assert.AreEqual("Secret plan", (await host.Workspaces.GetAsync(TestHost.Ann, id)).Title);
        Assert.AreEqual(1, host.Catalog().OwnerCount, "Asking for IDs must not fill the memory.");
    }

    [TestMethod]
    public async Task Principals_IdsThatDifferByCase_AreTwoPeople()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = (await host.Workspaces.CreateAsync(new Principal("ann", "Ann"))).Id;

        _ = await TestHost.FailsAsync("PSA4101", async () => await host.Workspaces.GetAsync(new Principal("Ann", "Ann"), id));
        Assert.AreEqual(id, (await host.Workspaces.GetAsync(new Principal("ann", "Another name"), id)).Id);
    }

    [TestMethod]
    public async Task Sessions_TwoPrincipals_ShareNoDeckHandle()
    {
        await using var host = new AgentHost(TestHost.Options());
        string ann = (await host.Workspaces.CreateAsync(TestHost.Ann)).Id;
        string bob = (await host.Workspaces.CreateAsync(TestHost.Bob)).Id;
        using WorkspaceAccess first = await host.Catalog().AcquireAsync(TestHost.Ann, ann, exclusive: false, CancellationToken.None);
        using WorkspaceAccess second = await host.Catalog().AcquireAsync(TestHost.Bob, bob, exclusive: false, CancellationToken.None);

        Assert.AreNotSame(first.Workspace.Owner.Session, second.Workspace.Owner.Session);
        Assert.IsFalse(second.Workspace.Owner.Session.Contains(first.Workspace.Deck!.Handle));
    }

    [TestMethod]
    public async Task Acquire_MoreDecksThanAPrincipalMayHave_UnloadsTheOldestOrRefuses()
    {
        var clock = new TestClock();
        AgentHostOptions options = TestHost.Options(clock);
        await using var host = new AgentHost(options with { Session = options.Session with { MaxOpenDecks = 2 } });
        var ids = new List<string>();
        for (int i = 0; i < 3; i++)
        {
            clock.Advance(TimeSpan.FromSeconds(1));
            ids.Add((await host.Workspaces.CreateAsync(TestHost.Ann, "Deck " + i)).Id);
            await host.AddSlideAsync(TestHost.Ann, ids[i], "Slide " + i);
        }

        CollectionAssert.AreEqual((bool[])[false, true, true], (await host.Workspaces.ListAsync(TestHost.Ann)).Select(info => info.IsLoaded).ToArray());
        CollectionAssert.AreEqual((string[])["Slide 0"], await host.TitlesAsync(TestHost.Ann, ids[0]), "It was saved before it left the memory.");

        using WorkspaceAccess first = await host.Catalog().AcquireAsync(TestHost.Ann, ids[0], exclusive: false, CancellationToken.None);
        using WorkspaceAccess second = await host.Catalog().AcquireAsync(TestHost.Ann, ids[1], exclusive: false, CancellationToken.None);
        _ = await TestHost.FailsAsync("PSA4110", async () => await host.TitlesAsync(TestHost.Ann, ids[2]));
        _ = await host.Workspaces.CreateAsync(TestHost.Bob);
    }
}
