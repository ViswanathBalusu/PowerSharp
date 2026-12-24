// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.History;
using PowerSharp.AgentInterface.Lint;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Lint;

namespace PowerSharp.Ai;

/// <summary>What a <see cref="PresentationSession"/> tells about a deck that it holds.</summary>
/// <param name="Deck">The handle.</param>
/// <param name="Name">The name that the host or the caller gave the deck, or <see langword="null"/>. It can be text of a user.</param>
/// <param name="Version">The version of the deck.</param>
/// <param name="SlideCount">The number of slides.</param>
/// <param name="IsModified">Whether the deck changed since it was opened, created or last saved. A deck that was built is modified until it is saved.</param>
public sealed record OpenDeckInfo(DeckHandle Deck, string? Name, long Version, int SlideCount, bool IsModified);

/// <summary>A deck of a session with what is made once for it. Everything but the handle and the name is used only by whoever holds <see cref="Gate"/>.</summary>
internal sealed class OpenDeck : IDisposable
{
    // The refs of more change sets than this are dropped once their change set has left the history.
    private const int MaxRemembered = 256;

    private readonly PresentationSessionOptions _options;
    private readonly bool _leaveOpen;
    private readonly TimeProvider _clock;
    private readonly Dictionary<long, CommitRefs> _refs = [];
    private LayoutMeasurement? _measurement;
    private DeckLinter? _linter;
    private OperationEngine? _engine;
    private long _lastUsed;
    private volatile OpenDeckInfo _info;

    internal OpenDeck(DeckHandle handle, string? name, Presentation presentation, bool leaveOpen, bool isModified, PresentationSessionOptions options, TimeProvider clock)
    {
        _clock = clock;
        _lastUsed = clock.GetTimestamp();
        _options = options;
        _leaveOpen = leaveOpen;
        Handle = handle;
        Presentation = presentation;
        History = presentation.History ?? presentation.EnableHistory(options.History);
        SavedVersion = isModified ? null : presentation.Version;
        _info = new OpenDeckInfo(handle, name, presentation.Version, presentation.Slides.Count, isModified);
    }

    internal DeckHandle Handle { get; }

    /// <summary>Gets the lock of the deck: a presentation is not safe for concurrent use, and a dry run changes it for a moment.</summary>
    internal SemaphoreSlim Gate { get; } = new(1, 1);

    internal Presentation Presentation { get; }

    internal PresentationHistory History { get; }

    /// <summary>Gets the limits for loading, checking and saving.</summary>
    internal ResourceLimits Limits => _options.Limits;

    /// <summary>Gets the entity tag of the deck, which is the one of its views.</summary>
    internal string ETag => VersionGuard.ETagOf(Presentation, Presentation.Version);

    internal bool IsClosed { get; set; }

    internal long? SavedVersion { get; set; }

    /// <summary>Gets the facts as of the last time the deck was released, which can be read without the lock.</summary>
    internal OpenDeckInfo Info => _info;

    /// <summary>Gets how long nobody has used the deck. Waiting for the deck is a use as well.</summary>
    internal TimeSpan IdleTime => _clock.GetElapsedTime(Interlocked.Read(ref _lastUsed));

    internal LayoutMeasurement Measurement => _measurement ??= new LayoutMeasurement();

    internal DeckLinter Linter
    {
        get
        {
            if (_linter is null)
            {
                LintRuleRegistryBuilder builder = new LintRuleRegistryBuilder().AddCore().Add(new RenderingLintModule(Measurement));
                foreach (ILintRuleModule module in _options.LintRules)
                {
                    builder = builder.Add(module);
                }

                _linter = new DeckLinter(builder.Build());
            }

            return _linter;
        }
    }

    internal OperationEngine Engine => _engine ??= new OperationEngine(_options.Operations, null, Linter);

    public void Dispose()
    {
        _measurement?.Dispose();
        if (!_leaveOpen)
        {
            Presentation.Dispose();
        }
    }

    internal void Touch()
    {
        Interlocked.Exchange(ref _lastUsed, _clock.GetTimestamp());
    }

    internal void Refresh()
    {
        Touch();
        _info = _info with { Version = Presentation.Version, SlideCount = Presentation.Slides.Count, IsModified = SavedVersion != Presentation.Version };
    }

    /// <summary>Keeps the refs of the change set that a batch has just recorded, so that its undo can name them.</summary>
    internal void Remember(CommitRefs refs)
    {
        if (History.ChangeSets.Count == 0 || History.ChangeSets[^1].VersionAfter != Presentation.Version)
        {
            return;
        }

        if (_refs.Count >= MaxRemembered)
        {
            var live = new HashSet<long>();
            foreach (ChangeSet set in History.ChangeSets)
            {
                _ = live.Add(set.Id);
            }

            foreach (long id in new List<long>(_refs.Keys))
            {
                if (!live.Contains(id))
                {
                    _ = _refs.Remove(id);
                }
            }
        }

        _refs[History.ChangeSets[^1].Id] = refs;
    }

    /// <summary>Finds out how many changes an undo has to take back to come to a version, or <see langword="null"/> when it does not get there.</summary>
    internal int? CountSince(long version)
    {
        return History.CountSince(version);
    }

    /// <summary>
    /// Lets the caller read the deck as it was before its newest changes. The deck and its version are afterwards as before. Whoever holds <see cref="Gate"/> can call it, so nobody
    /// else sees the deck in that state.
    /// </summary>
    /// <param name="count">How many changes, from <see cref="CountSince"/>.</param>
    /// <param name="read">Reads the deck.</param>
    internal TResult ReadEarlier<TResult>(int count, Func<Presentation, TResult> read)
    {
        return History.ReadEarlier(count, read);
    }

    internal CommitRefs RefsOf(ChangeSet set)
    {
        return _refs.TryGetValue(set.Id, out CommitRefs? refs) ? refs : CommitRefs.WholeDeck;
    }
}

/// <summary>The decks that a call holds the lock of.</summary>
internal readonly struct DeckLease(OpenDeck[] decks) : IDisposable
{
    internal static async ValueTask<DeckLease> TakeAsync(OpenDeck[] decks, CancellationToken cancellationToken)
    {
        // One order for everybody, so that two calls that need the same decks never wait for each other.
        Array.Sort(decks, static (a, b) => string.CompareOrdinal(a.Handle.ToString(), b.Handle.ToString()));
        int taken = 0;
        try
        {
            for (; taken < decks.Length; taken++)
            {
                decks[taken].Touch();
                await decks[taken].Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            }
        }
        catch
        {
            Release(decks.AsSpan(0, taken));
            throw;
        }

        return new DeckLease(decks);
    }

    public void Dispose()
    {
        Release(decks);
    }

    private static void Release(ReadOnlySpan<OpenDeck> decks)
    {
        foreach (OpenDeck deck in decks)
        {
            if (!deck.IsClosed)
            {
                deck.Refresh();
            }

            _ = deck.Gate.Release();
        }
    }
}
