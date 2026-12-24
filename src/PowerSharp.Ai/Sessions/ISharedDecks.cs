// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Frozen;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface.Operations;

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

    /// <summary>Gets the deck that a build goes into, in the place of its slides, or <see langword="null"/> when the owner lets nobody build.</summary>
    DeckHandle? BuildTarget => null;

    /// <summary>Waits until the caller may use a deck, and has it in memory from then on until the lease ends.</summary>
    /// <param name="deck">The handle.</param>
    /// <param name="exclusive">Whether the caller is going to change the deck.</param>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <exception cref="DeckNotOpenException">There is no such deck.</exception>
    ValueTask<SharedDeckLease> EnterAsync(DeckHandle deck, bool exclusive, CancellationToken cancellationToken);

    /// <summary>Opens the decks that operations take something from and that the owner lets the caller read, such as files that came with a request (FR-AGT-165).</summary>
    /// <param name="operations">The operations of a batch.</param>
    /// <param name="cancellationToken">Cancels the loading.</param>
    /// <returns>The decks by the handles that the operations name. There are none unless the owner gives some.</returns>
    ValueTask<IReadOnlyDictionary<string, Presentation>> OpenSourcesAsync(IReadOnlyList<DeckOperation> operations, CancellationToken cancellationToken)
    {
        return ValueTask.FromResult<IReadOnlyDictionary<string, Presentation>>(FrozenDictionary<string, Presentation>.Empty);
    }
}

/// <summary>The use of a deck of somebody else.</summary>
/// <param name="session">The session that holds the deck, under the same handle.</param>
/// <param name="origin">The origin tag of what is changed. It takes the place of what the caller says about itself.</param>
/// <param name="use">What ends when the lease does.</param>
internal sealed class SharedDeckLease(PresentationSession session, string? origin, IDisposable use) : IDisposable
{
    internal PresentationSession Session { get; } = session;

    internal string? Origin { get; } = origin;

    /// <summary>
    /// Gets the version that the deck must still have when it is changed (FR-AGT-096), or <see langword="null"/>. It holds next to what the call itself asks for, and the
    /// call cannot loosen it.
    /// </summary>
    internal long? RequiredVersion { get; init; }

    /// <summary>Gets what is called in the transaction of a change that is about to be made, with what it created, changed and deleted, or <see langword="null"/>. An exception takes the change back.</summary>
    internal Action<Presentation, CommitRefs>? Committing { get; init; }

    /// <summary>Gets whether the caller may use this deck only: a batch then cannot copy slides from another deck of the owner, whatever handle it names, but from <see cref="ISharedDecks.OpenSourcesAsync"/> only.</summary>
    internal bool IsAlone { get; init; }

    /// <summary>Gets <see cref="Committing"/> for the options of a batch.</summary>
    internal Action<Presentation, IReadOnlyList<AgentInterface.Operations.OperationResult>>? OnCommitting => Committing is { } tell ? (presentation, results) => tell(presentation, CommitRefs.Of(results)) : null;

    /// <summary>Gets the version that a change is guarded with: the older one of what the call and the owner of the deck ask for.</summary>
    internal long? GuardWith(long? version)
    {
        return version is { } own && RequiredVersion is { } required ? Math.Min(own, required) : version ?? RequiredVersion;
    }

    public void Dispose()
    {
        use.Dispose();
    }
}
