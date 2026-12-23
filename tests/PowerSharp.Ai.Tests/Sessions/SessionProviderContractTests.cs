// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Concurrent;
using PowerSharp.Testing;

namespace PowerSharp.Ai.Tests.Sessions;

[TestClass]
[TestCategory(TestCategories.Unit)]
[Requirement("FR-AIS-108")]
public sealed class SessionProviderContractTests
{
    [TestMethod]
    public async Task GetSessionAsync_TwoFrontEnds_ShareTheDecksOfAPrincipal()
    {
        using var provider = new FakeProvider();
        PresentationSession front = await provider.GetSessionAsync("ada", CancellationToken.None);
        DeckHandle deck = await front.CreateAsync("Shared");

        PresentationSession other = await provider.GetSessionAsync("ada", CancellationToken.None);
        PresentationSession stranger = await provider.GetSessionAsync("bob", CancellationToken.None);

        Assert.IsTrue(other.Contains(deck));
        Assert.IsFalse(stranger.Contains(deck));
        _ = await Assert.ThrowsAsync<KeyNotFoundException>(async () => await stranger.ReadAsync(deck, static value => value.Version));
    }

    [TestMethod]
    public async Task GetSessionAsync_Cancelled_Throws()
    {
        using var provider = new FakeProvider();
        _ = await Assert.ThrowsAsync<OperationCanceledException>(async () => await provider.GetSessionAsync("ada", new CancellationToken(canceled: true)));
    }

    private sealed class FakeProvider : IPresentationSessionProvider, IDisposable
    {
        private readonly ConcurrentDictionary<string, PresentationSession> _sessions = new(StringComparer.Ordinal);

        public ValueTask<PresentationSession> GetSessionAsync(string principal, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return ValueTask.FromResult(_sessions.GetOrAdd(principal, static _ => new PresentationSession()));
        }

        public void Dispose()
        {
            foreach (PresentationSession session in _sessions.Values)
            {
                session.Dispose();
            }
        }
    }
}
