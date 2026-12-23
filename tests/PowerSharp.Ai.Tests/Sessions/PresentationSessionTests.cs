// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Reflection;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Sessions;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-001")]
[Requirement("FR-AIS-100")]
public sealed class PresentationSessionTests
{
    [TestMethod]
    public void Handle_New_IsRandomAndParses()
    {
        var handles = new HashSet<DeckHandle>();
        for (int i = 0; i < 1000; i++)
        {
            var handle = DeckHandle.New();
            Assert.IsTrue(handles.Add(handle));
            StringAssert.Matches(handle.ToString(), new("^deck-[0-9a-f]{32}$"));
            Assert.IsTrue(DeckHandle.TryParse(handle.ToString(), out DeckHandle parsed));
            Assert.AreEqual(handle, parsed);
        }
    }

    [TestMethod]
    [DataRow(null)]
    [DataRow("")]
    [DataRow("deck-")]
    [DataRow("deck-0123456789abcdef0123456789abcde")]
    [DataRow("deck-0123456789ABCDEF0123456789ABCDEF")]
    [DataRow("deck-0123456789abcdef0123456789abcdeg")]
    [DataRow("DECK-0123456789abcdef0123456789abcdef")]
    [DataRow("deck-0123456789abcdef0123456789abcdef0")]
    public void Handle_OtherText_IsRefused(string? text)
    {
        Assert.IsFalse(DeckHandle.TryParse(text, out _));
    }

    [TestMethod]
    public async Task Session_CreateSaveOpenClose_KeepsTheContent()
    {
        using var session = new PresentationSession();
        DeckHandle first = (await session.BuildAsync(DeckOutline.FromJson(TestSession.Outline), name: "First")).Deck!.Value;
        using var file = new MemoryStream();
        Assert.IsTrue(session.GetDecks().Single().IsModified, "A built deck has never been saved.");
        await session.SaveAsync(first, file, DocumentFormat.Pptx);
        Assert.IsFalse(session.GetDecks().Single().IsModified);
        file.Position = 0;

        DeckHandle second = await session.OpenAsync(file, "Second");

        IReadOnlyList<OpenDeckInfo> decks = session.GetDecks();
        CollectionAssert.AreEqual((DeckHandle[])[first, second], decks.Select(static deck => deck.Deck).ToArray());
        Assert.AreEqual("Second", decks[1].Name);
        Assert.AreEqual(3, decks[1].SlideCount);
        Assert.IsFalse(decks[1].IsModified);
        Assert.IsTrue(await session.CloseAsync(first));
        Assert.IsFalse(await session.CloseAsync(first));
        Assert.IsFalse(session.Contains(first));
        _ = await Assert.ThrowsAsync<KeyNotFoundException>(async () => await session.ReadAsync(first, static deck => deck.Version));
        Assert.AreEqual(3, await session.ReadAsync(second, static deck => deck.Slides.Count));
    }

    [TestMethod]
    public async Task OpenAsync_DamagedFile_ThrowsAndGivesThePlaceBack()
    {
        using var session = new PresentationSession(new PresentationSessionOptions { MaxOpenDecks = 1 });
        for (int i = 0; i < 3; i++)
        {
            using var file = new MemoryStream([.. Enumerable.Range(0, 5000).Select(static n => (byte)(n * 7))]);
            _ = await Assert.ThrowsAsync<PowerSharpException>(async () => await session.OpenAsync(file));
        }

        _ = await session.CreateAsync();
        Assert.HasCount(1, session.GetDecks());
    }

    [TestMethod]
    [Requirement("FR-AIS-131")]
    public async Task CreateAsync_MoreThanTheLimit_IsRefused()
    {
        using var session = new PresentationSession(new PresentationSessionOptions { MaxOpenDecks = 2 });
        DeckHandle first = await session.CreateAsync();
        _ = await session.CreateAsync();
        InvalidOperationException refused = await Assert.ThrowsAsync<InvalidOperationException>(async () => _ = await session.CreateAsync());
        StringAssert.Contains(refused.Message, "MaxOpenDecks");
        _ = await session.CloseAsync(first);
        _ = await session.CreateAsync();
    }

    [TestMethod]
    public async Task CreateAsync_ConcurrentCalls_NeverPassTheLimit()
    {
        using var session = new PresentationSession(new PresentationSessionOptions { MaxOpenDecks = 4 });
        int refused = 0;
        await Parallel.ForAsync(0, 12, async (index, token) =>
        {
            try
            {
                _ = await session.CreateAsync("Deck " + index, cancellationToken: token);
            }
            catch (InvalidOperationException)
            {
                _ = Interlocked.Increment(ref refused);
            }
        });
        Assert.HasCount(4, session.GetDecks());
        Assert.AreEqual(8, refused);
    }

    [TestMethod]
    public async Task Add_SamePresentationTwice_IsRefused()
    {
        using var session = new PresentationSession();
        using var presentation = Presentation.Create();
        DeckHandle deck = session.Add(presentation, leaveOpen: true);
        _ = Assert.ThrowsExactly<InvalidOperationException>(() => session.Add(presentation, leaveOpen: true));
        _ = await session.CloseAsync(deck);
        presentation.Save(Stream.Null, DocumentFormat.Pptx);
        DeckHandle owned = session.Add(presentation);
        _ = await session.CloseAsync(owned);
        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => presentation.Save(Stream.Null, DocumentFormat.Pptx));
    }

    [TestMethod]
    public async Task Dispose_OpenDecks_ClosesThem()
    {
        var session = new PresentationSession();
        DeckHandle deck = await session.CreateAsync();
        Presentation presentation = await session.ReadAsync(deck, static value => value);
        session.Dispose();
        session.Dispose();
        _ = Assert.ThrowsExactly<ObjectDisposedException>(() => presentation.Save(Stream.Null, DocumentFormat.Pptx));
        _ = Assert.ThrowsExactly<ObjectDisposedException>(session.GetDecks);
    }

    [TestMethod]
    public async Task ApplyAsync_ImportFromAnotherDeck_LocksBothWithoutDeadlock()
    {
        using var session = new PresentationSession();
        DeckHandle first = (await session.BuildAsync(DeckOutline.FromJson(TestSession.Outline))).Deck!.Value;
        DeckHandle second = (await session.BuildAsync(DeckOutline.FromJson(TestSession.Outline))).Deck!.Value;
        var results = new System.Collections.Concurrent.ConcurrentBag<ApplyResult>();
        await Parallel.ForAsync(0, 6, async (i, token) =>
        {
            (DeckHandle target, DeckHandle source) = i % 2 == 0 ? (first, second) : (second, first);
            string slide = await session.ReadAsync(source, static deck => AgentInterface.ElementRef.Of(deck.Slides[0]).ToString(), token);
            ApplyRequest request = Requests.Read("{\"ops\":[{\"op\":\"importSlides\",\"source\":{\"handle\":\"" + source + "\"},\"slides\":[\"" + slide + "\"]}]}");
            results.Add(await session.ApplyAsync(target, request, cancellationToken: token));
        });
        foreach (ApplyResult result in results)
        {
            Assert.AreEqual(ApplyStatus.Applied, result.Status, result.ToJson(OperationRegistry.Core));
        }

        Assert.AreEqual(12, session.GetDecks().Sum(static deck => deck.SlideCount));
    }

    [TestMethod]
    public void Assembly_References_AreTheAllowedOnes()
    {
        string[] names = [.. typeof(PresentationSession).Assembly.GetReferencedAssemblies().Select(static name => name.Name!)
            .Where(static name => !name.StartsWith("PowerSharp", StringComparison.Ordinal) && !name.StartsWith("System", StringComparison.Ordinal))];
        CollectionAssert.AreEqual((string[])["Microsoft.Extensions.AI.Abstractions"], names);
    }
}
