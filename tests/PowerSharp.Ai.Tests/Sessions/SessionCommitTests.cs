// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Concurrent;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Sessions;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-107")]
public sealed class SessionCommitTests
{
    [TestMethod]
    public async Task Subscribe_EveryKindOfChange_IsReportedOnce()
    {
        using TestSession test = await TestSession.CreateAsync();
        var commits = new ConcurrentQueue<SessionCommit>();
        using IDisposable subscription = test.Session.Subscribe(commits.Enqueue);
        string slide = await test.SlideAsync(1);
        ApplyRequest delete = Requests.Read("{\"ops\":[{\"op\":\"deleteSlide\",\"slides\":[\"" + slide + "\"]}]}");

        ApplyResult applied = await test.Session.ApplyAsync(test.Deck, delete, "me");
        _ = await test.Session.UndoAsync(test.Deck, "person");
        _ = await test.Session.RedoAsync(test.Deck);
        await test.Session.SaveAsync(test.Deck, Stream.Null, DocumentFormat.Pptx, origin: "me");
        SessionBuildResult built = await test.Session.BuildAsync(AgentInterface.Builder.DeckOutline.FromJson(TestSession.Outline), origin: "me");
        _ = await test.Session.CloseAsync(test.Deck, "me");

        SessionCommit[] all = [.. commits];
        CollectionAssert.AreEqual(
            (SessionCommitKind[])[SessionCommitKind.Apply, SessionCommitKind.Undo, SessionCommitKind.Redo, SessionCommitKind.Save, SessionCommitKind.Build, SessionCommitKind.Close],
            all.Select(static commit => commit.Kind).ToArray());
        CollectionAssert.AreEqual((string?[])["me", "person", null, "me", "me", "me"], all.Select(static commit => commit.Origin).ToArray());
        CollectionAssert.AreEqual(all.Select(static commit => commit.Sequence).Order().ToArray(), all.Select(static commit => commit.Sequence).ToArray());
        Assert.AreEqual(applied.VersionBefore, all[0].VersionBefore);
        Assert.AreEqual(applied.VersionAfter, all[0].VersionAfter);
        Assert.AreEqual(all[0].VersionAfter, all[1].VersionBefore);
        Assert.IsTrue(all[0].Deleted.Any(item => item.ToString() == slide), string.Join(' ', all[0].Deleted));
        Assert.IsTrue(all[1].Created.Any(item => item.ToString() == slide), "Undoing a deletion creates the slide.");
        Assert.IsTrue(all[2].Deleted.Any(item => item.ToString() == slide));
        Assert.HasCount(3, all[4].Created);
        Assert.AreEqual(built.Deck, all[4].Deck);
        Assert.AreEqual(test.Deck, all[5].Deck);
    }

    [TestMethod]
    public async Task Subscribe_DryRunAndRejectedBatch_ReportNothing()
    {
        using TestSession test = await TestSession.CreateAsync();
        int count = 0;
        using IDisposable subscription = test.Session.Subscribe(_ => count++);
        string slide = await test.SlideAsync(1);
        _ = await test.Session.ApplyAsync(test.Deck, Requests.Read("{\"dryRun\":true,\"ops\":[{\"op\":\"deleteSlide\",\"slides\":[\"" + slide + "\"]}]}"));
        ApplyResult rejected = await test.Session.ApplyAsync(test.Deck, Requests.Read("{\"ops\":[{\"op\":\"deleteSlide\",\"slides\":[\"slide:9999\"]}]}"));
        _ = await test.Session.RedoAsync(test.Deck);
        Assert.AreEqual(ApplyStatus.Rejected, rejected.Status);
        Assert.AreEqual(0, count);
    }

    [TestMethod]
    public async Task Subscribe_ObserverThatThrows_NeitherVetoesNorHidesTheCommit()
    {
        using TestSession test = await TestSession.CreateAsync();
        int count = 0;
        using IDisposable first = test.Session.Subscribe(static _ => throw new InvalidOperationException("no"));
        IDisposable second = test.Session.Subscribe(_ => count++);
        string slide = await test.SlideAsync(1);
        ApplyResult result = await test.Session.ApplyAsync(test.Deck, Requests.Read("{\"ops\":[{\"op\":\"deleteSlide\",\"slides\":[\"" + slide + "\"]}]}"));
        Assert.AreEqual(ApplyStatus.Applied, result.Status);
        Assert.AreEqual(1, count);
        second.Dispose();
        _ = await test.Session.UndoAsync(test.Deck);
        Assert.AreEqual(1, count);
    }

    [TestMethod]
    public async Task Subscribe_ConcurrentCallers_SeeTheOrderOfTheVersions()
    {
        using TestSession test = await TestSession.CreateAsync();
        var commits = new List<SessionCommit>();
        using IDisposable subscription = test.Session.Subscribe(commits.Add);
        string[] shapes = await test.ShapesAsync(1);
        await Parallel.ForAsync(0, 24, async (i, token) =>
        {
            ApplyRequest request = Requests.Read("{\"ops\":[{\"op\":\"setText\",\"target\":\"" + shapes[0] + "\",\"text\":\"Title " + i + "\"}]}");
            _ = await test.Session.ApplyAsync(test.Deck, request, cancellationToken: token);
        });
        Assert.HasCount(24, commits);
        for (int i = 1; i < commits.Count; i++)
        {
            Assert.AreEqual(commits[i - 1].VersionAfter, commits[i].VersionBefore);
            Assert.IsGreaterThan(commits[i - 1].Sequence, commits[i].Sequence);
        }
    }

    [TestMethod]
    public async Task Subscribe_ObserverThatReadsTheDeck_DoesNotDeadlock()
    {
        using TestSession test = await TestSession.CreateAsync();
        int slides = -1;
        using IDisposable subscription = test.Session.Subscribe(commit => slides = test.Session.ReadAsync(commit.Deck, static deck => deck.Slides.Count).AsTask().GetAwaiter().GetResult());
        string slide = await test.SlideAsync(1);
        _ = await test.Session.ApplyAsync(test.Deck, Requests.Read("{\"ops\":[{\"op\":\"deleteSlide\",\"slides\":[\"" + slide + "\"]}]}"));
        Assert.AreEqual(2, slides);
    }

    [TestMethod]
    public async Task SubscribeToDeckList_OpenAndClose_AreReported()
    {
        using var session = new PresentationSession();
        int count = 0;
        IDisposable subscription = session.SubscribeToDeckList(() => count++);
        DeckHandle deck = await session.CreateAsync();
        Assert.AreEqual(1, count);
        _ = await session.CloseAsync(deck);
        Assert.AreEqual(2, count);
        subscription.Dispose();
        _ = await session.CreateAsync();
        Assert.AreEqual(2, count);
    }
}
