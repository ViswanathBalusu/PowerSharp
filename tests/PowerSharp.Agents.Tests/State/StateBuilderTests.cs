// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.AgentInterface;
using PowerSharp.Diagnostics;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.State;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-070")]
public sealed class StateBuilderTests
{
    private const string Run = "r_0123456789abcdef0123456789abcdef";
    private static readonly OriginScope s_run = OriginScope.Agent(ChangeChannel.AgUi, Run);

    [TestMethod]
    public async Task FirstState_TellsAboutTheDeck()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "One", "Two");

        AgentUiState state = await host.GetStateAsync(TestHost.Ann, id);

        WorkspaceInfo info = await host.Workspaces.GetAsync(TestHost.Ann, id);
        Assert.AreEqual(1, state.SchemaVersion);
        Assert.IsTrue(state.Workspace is { CanUndo: false, CanRedo: false, Saved: true, Error: null });
        Assert.AreEqual(id, state.Workspace.Id);
        Assert.AreEqual(info.Title, state.Workspace.Title);
        Assert.AreEqual(info.DeckVersion, state.Workspace.Version);
        Assert.EndsWith("-" + state.Workspace.Version, state.Workspace.Etag);
        Assert.IsTrue(state.Workspace.SlideSize is { WidthEmu: 12_192_000, HeightEmu: 6_858_000 });
        CollectionAssert.AreEqual((string[])["One", "Two"], state.Slides.Select(slide => slide.Title).ToArray());
        CollectionAssert.AreEqual((int[])[1, 2], state.Slides.Select(slide => slide.Index).ToArray());
        Assert.IsTrue(state.Slides.All(slide => slide is { Hidden: false, Layout: "Title Only" } && slide.Rev == state.Workspace.Version));
        Assert.IsTrue(state is { Run: null, Plan: null, Focus: null, Interactions.Count: 0, Artifacts.Count: 0 });
    }

    [TestMethod]
    [Requirement("FR-AGT-053")]
    public async Task Rev_FollowsWhatAChangeAffects()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "One", "Two", "Three");

        await ExpectAsync("""{"op":"setText","target":"slide:257/shape:2","text":"Other"}""", 257);
        await ExpectAsync("""{"op":"setNotes","slide":"slide:258","text":"Say it"}""", 258);
        await ExpectAsync("""{"op":"setSlideHidden","slides":["slide:256","slide:258"],"hidden":true}""", 256, 258);
        await ExpectAsync("""{"op":"moveSlide","slides":["slide:258"],"position":1}""", 257, 258);
        await ExpectAsync("""{"op":"addSlide","layout":{"type":"titleOnly"},"position":3}""", 259);
        await ExpectAsync("""{"op":"renameTheme","master":"master:2147483648","name":"Other"}""", 256, 257, 258, 259);
        await ExpectAsync("""{"op":"deleteSlide","slides":["slide:258"]}""", 257, 259);

        async Task ExpectAsync(string operation, params uint[] affected)
        {
            AgentUiState before = await host.GetStateAsync(TestHost.Ann, id);
            _ = await host.ApplyAsync(TestHost.Ann, id, operation);
            AgentUiState after = await host.GetStateAsync(TestHost.Ann, id);
            uint[] advanced = [.. after.Slides.Where(slide => slide.Rev == after.Workspace.Version).Select(slide => slide.Ref.Scope.Id).Order()];
            CollectionAssert.AreEqual(affected, advanced, operation);
            foreach (SlideSummary slide in after.Slides.Where(slide => !affected.Contains(slide.Ref.Scope.Id)))
            {
                Assert.AreSame(before.Slides.Single(item => item.Ref == slide.Ref), slide, operation);
            }
        }
    }

    [TestMethod]
    [Requirement("FR-AGT-073")]
    public async Task Lint_IsCountedInFullAndListedUpToTheLimit()
    {
        AgentHostOptions options = TestHost.Options();
        await using var host = new AgentHost(options with { Limits = options.Limits with { MaxLintFindings = 2 } });
        string id = await host.CreateAsync(TestHost.Ann, "One", "SecretWord", "SecretWord");
        _ = await host.ApplyAsync(
            TestHost.Ann,
            id,
            """
            {"op":"addShape","parent":"slide:256","kind":"autoShape","preset":"rect","bounds":{"x":"30in","y":"1in","width":"3in","height":"1in"},"text":"SecretWord"},
            {"op":"addShape","parent":"slide:257","kind":"autoShape","preset":"rect","bounds":{"x":"30in","y":"1in","width":"3in","height":"1in"},"text":"SecretWord"}
            """);

        AgentUiState state = await host.GetStateAsync(TestHost.Ann, id);

        LintCounts counts = state.Lint.Counts;
        Assert.IsGreaterThan(2, counts.Error + counts.Warning + counts.Info);
        Assert.IsTrue(state.Lint.Truncated);
        Assert.HasCount(2, state.Lint.Top);
        Assert.IsGreaterThan(0, state.Slides[0].Lint.Error + state.Slides[0].Lint.Warning);
        Assert.IsTrue(state.Lint.Top.All(entry => TextOf(entry) == entry.Message));
        Assert.IsTrue(state.Lint.Top.Zip(state.Lint.Top.Skip(1)).All(pair => pair.First.Severity >= pair.Second.Severity));
        Assert.DoesNotContain("SecretWord", new string([.. state.Lint.Top.SelectMany(entry => entry.Message)]));

        static string TextOf(LintEntry entry)
        {
            Assert.IsTrue(CodeCatalog.TryGet(DiagnosticCode.Parse(entry.Code), out CodeInfo? info));
            return info.MessageTemplate;
        }
    }

    [TestMethod]
    [Requirement("FR-AGT-073")]
    public async Task ContentOfTheDeck_IsNotInTheStateExceptTitles()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "Visible");
        _ = await host.ApplyAsync(
            TestHost.Ann,
            id,
            """
            {"op":"addShape","parent":"slide:256","kind":"autoShape","preset":"rect","bounds":{"x":"30in","y":"1in","width":"1in","height":"1in"},"text":"SecretBody SecretBody SecretBody"},
            {"op":"setNotes","slide":"slide:256","text":"SecretNotes"}
            """);

        string json = (await host.GetStateAsync(TestHost.Ann, id)).ToJson();

        Assert.Contains("Visible", json);
        Assert.DoesNotContain("Secret", json);
    }

    [TestMethod]
    [Requirement("FR-AGT-075")]
    public async Task Focus_FollowsTheActiveRunAndNothingElse()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "One", "Two");
        const string First = """{"op":"setText","target":"slide:256/shape:2","text":"TEXT"}""";
        const string Second = """{"op":"setText","target":"slide:257/shape:2","text":"TEXT"}""";
        Assert.IsNull(await ChangeAsync(First, "a", s_run), "No run is known to be active.");
        await SetRunAsync(RunState.Running);

        Assert.IsNull(await ChangeAsync(First, "b", OriginScope.User(ChangeChannel.Web)), "A person did it.");
        Assert.IsNull(await ChangeAsync(First, "c", OriginScope.Agent(ChangeChannel.AgUi, "r_fffffffffffffffffffffffffffffff0")), "Another run did it.");
        StateFocus? focus = await ChangeAsync(First, "d", s_run);
        Assert.AreEqual("slide:256", focus?.Slide.ToString());
        Assert.AreEqual("slide:256/shape:2", focus?.Refs.Single().ToString());
        focus = await ChangeAsync(Second, "e", s_run);
        Assert.AreEqual("slide:257", focus?.Slide.ToString());
        focus = await ChangeAsync(First, "f", OriginScope.User(ChangeChannel.Web));
        Assert.AreEqual("slide:257", focus?.Slide.ToString(), "It stays where the run was.");
        await SetRunAsync(RunState.Waiting);
        Assert.IsNotNull((await host.GetStateAsync(TestHost.Ann, id)).Focus);
        focus = await ChangeAsync("""{"op":"deleteSlide","slides":["slide:257"]}""", "g", OriginScope.User(ChangeChannel.Web));
        Assert.IsNull(focus, "The slide is gone.");
        Assert.IsNotNull(await ChangeAsync(First, "h", s_run));
        await SetRunAsync(RunState.Completed);
        Assert.IsNull((await host.GetStateAsync(TestHost.Ann, id)).Focus);

        async Task<StateFocus?> ChangeAsync(string operation, string text, OriginScope origin)
        {
            _ = await host.ApplyAsync(TestHost.Ann, id, operation.Replace("TEXT", text, StringComparison.Ordinal), origin);
            return (await host.GetStateAsync(TestHost.Ann, id)).Focus;
        }

        async Task SetRunAsync(RunState state)
        {
            using WorkspaceAccess access = await host.Catalog().AcquireAsync(TestHost.Ann, id, exclusive: true, CancellationToken.None);
            var run = new RunSummary(Run, "t_1", state, ChangeChannel.AgUi, host.Options.TimeProvider.GetUtcNow(), new RunUsage(), []);
            access.State.Update(item => item with { Run = run });
        }
    }

    [TestMethod]
    [Requirement("FR-AGT-053")]
    public async Task UndoFlags_FollowTheHistory_AndStartAgainAfterAReload()
    {
        AgentHostOptions options = TestHost.Options();
        await using var host = new AgentHost(options with { Session = options.Session with { MaxOpenDecks = 1 } });
        string id = await host.CreateAsync(TestHost.Ann, "One");
        await host.AddSlideAsync(TestHost.Ann, id, "Two");
        await host.AddSlideAsync(TestHost.Ann, id, "Three");
        using (WorkspaceAccess access = await host.Catalog().AcquireAsync(TestHost.Ann, id, exclusive: true, CancellationToken.None))
        {
            _ = await access.UndoAsync(OriginScope.User(ChangeChannel.Web), CancellationToken.None);
        }

        AgentUiState before = await host.GetStateAsync(TestHost.Ann, id);
        Assert.IsTrue(before.Workspace is { CanUndo: true, CanRedo: true, Saved: false });
        _ = await host.GetStateAsync(TestHost.Ann, await host.CreateAsync(TestHost.Ann, "Another"));
        Assert.IsFalse((await host.Workspaces.GetAsync(TestHost.Ann, id)).IsLoaded);

        AgentUiState after = await host.GetStateAsync(TestHost.Ann, id);
        Assert.IsTrue(after.Workspace is { CanUndo: false, CanRedo: false, Saved: true });
        CollectionAssert.AreEqual((string[])["One", "Two"], after.Slides.Select(slide => slide.Title).ToArray());
        Assert.IsTrue(after.Slides.All(slide => slide.Rev == after.Workspace.Version));
    }

    [TestMethod]
    [Requirement("FR-AGT-027")]
    public async Task FailedSave_IsShownUntilASaveSucceeds()
    {
        var store = new SwitchableWorkspaceStore { RefusesUpdates = true };
        await using var host = new AgentHost(TestHost.Options() with { WorkspaceStore = store });
        string id = await host.CreateAsync(TestHost.Ann, "One");
        await host.AddSlideAsync(TestHost.Ann, id, "Two");

        _ = await TestHost.FailsAsync("PSA4114", async () => await host.Workspaces.SaveAsync(TestHost.Ann, id));
        Assert.IsTrue((await host.GetStateAsync(TestHost.Ann, id)).Workspace is { Saved: false, Error: "PSA4114" });

        store.RefusesUpdates = false;
        await host.Workspaces.SaveAsync(TestHost.Ann, id);
        Assert.IsTrue((await host.GetStateAsync(TestHost.Ann, id)).Workspace is { Saved: true, Error: null });
    }

    [TestMethod]
    public async Task Artifacts_OfTheStore_AreListedOldestFirst()
    {
        AgentHostOptions options = TestHost.Options();
        await using var host = new AgentHost(options);
        string id = await host.CreateAsync(TestHost.Ann, "One");
        foreach ((string name, int minutes) in ((string, int)[])[("late.pdf", 5), ("early.pdf", 1)])
        {
            var file = new StoredFile(
                EntityId.New(options.IdSource, EntityKind.Artifact), StoredFileKind.Artifact, name, "application/pdf", TestClock.DefaultStart.AddMinutes(minutes), DeckVersion: 7);
            _ = await options.ArtifactStore.CreateAsync(TestHost.Ann, id, file, (stream, token) => stream.WriteAsync(new byte[3], token), default);
        }

        AgentUiState state = await host.GetStateAsync(TestHost.Ann, id);

        CollectionAssert.AreEqual((string[])["early.pdf", "late.pdf"], state.Artifacts.Select(item => item.Name).ToArray());
        Assert.IsTrue(state.Artifacts.All(item => item is { Size: 3, Version: 7, MediaType: "application/pdf" }));
    }
}
