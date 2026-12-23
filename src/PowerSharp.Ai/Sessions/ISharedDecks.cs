// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Ai;

/// <summary>
/// Whose decks a session shows that has none of its own (FR-AGT-023): a host that keeps decks in its own way, loads them when they are needed and lets one caller at a
/// time change them. The session looks like any other to the tools and to front ends such as an MCP server.
/// </summary>
/// <remarks>The owner tells the session of each change with <see cref="PresentationSession.Forward"/> and of new and vanished decks with <see cref="PresentationSession.TellListChanged"/>.</remarks>
internal interface ISharedDecks
{
    /// <summary>Gets the decks, loaded or not.</summary>
    IReadOnlyList<OpenDeckInfo> GetDecks();

    bool Contains(DeckHandle deck);

    /// <summary>Waits until the caller may use a deck, and has it in memory from then on until the lease ends.</summary>
    /// <param name="deck">The handle.</param>
    /// <param name="exclusive">Whether the caller is going to change the deck.</param>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <exception cref="DeckNotOpenException">There is no such deck.</exception>
    ValueTask<SharedDeckLease> EnterAsync(DeckHandle deck, bool exclusive, CancellationToken cancellationToken);
}

/// <summary>The use of a deck of somebody else.</summary>
/// <param name="session">The session that holds the deck, under the same handle.</param>
/// <param name="origin">The origin tag of what is changed. It takes the place of what the caller says about itself.</param>
/// <param name="use">What ends when the lease does.</param>
internal sealed class SharedDeckLease(PresentationSession session, string? origin, IDisposable use) : IDisposable
{
    internal PresentationSession Session { get; } = session;

    internal string? Origin { get; } = origin;

    public void Dispose()
    {
        use.Dispose();
    }
}
