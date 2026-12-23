// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Ai;
using PowerSharp.Mcp.Sandbox;
using PowerSharp.Testing;

namespace PowerSharp.Mcp.Tests.Sandbox;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-132")]
public sealed class SessionManagerTests
{
    private static readonly TimeSpan s_idle = TimeSpan.FromMinutes(30);

    [TestMethod]
    public async Task Handles_OfTwoPrincipals_NeverResolveForEachOther()
    {
        using var manager = new SessionManager(null, PresentationSessionOptions.Default, s_idle, new TestClock());
        using SessionLease first = await manager.AcquireAsync("first", CancellationToken.None);
        using SessionLease second = await manager.AcquireAsync("second", CancellationToken.None);
        using SessionLease again = await manager.AcquireAsync("first", CancellationToken.None);

        // Case and look-alikes make another principal.
        using SessionLease other = await manager.AcquireAsync("First", CancellationToken.None);
        DeckHandle deck = await first.Session.CreateAsync();

        Assert.AreSame(first.Session, again.Session);
        Assert.AreEqual(first.Id, again.Id);
        Assert.IsTrue(again.Session.Contains(deck));
        foreach (SessionLease stranger in new[] { second, other })
        {
            Assert.IsFalse(stranger.Session.Contains(deck));
            Assert.AreNotEqual(first.Id, stranger.Id);
            _ = await Assert.ThrowsAsync<KeyNotFoundException>(async () => await stranger.Session.ReadAsync(deck, static presentation => presentation.Version));
        }
    }

    [TestMethod]
    public async Task Handles_CarryAtLeast128Bits()
    {
        using var session = new PresentationSession(new PresentationSessionOptions { MaxOpenDecks = 100 });
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < 100; i++)
        {
            string text = (await session.CreateAsync()).ToString();
            Assert.IsGreaterThanOrEqualTo(16, Convert.FromHexString(text["deck-".Length..]).Length);
            Assert.IsTrue(seen.Add(text));
        }
    }

    [TestMethod]
    public async Task Deck_NobodyUses_IsClosedAfterTheIdleTime()
    {
        var clock = new TestClock();
        using var manager = new SessionManager(null, PresentationSessionOptions.Default, s_idle, clock);
        using SessionLease lease = await manager.AcquireAsync("p", CancellationToken.None);
        DeckHandle used = await lease.Session.CreateAsync();
        DeckHandle unused = await lease.Session.CreateAsync();
        var closed = new List<DeckHandle>();
        using IDisposable subscription = lease.Session.Subscribe(commit =>
        {
            if (commit.Kind == SessionCommitKind.Close)
            {
                closed.Add(commit.Deck);
            }
        });

        clock.Advance(TimeSpan.FromMinutes(20));
        _ = await lease.Session.ReadAsync(used, static presentation => presentation.Version);
        Assert.IsTrue(lease.Session.Contains(unused));
        clock.Advance(TimeSpan.FromMinutes(11));

        // The timer closed it: no call came in between.
        Assert.IsFalse(lease.Session.Contains(unused));
        Assert.IsTrue(lease.Session.Contains(used));
        CollectionAssert.AreEqual(new[] { unused }, closed);
    }

    [TestMethod]
    public async Task Deck_InUse_IsNotClosed()
    {
        var clock = new TestClock();
        using var manager = new SessionManager(null, PresentationSessionOptions.Default, s_idle, clock);
        using SessionLease lease = await manager.AcquireAsync("p", CancellationToken.None);
        DeckHandle deck = await lease.Session.CreateAsync();

        _ = await lease.Session.ReadAsync(deck, presentation =>
        {
            clock.Advance(TimeSpan.FromHours(2));
            return presentation.Version;
        });

        // The end of the call counts as well, so the time starts again.
        clock.Advance(TimeSpan.FromMinutes(29));
        Assert.IsTrue(lease.Session.Contains(deck));
        clock.Advance(TimeSpan.FromMinutes(2));
        Assert.IsFalse(lease.Session.Contains(deck));
    }

    [TestMethod]
    public async Task Principal_WithoutDecksAndCalls_IsForgotten()
    {
        var clock = new TestClock();
        using var manager = new SessionManager(null, PresentationSessionOptions.Default, s_idle, clock);
        using (SessionLease lease = await manager.AcquireAsync("gone", CancellationToken.None))
        {
            _ = await lease.Session.CreateAsync();
        }

        using SessionLease listening = await manager.AcquireAsync("listening", CancellationToken.None);
        Assert.AreEqual(2, manager.Count);
        clock.Advance(TimeSpan.FromHours(2));

        // A subscription holds its lease, so the principal keeps the session that it listens to.
        Assert.AreEqual(1, manager.Count);
        using SessionLease again = await manager.AcquireAsync("listening", CancellationToken.None);
        Assert.AreSame(listening.Session, again.Session);
    }

    [TestMethod]
    public async Task Provider_OfTheHost_KeepsItsDecks()
    {
        var clock = new TestClock();
        using var session = new PresentationSession(null, clock);
        DeckHandle deck = await session.CreateAsync();
        using (var manager = new SessionManager(new Provider(session), PresentationSessionOptions.Default, s_idle, clock))
        {
            using SessionLease lease = await manager.AcquireAsync("p", CancellationToken.None);
            clock.Advance(TimeSpan.FromHours(2));
            using SessionLease later = await manager.AcquireAsync("p", CancellationToken.None);
            Assert.AreSame(session, later.Session);
        }

        Assert.IsTrue(session.Contains(deck));
    }

    [TestMethod]
    public async Task Server_IdleDeck_IsGoneForEveryConnectionOfThePrincipal()
    {
        var clock = new TestClock();
        using var server = new PowerSharpMcpServer(new PowerSharpMcpServerOptions { DeckIdleTimeout = TimeSpan.FromMinutes(5), TimeProvider = clock });
        string deck;
        await using (var first = new TestClient(server, owns: false))
        {
            deck = await first.BuildAsync();
        }

        // The connection ended; the deck belongs to the principal and is still there.
        await using var second = new TestClient(server, owns: false);
        _ = await second.UseAsync("describe_presentation", "{\"deck\":\"" + deck + "\"}");
        clock.Advance(TimeSpan.FromMinutes(6));
        _ = await second.FailAsync("describe_presentation", "{\"deck\":\"" + deck + "\"}", "PSA4010");
        Assert.AreEqual(0, (await second.UseAsync("list_open_presentations")).GetProperty("decks").GetArrayLength());
    }

    private sealed class Provider(PresentationSession session) : IPresentationSessionProvider
    {
        public ValueTask<PresentationSession> GetSessionAsync(string principal, CancellationToken cancellationToken)
        {
            return ValueTask.FromResult(session);
        }
    }
}
