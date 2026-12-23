// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text.Json;
using Microsoft.Extensions.AI;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Ai;
using PowerSharp.Conversion;
using PowerSharp.Testing;

namespace PowerSharp.Agents.Tests.Sessions;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AGT-023")]
public sealed class WorkspaceSessionProviderTests
{
    private const string Hide = """{"op":"setSlideHidden","slides":["slide:256"],"hidden":true}""";

    [TestMethod]
    public async Task Workspaces_AreOpenDecksUnderHandlesThatStay()
    {
        AgentHostOptions options = TestHost.Options();
        await using var host = new AgentHost(options with { Session = options.Session with { MaxOpenDecks = 1 } });
        string one = await host.CreateAsync(TestHost.Ann, "One");
        string two = await host.CreateAsync(TestHost.Ann, "One", "Two");
        IPresentationSessionProvider provider = host.GetSessionProvider(ChangeChannel.Mcp);

        PresentationSession session = await provider.GetSessionAsync(TestHost.Ann.Id, default);
        OpenDeckInfo[] decks = [.. session.GetDecks()];

        CollectionAssert.AreEqual((int[])[1, 2], decks.Select(deck => deck.SlideCount).ToArray());
        Assert.IsTrue(decks.All(deck => session.Contains(deck.Deck) && !deck.IsModified));
        Assert.IsFalse((await host.Workspaces.GetAsync(TestHost.Ann, one)).IsLoaded, "Only one deck fits into memory.");
        for (int i = 0; i < 2; i++)
        {
            // Each call needs the place of the other deck.
            Assert.AreEqual(1, await session.ReadAsync(decks[0].Deck, deck => deck.Slides.Count));
            Assert.IsFalse((await host.Workspaces.GetAsync(TestHost.Ann, two)).IsLoaded);
            Assert.AreEqual(2, await session.ReadAsync(decks[1].Deck, deck => deck.Slides.Count));
            Assert.IsFalse((await host.Workspaces.GetAsync(TestHost.Ann, one)).IsLoaded);
        }

        Assert.AreSame(session, await provider.GetSessionAsync(TestHost.Ann.Id, default));
        Assert.AreSame(provider, host.GetSessionProvider(ChangeChannel.Mcp));
        CollectionAssert.AreEqual(decks.Select(deck => deck.Deck).ToArray(), session.GetDecks().Select(deck => deck.Deck).ToArray());
    }

    [TestMethod]
    [Requirement("FR-AGT-051")]
    public async Task Change_ReachesTheFeedAndTheStateWithItsOrigin()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "One");
        AgentUiState before = await host.GetStateAsync(TestHost.Ann, id);
        PresentationSession session = await host.GetSessionProvider(ChangeChannel.Mcp).GetSessionAsync(TestHost.Ann.Id, default);
        DeckHandle deck = session.GetDecks().Single().Deck;
        var commits = new List<SessionCommit>();
        using IDisposable subscription = session.Subscribe(commits.Add);

        // What the caller says about itself counts for nothing.
        var request = new ApplyRequest(TestHost.Request(Hide).Operations, new ApplyOptions { Actor = "user:web" });
        ApplyResult result = await session.ApplyAsync(deck, request, "user:web");

        AgentUiState after = await host.GetStateAsync(TestHost.Ann, id);
        Assert.AreEqual(result.VersionAfter, after.Workspace.Version);
        Assert.IsTrue(after.Slides[0].Hidden);
        await using IAsyncEnumerator<WorkspaceEvent> events = host.WatchAsync(TestHost.Ann, id, before.Seq).GetAsyncEnumerator();
        DeckChange change = (await events.NextAsync<WorkspaceUpdate>()).Change!;
        Assert.IsTrue(change.Origin is { Kind: ChangeOriginKind.Agent, Channel: ChangeChannel.Mcp, RunId: null });
        Assert.AreEqual(TestHost.Ann, change.Origin.Principal);

        // The front end hears of it, and of what a person does elsewhere.
        _ = await host.ApplyAsync(TestHost.Ann, id, Hide.Replace("true", "false", StringComparison.Ordinal));
        CollectionAssert.AreEqual((string[])["agent:mcp", "user:web"], commits.Select(commit => commit.Origin).ToArray());
        CollectionAssert.AreEqual((long[])[1, 2], commits.Select(commit => commit.Sequence).ToArray());
        Assert.IsTrue(commits.All(commit => commit.Deck == deck));
        OpenDeckInfo info = session.GetDecks().Single();
        Assert.IsTrue(info.IsModified && info.Version == commits[^1].VersionAfter);

        // One history: the undo takes back the newest change, whoever made it.
        Assert.IsNotNull(await session.UndoAsync(deck));
        Assert.IsTrue((await host.GetStateAsync(TestHost.Ann, id)).Slides[0].Hidden);
        Assert.AreEqual(SessionCommitKind.Undo, commits[^1].Kind);
    }

    [TestMethod]
    public async Task Call_WaitsForTheWorkspace()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "One");
        PresentationSession session = await host.GetSessionProvider(ChangeChannel.Mcp).GetSessionAsync(TestHost.Ann.Id, default);
        DeckHandle deck = session.GetDecks().Single().Deck;
        Task<ApplyResult> change;
        Task<int> read;
        using (await host.Catalog().AcquireAsync(TestHost.Ann, id, exclusive: true, CancellationToken.None))
        {
            change = session.ApplyAsync(deck, TestHost.Request(Hide)).AsTask();
            read = session.ReadAsync(deck, presentation => presentation.Slides.Count).AsTask();
            using var stop = new CancellationTokenSource();
            Task<int> cancelled = session.ReadAsync(deck, presentation => presentation.Slides.Count, stop.Token).AsTask();
            await stop.CancelAsync();
            _ = await Assert.ThrowsAsync<OperationCanceledException>(() => cancelled);
            Assert.IsFalse(change.IsCompleted || read.IsCompleted);
        }

        Assert.AreEqual(ApplyStatus.Applied, (await change).Status);
        Assert.AreEqual(1, await read);
        using (await host.Catalog().AcquireAsync(TestHost.Ann, id, exclusive: false, CancellationToken.None))
        {
            Assert.AreEqual(1, await session.ReadAsync(deck, presentation => presentation.Slides.Count), "Readers do not wait for each other.");
        }
    }

    [TestMethod]
    public async Task OtherPrincipal_SeesAndHearsNothing()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "One");
        IPresentationSessionProvider provider = host.GetSessionProvider(ChangeChannel.Mcp);
        PresentationSession ann = await provider.GetSessionAsync(TestHost.Ann.Id, default);
        PresentationSession bob = await provider.GetSessionAsync(TestHost.Bob.Id, default);
        DeckHandle deck = ann.GetDecks().Single().Deck;
        int heard = 0;
        using IDisposable commits = bob.Subscribe(_ => heard++);
        using IDisposable lists = bob.SubscribeToDeckList(() => heard++);

        _ = await ann.ApplyAsync(deck, TestHost.Request(Hide));
        _ = await host.Workspaces.RenameAsync(TestHost.Ann, id, "Other");

        Assert.AreNotSame(ann, bob);
        Assert.IsEmpty(bob.GetDecks());
        Assert.IsFalse(bob.Contains(deck));
        KeyNotFoundException foreign = await Assert.ThrowsAsync<KeyNotFoundException>(async () => await bob.ReadAsync(deck, _ => 0));
        Assert.IsTrue(DeckHandle.TryParse("deck-00000000000000000000000000000fff", out DeckHandle missing));
        KeyNotFoundException unknown = await Assert.ThrowsAsync<KeyNotFoundException>(async () => await bob.ReadAsync(missing, _ => 0));
        Assert.AreEqual(unknown.Message.Replace(missing.ToString(), deck.ToString(), StringComparison.Ordinal), foreign.Message);
        _ = await Assert.ThrowsAsync<KeyNotFoundException>(async () => await bob.ApplyAsync(deck, TestHost.Request(Hide)));
        _ = await Assert.ThrowsAsync<KeyNotFoundException>(async () => await bob.UndoAsync(deck));
        _ = await Assert.ThrowsAsync<KeyNotFoundException>(async () => await bob.SaveAsync(deck, Stream.Null, DocumentFormat.Pptx));
        Assert.AreEqual(0, heard);
    }

    [TestMethod]
    public async Task ListOfDecks_FollowsTheWorkspaces()
    {
        await using var host = new AgentHost(TestHost.Options());
        string first = await host.CreateAsync(TestHost.Ann, "One");
        IPresentationSessionProvider provider = host.GetSessionProvider(ChangeChannel.Mcp);
        PresentationSession session = await provider.GetSessionAsync(TestHost.Ann.Id, default);
        DeckHandle deck = session.GetDecks().Single().Deck;
        int heard = 0;
        using IDisposable subscription = session.SubscribeToDeckList(() => heard++);

        _ = await host.CreateAsync(TestHost.Ann, "Two");
        _ = await host.Workspaces.RenameAsync(TestHost.Ann, first, "Other name");
        await host.Workspaces.DeleteAsync(TestHost.Ann, first);

        Assert.AreEqual(3, heard);
        _ = await Assert.ThrowsAsync<KeyNotFoundException>(async () => await session.ReadAsync(deck, _ => 0), "It is gone, also before the session is asked for again.");
        _ = await provider.GetSessionAsync(TestHost.Ann.Id, default);
        Assert.HasCount(1, session.GetDecks());
        Assert.IsFalse(session.Contains(deck));
    }

    [TestMethod]
    public async Task OpenCreateAddAndClose_BelongToTheHost()
    {
        await using var host = new AgentHost(TestHost.Options());
        _ = await host.CreateAsync(TestHost.Ann, "One");
        PresentationSession session = await host.GetSessionProvider(ChangeChannel.Mcp).GetSessionAsync(TestHost.Ann.Id, default);
        using var presentation = Presentation.Create();

        _ = await Assert.ThrowsAsync<InvalidOperationException>(async () => await session.CreateAsync("New"));
        _ = await Assert.ThrowsAsync<InvalidOperationException>(async () => await session.OpenAsync(Stream.Null));
        _ = Assert.Throws<InvalidOperationException>(() => session.Add(presentation));
        _ = await Assert.ThrowsAsync<InvalidOperationException>(async () => await session.CloseAsync(session.GetDecks()[0].Deck));
        Assert.HasCount(1, session.GetDecks());
        Assert.AreEqual(0, presentation.Slides.Count, "It is still open.");
        _ = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => host.GetSessionProvider((ChangeChannel)9));
    }

    [TestMethod]
    public async Task Tools_WorkOnAWorkspace()
    {
        await using var host = new AgentHost(TestHost.Options());
        string id = await host.CreateAsync(TestHost.Ann, "One");
        PresentationSession session = await host.GetSessionProvider(ChangeChannel.Mcp).GetSessionAsync(TestHost.Ann.Id, default);
        IReadOnlyList<AIFunction> tools = PowerSharpTools.Create(new ToolsetOptions { Session = session });

        string view = await CallAsync("describe_presentation", "{}");
        _ = await CallAsync("apply_operations", """{"ops":[{"op":"setText","target":"slide:256/shape:2","text":"From a tool"}]}""");

        Assert.Contains("One", view);
        Assert.AreEqual("From a tool", (await host.GetStateAsync(TestHost.Ann, id)).Slides[0].Title);
        _ = await CallAsync("undo", "{}");
        Assert.AreEqual("One", (await host.GetStateAsync(TestHost.Ann, id)).Slides[0].Title);

        async Task<string> CallAsync(string name, string json)
        {
            var arguments = new AIFunctionArguments();
            foreach (JsonProperty member in JsonElement.Parse(json).EnumerateObject())
            {
                arguments.Add(member.Name, member.Value.Clone());
            }

            string result = (await tools.Single(tool => tool.Name == name).InvokeAsync(arguments))!.ToString()!;
            Assert.DoesNotContain("\"error\"", result);
            return result;
        }
    }
}
