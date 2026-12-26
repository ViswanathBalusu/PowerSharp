// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.AgentInterface;
using PowerSharp.AgentInterface.Builder;
using PowerSharp.AgentInterface.Operations;
using PowerSharp.AgentInterface.Operations.Slides;
using PowerSharp.Formats;
using PowerSharp.Primitives.Blobs;
using PowerSharp.Rendering.Text;

namespace PowerSharp.Ai;

/// <summary>
/// The open decks of one principal, each under a random <see cref="DeckHandle"/> (spec 39 sections 4 and 7.3, FR-AIS-100). The agent tools of
/// <see cref="PowerSharpTools"/> work on a session, and a host can use the same session next to them.
/// </summary>
/// <remarks>
/// <para>
/// The session is safe for concurrent use: the calls on one deck run one after another, and those on different decks at the same time. Every deck has
/// its undo history on. The session opens no file and no connection by itself; the caller gives it streams.
/// </para>
/// <para>
/// Each committed change is published to the subscribers of <see cref="Subscribe"/> (FR-AIS-107). A change that a host makes on a
/// <see cref="Presentation"/> behind the back of the session is not.
/// </para>
/// </remarks>
/// <example>
/// <code>
/// using var session = new PresentationSession();
/// DeckHandle deck = await session.CreateAsync("Plan");
/// IReadOnlyList&lt;AIFunction&gt; tools = PowerSharpTools.Create(new ToolsetOptions { Session = session });
/// </code>
/// </example>
public sealed partial class PresentationSession : IDisposable
{
    private readonly Lock _lock = new();
    private readonly OrderedDictionary<DeckHandle, OpenDeck> _decks = [];
    private readonly CommitPublisher _publisher = new();
    private readonly TimeProvider _clock;
    private readonly ISharedDecks? _shared;
    private Action[] _listObservers = [];
    private int _reserved;
    private bool _disposed;

    /// <summary>Creates a session without decks.</summary>
    /// <param name="options">The settings, or <see langword="null"/> for the defaults.</param>
    /// <exception cref="ArgumentException"><paramref name="options"/> is invalid.</exception>
    public PresentationSession(PresentationSessionOptions? options = null)
        : this(options, TimeProvider.System)
    {
    }

    internal PresentationSession(PresentationSessionOptions? options, TimeProvider clock)
    {
        _clock = clock;
        Options = options ?? PresentationSessionOptions.Default;
        Options.Validate();
    }

    /// <summary>Creates a session that shows the decks of somebody else.</summary>
    internal PresentationSession(PresentationSessionOptions options, ISharedDecks shared)
        : this(options, TimeProvider.System)
    {
        _shared = shared;
    }

    /// <summary>Gets the settings.</summary>
    public PresentationSessionOptions Options { get; }

    /// <summary>Gets the open decks, in the order in which they were opened.</summary>
    /// <returns>The facts of each deck as of the end of the last call on it.</returns>
    /// <exception cref="ObjectDisposedException">The session was disposed.</exception>
    public IReadOnlyList<OpenDeckInfo> GetDecks()
    {
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_shared is null)
            {
                var decks = new OpenDeckInfo[_decks.Count];
                for (int i = 0; i < decks.Length; i++)
                {
                    decks[i] = _decks.GetAt(i).Value.Info;
                }

                return decks;
            }
        }

        return _shared.GetDecks();
    }

    /// <summary>Tells whether a deck is open.</summary>
    /// <param name="deck">The handle.</param>
    /// <returns>Whether the session holds the deck.</returns>
    public bool Contains(DeckHandle deck)
    {
        if (_shared is not null)
        {
            return _shared.Contains(deck);
        }

        lock (_lock)
        {
            return _decks.ContainsKey(deck);
        }
    }

    /// <summary>Opens a deck from a stream. The stream is read to its end and not used after the call.</summary>
    /// <param name="stream">The file.</param>
    /// <param name="name">A name for lists, or <see langword="null"/>.</param>
    /// <param name="options">
    /// How to load, or <see langword="null"/>. The session sets the limits, the history and the source access itself.
    /// </param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The handle.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="stream"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The session holds <see cref="PresentationSessionOptions.MaxOpenDecks"/> decks.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.PowerSharpException">The file cannot be read or exceeds a limit.</exception>
    /// <exception cref="ObjectDisposedException">The session was disposed.</exception>
    public ValueTask<DeckHandle> OpenAsync(Stream stream, string? name = null, LoadOptions? options = null, CancellationToken cancellationToken = default)
    {
        return OpenAsync(DeckHandle.New(), stream, name, options, cancellationToken);
    }

    /// <summary>Opens a deck under a handle that the host gives it. No other deck of the session may have it.</summary>
    internal async ValueTask<DeckHandle> OpenAsync(
        DeckHandle handle, Stream stream, string? name = null, LoadOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(stream);
        options ??= new LoadOptions();
        LoadOptions load = options with
        {
            Limits = Options.Limits,
            EnableHistory = true,
            History = Options.History,
            SourceAccess = options.Blobs.AllowTemporaryFiles ? SourceAccess.CopyToTemp : SourceAccess.LoadIntoMemory,
        };
        using Reservation place = Reserve();
        Presentation presentation = await Presentation.LoadAsync(stream, load, cancellationToken).ConfigureAwait(false);
        return Keep(handle, place, presentation, name, leaveOpen: false, isModified: false);
    }

    /// <summary>Creates a deck.</summary>
    /// <param name="name">A name for lists, or <see langword="null"/>.</param>
    /// <param name="options">How to create it, or <see langword="null"/>. The session turns the history on itself.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The handle.</returns>
    /// <exception cref="InvalidOperationException">The session holds <see cref="PresentationSessionOptions.MaxOpenDecks"/> decks.</exception>
    /// <exception cref="ObjectDisposedException">The session was disposed.</exception>
    public ValueTask<DeckHandle> CreateAsync(string? name = null, CreateOptions? options = null, CancellationToken cancellationToken = default)
    {
        return CreateAsync(DeckHandle.New(), name, options, cancellationToken);
    }

    /// <summary>Creates a deck under a handle that the host gives it. No other deck of the session may have it.</summary>
    internal ValueTask<DeckHandle> CreateAsync(DeckHandle handle, string? name = null, CreateOptions? options = null, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using Reservation place = Reserve();
        var presentation = Presentation.Create((options ?? new CreateOptions()) with { EnableHistory = true, History = Options.History });
        return ValueTask.FromResult(Keep(handle, place, presentation, name, leaveOpen: false, isModified: false));
    }

    /// <summary>Takes a deck that the host has opened. From then on the host changes it only through the session.</summary>
    /// <param name="presentation">The deck. Its history is turned on when it is off.</param>
    /// <param name="name">A name for lists, or <see langword="null"/>.</param>
    /// <param name="leaveOpen">Whether the presentation stays open when the session closes the deck.</param>
    /// <returns>The handle.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="presentation"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The session holds <see cref="PresentationSessionOptions.MaxOpenDecks"/> decks, or holds this one already.</exception>
    /// <exception cref="ObjectDisposedException">The session or the presentation was disposed.</exception>
    public DeckHandle Add(Presentation presentation, string? name = null, bool leaveOpen = false)
    {
        ArgumentNullException.ThrowIfNull(presentation);
        ObjectDisposedException.ThrowIf(presentation.IsDisposed, presentation);
        using Reservation place = Reserve();
        lock (_lock)
        {
            foreach (OpenDeck deck in _decks.Values)
            {
                if (ReferenceEquals(deck.Presentation, presentation))
                {
                    throw new InvalidOperationException("The session holds the presentation already, as " + deck.Handle + ".");
                }
            }
        }

        return Keep(DeckHandle.New(), place, presentation, name, leaveOpen, isModified: false);
    }

    /// <summary>Runs a function that reads a deck, while nobody else uses the deck.</summary>
    /// <typeparam name="TResult">What the function returns.</typeparam>
    /// <param name="deck">The handle.</param>
    /// <param name="read">The function. It must not change the deck, keep it, or call the session for the same deck.</param>
    /// <param name="cancellationToken">Cancels the wait for the deck.</param>
    /// <returns>The result of the function.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="read"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No deck is open under the handle.</exception>
    /// <exception cref="ObjectDisposedException">The session was disposed.</exception>
    public ValueTask<TResult> ReadAsync<TResult>(DeckHandle deck, Func<Presentation, TResult> read, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(read);
        return UseAsync(deck, open => read(open.Presentation), cancellationToken);
    }

    /// <summary>Applies a batch of operations to a deck.</summary>
    /// <param name="deck">The handle.</param>
    /// <param name="request">
    /// The batch. The session gives it the layout services, the resolver and the other decks where the request leaves them open; <c>importSlides</c>
    /// names another deck of the session by its handle.
    /// </param>
    /// <param name="origin">A tag that says who asks, which the notification carries, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancels the batch, which rolls it back.</param>
    /// <returns>The result, also for a batch that is rejected.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No deck is open under the handle.</exception>
    /// <exception cref="ObjectDisposedException">The session was disposed.</exception>
    public async ValueTask<ApplyResult> ApplyAsync(DeckHandle deck, ApplyRequest request, string? origin = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (_shared is not null)
        {
            IReadOnlyDictionary<string, Presentation> readable = await _shared.OpenSourcesAsync(request.Operations, cancellationToken).ConfigureAwait(false);
            using SharedDeckLease lease = await EnterSharedAsync(deck, exclusive: true, cancellationToken).ConfigureAwait(false);
            ApplyOptions given = request.Options;
            var own = new ApplyRequest(
                request.Operations,
                given with
                {
                    Actor = lease.Origin,
                    IfMatchVersion = lease.GuardWith(given.IfMatchVersion),
                    SourceDecks = lease.IsAlone ? readable : given.SourceDecks,
                    Committing = lease.OnCommitting,
                });
            return await lease.Session.ApplyAsync(deck, own, lease.Origin, cancellationToken).ConfigureAwait(false);
        }

        OpenDeck target = Find(deck);
        Dictionary<string, OpenDeck> sources = request.Options.SourceDecks is null ? FindSources(request) : [];
        HashSet<OpenDeck> needed = [target, .. sources.Values];
        ApplyResult result;
        using (await DeckLease.TakeAsync([.. needed], cancellationToken).ConfigureAwait(false))
        {
            ThrowIfClosed(target);
            var presentations = new Dictionary<string, Presentation>(StringComparer.Ordinal);
            foreach ((string handle, OpenDeck source) in sources)
            {
                if (!source.IsClosed)
                {
                    presentations.Add(handle, source.Presentation);
                }
            }

            ApplyOptions options = request.Options;
            options = options with
            {
                Actor = options.Actor ?? origin,
                Layout = ReferenceEquals(options.Layout, LayoutServices.None) ? Options.Layout : options.Layout,
                Resources = options.Resources ?? Options.Resources ?? Options.ImportFiles,
                Secrets = options.Secrets ?? Options.Secrets,
                Certificates = options.Certificates ?? Options.Certificates,
                Timestamps = options.Timestamps ?? Options.Timestamps,
                SourceDecks = options.SourceDecks ?? presentations,
            };
            result = target.Engine.Apply(target.Presentation, request.Operations, options, cancellationToken);
            if (!result.IsDryRun && result.VersionAfter != result.VersionBefore)
            {
                var refs = CommitRefs.Of(result);
                target.Remember(refs);
                _publisher.Enqueue(new SessionCommit(deck, SessionCommitKind.Apply, result.VersionBefore, result.VersionAfter, refs, origin));
            }
        }

        _publisher.Deliver();
        return result;
    }

    /// <summary>Builds a new deck from an outline (spec 38 section 7).</summary>
    /// <param name="outline">The outline.</param>
    /// <param name="template">The open deck to take the masters and layouts of, or <see langword="null"/> for the built-in template or the one of <paramref name="options"/>.</param>
    /// <param name="options">How to build, or <see langword="null"/> for text layout of the rendering package.</param>
    /// <param name="name">A name for lists, or <see langword="null"/> for the title of the outline.</param>
    /// <param name="origin">A tag that says who asks, which the notification carries, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>The handle, or <see langword="null"/> when the outline could not be built, and the report.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="outline"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The session holds <see cref="PresentationSessionOptions.MaxOpenDecks"/> decks.</exception>
    /// <exception cref="KeyNotFoundException">No deck is open under the handle of the template.</exception>
    /// <exception cref="ObjectDisposedException">The session was disposed.</exception>
    public async ValueTask<SessionBuildResult> BuildAsync(
        DeckOutline outline, DeckHandle? template = null, BuildOptions? options = null, string? name = null, string? origin = null, CancellationToken cancellationToken = default)
    {
        if (_shared?.BuildTarget is { } target)
        {
            return await RebuildAsync(target, outline, options, null, cancellationToken).ConfigureAwait(false);
        }

        using Reservation place = Reserve();
        DeckBuildResult built = await BuildCoreAsync(outline, template, options, cancellationToken).ConfigureAwait(false);
        if (built.Presentation is not { } presentation)
        {
            return new SessionBuildResult(null, built.Report);
        }

        var slides = new List<ElementRef>();
        foreach (Slide slide in presentation.Slides)
        {
            slides.Add(ElementRef.Of(slide));
        }

        long version = presentation.Version;
        DeckHandle handle = Keep(
            DeckHandle.New(),
            place,
            presentation,
            name ?? outline.Title,
            leaveOpen: false,
            isModified: true,
            opened => _publisher.Enqueue(new SessionCommit(opened, SessionCommitKind.Build, 0, version, CommitRefs.OfCreated(slides), origin)));
        return new SessionBuildResult(handle, built.Report);
    }

    /// <summary>Gets the deck that a build goes into, or <see langword="null"/> when a build makes a new deck.</summary>
    internal DeckHandle? BuildTarget => _shared?.BuildTarget;

    /// <summary>Gets the version of a deck, and whether a change that the caller planned from what it saw last can still be made.</summary>
    internal async ValueTask<(long Version, bool IsCurrent)> CheckVersionAsync(DeckHandle deck, CancellationToken cancellationToken)
    {
        if (_shared is null)
        {
            return (await ReadAsync(deck, static presentation => presentation.Version, cancellationToken).ConfigureAwait(false), true);
        }

        using SharedDeckLease lease = await EnterSharedAsync(deck, exclusive: false, cancellationToken).ConfigureAwait(false);
        long version = await lease.Session.ReadAsync(deck, static presentation => presentation.Version, cancellationToken).ConfigureAwait(false);
        return (version, lease.RequiredVersion is not { } required || required == version);
    }

    /// <summary>Builds an outline into an open deck, in the place of its slides, as one change that can be undone.</summary>
    /// <param name="deck">The handle.</param>
    /// <param name="outline">The outline.</param>
    /// <param name="options">How to build, or <see langword="null"/>.</param>
    /// <param name="ifVersion">The version that the deck must have, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancels the build, which leaves the deck as it was.</param>
    /// <returns>The handle and the report. Without a handle the deck is as it was.</returns>
    internal async ValueTask<SessionBuildResult> RebuildAsync(
        DeckHandle deck, DeckOutline outline, BuildOptions? options, long? ifVersion, CancellationToken cancellationToken)
    {
        using SharedDeckLease lease = await EnterSharedAsync(deck, exclusive: true, cancellationToken).ConfigureAwait(false);
        return await lease.Session.RebuildCoreAsync(deck, outline, options, lease.GuardWith(ifVersion), ApplyOptions.Default with { Actor = lease.Origin, Committing = lease.OnCommitting }, cancellationToken).ConfigureAwait(false);
    }

    private async ValueTask<SessionBuildResult> RebuildCoreAsync(
        DeckHandle deck, DeckOutline outline, BuildOptions? options, long? ifVersion, ApplyOptions apply, CancellationToken cancellationToken)
    {
        BuildOptions build = options ?? new BuildOptions { Layout = Options.Layout, Capacity = new LayoutCapacityEstimator() };
        SessionBuildResult built;
        OpenDeck target = Find(deck);
        using (await DeckLease.TakeAsync([target], cancellationToken).ConfigureAwait(false))
        {
            ThrowIfClosed(target);
            long version = target.Presentation.Version;
            if (ifVersion is { } expected && expected != version)
            {
                return new SessionBuildResult(null, new BuildReport()) { StaleVersion = version };
            }

            (BuildReport report, ApplyResult? result) = DeckBuilder.Rebuild(target.Presentation, outline, build, apply, cancellationToken);
            if (result is { Succeeded: true })
            {
                var refs = CommitRefs.Of(result);
                target.Remember(refs);
                _publisher.Enqueue(new SessionCommit(deck, SessionCommitKind.Apply, result.VersionBefore, result.VersionAfter, refs, apply.Actor));
                built = new SessionBuildResult(deck, report);
            }
            else
            {
                built = new SessionBuildResult(null, report);
            }
        }

        _publisher.Deliver();
        return built;
    }

    /// <summary>Takes the newest change of a deck back.</summary>
    /// <param name="deck">The handle.</param>
    /// <param name="origin">A tag that says who asks, which the notification carries, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancels the wait for the deck.</param>
    /// <returns>The change set that was undone, or <see langword="null"/> when there is none.</returns>
    /// <exception cref="KeyNotFoundException">No deck is open under the handle.</exception>
    /// <exception cref="InvalidOperationException">The newest change cannot be undone.</exception>
    /// <exception cref="ObjectDisposedException">The session was disposed.</exception>
    public ValueTask<ChangeSet?> UndoAsync(DeckHandle deck, string? origin = null, CancellationToken cancellationToken = default)
    {
        return ReplayOneAsync(deck, isUndo: true, origin, cancellationToken);
    }

    /// <summary>Makes the change again that was taken back last.</summary>
    /// <param name="deck">The handle.</param>
    /// <param name="origin">A tag that says who asks, which the notification carries, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancels the wait for the deck.</param>
    /// <returns>The change set that was made again, or <see langword="null"/> when there is none.</returns>
    /// <exception cref="KeyNotFoundException">No deck is open under the handle.</exception>
    /// <exception cref="InvalidOperationException">The change cannot be made again.</exception>
    /// <exception cref="ObjectDisposedException">The session was disposed.</exception>
    public ValueTask<ChangeSet?> RedoAsync(DeckHandle deck, string? origin = null, CancellationToken cancellationToken = default)
    {
        return ReplayOneAsync(deck, isUndo: false, origin, cancellationToken);
    }

    /// <summary>Saves a deck to a stream, which stays open. When it fails, the stream can hold a part of the file.</summary>
    /// <param name="deck">The handle.</param>
    /// <param name="destination">Where to write.</param>
    /// <param name="format">The format.</param>
    /// <param name="options">How to save, or <see langword="null"/>. The session gives the layout services where the options leave them open.</param>
    /// <param name="origin">A tag that says who asks, which the notification carries, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancels the call.</param>
    /// <returns>A task that ends when the deck is written.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="destination"/> is <see langword="null"/>.</exception>
    /// <exception cref="KeyNotFoundException">No deck is open under the handle.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.PowerSharpException">The deck cannot be saved in the format.</exception>
    /// <exception cref="ObjectDisposedException">The session was disposed.</exception>
    public async ValueTask SaveAsync(
        DeckHandle deck, Stream destination, DocumentFormat format, SaveOptions? options = null, string? origin = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        if (_shared is not null)
        {
            using SharedDeckLease lease = await EnterSharedAsync(deck, exclusive: false, cancellationToken).ConfigureAwait(false);
            await lease.Session.SaveAsync(deck, destination, format, options, lease.Origin, cancellationToken).ConfigureAwait(false);
            return;
        }

        OpenDeck target = Find(deck);
        using (await DeckLease.TakeAsync([target], cancellationToken).ConfigureAwait(false))
        {
            ThrowIfClosed(target);
            SaveOptions save = options ?? new SaveOptions { Limits = Options.Limits };
            if (ReferenceEquals(save.Layout, LayoutServices.None))
            {
                save = save with { Layout = Options.Layout };
            }

            long before = target.Presentation.Version;
            await target.Presentation.SaveAsync(destination, format, save, cancellationToken).ConfigureAwait(false);
            target.SavedVersion = target.Presentation.Version;
            _publisher.Enqueue(new SessionCommit(deck, SessionCommitKind.Save, before, target.Presentation.Version, CommitRefs.None, origin));
        }

        _publisher.Deliver();
    }

    /// <summary>Closes a deck. What was not saved is lost.</summary>
    /// <param name="deck">The handle, which leads nowhere afterwards.</param>
    /// <param name="origin">A tag that says who asks, which the notification carries, or <see langword="null"/>.</param>
    /// <param name="cancellationToken">Cancels the wait for the deck.</param>
    /// <returns>Whether the deck was open.</returns>
    public async ValueTask<bool> CloseAsync(DeckHandle deck, string? origin = null, CancellationToken cancellationToken = default)
    {
        ThrowIfShared();
        OpenDeck? target;
        lock (_lock)
        {
            _ = _decks.TryGetValue(deck, out target);
        }

        if (target is null)
        {
            return false;
        }

        using (await DeckLease.TakeAsync([target], cancellationToken).ConfigureAwait(false))
        {
            if (!Release(target, origin))
            {
                return false;
            }
        }

        AfterClose();
        return true;
    }

    /// <summary>Has a function called after every committed change of a deck of the session (FR-AIS-107): a batch, a build, an undo, a redo, a save and a close.</summary>
    /// <remarks>
    /// The calls come one after another, in the order of <see cref="SessionCommit.Sequence"/>, on the thread of a caller that made a change, and before the
    /// call that made the change returns. A dry run and a batch that is rejected are not published. An exception of the function is ignored. The function
    /// may use the session, but must not wait for another thread that does.
    /// </remarks>
    /// <param name="observer">The function.</param>
    /// <returns>What ends the subscription when it is disposed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="observer"/> is <see langword="null"/>.</exception>
    public IDisposable Subscribe(Action<SessionCommit> observer)
    {
        ArgumentNullException.ThrowIfNull(observer);
        return _publisher.Subscribe(observer);
    }

    /// <summary>Has a function called after a deck was opened, created, added, built or closed, so that lists of the open decks can be read again.</summary>
    /// <param name="observer">The function. An exception that it throws is ignored.</param>
    /// <returns>What ends the subscription when it is disposed.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="observer"/> is <see langword="null"/>.</exception>
    public IDisposable SubscribeToDeckList(Action observer)
    {
        ArgumentNullException.ThrowIfNull(observer);
        // A delegate of its own, so that the same function can subscribe twice and leave once.
        Action entry = () => observer();
        lock (_lock)
        {
            _listObservers = [.. _listObservers, entry];
        }

        return new Unsubscriber(this, entry);
    }

    /// <summary>Closes every deck, after the calls that use it have ended.</summary>
    public void Dispose()
    {
        OpenDeck[] decks;
        lock (_lock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            decks = [.. _decks.Values];
        }

        foreach (OpenDeck deck in decks)
        {
            deck.Gate.Wait();
            try
            {
                _ = Release(deck, origin: null);
            }
            finally
            {
                _ = deck.Gate.Release();
            }
        }

        AfterClose();
    }

    /// <summary>Closes the decks that nobody used for a time. A deck that a call works on, or waits for, is in use.</summary>
    internal void CloseIdle(TimeSpan idle)
    {
        OpenDeck[] decks;
        lock (_lock)
        {
            decks = [.. _decks.Values];
        }

        bool closed = false;
        foreach (OpenDeck deck in decks)
        {
            if (deck.IdleTime < idle || !deck.Gate.Wait(0))
            {
                continue;
            }

            try
            {
                closed |= deck.IdleTime >= idle && Release(deck, origin: null);
            }
            finally
            {
                _ = deck.Gate.Release();
            }
        }

        if (closed)
        {
            AfterClose();
        }
    }

    /// <summary>
    /// Runs a function on a deck while its lock is held, on the calling thread, which waits for the lock. It is for the observers of <see cref="Subscribe"/>,
    /// which cannot await: whoever has the lock of a deck never waits for a notification.
    /// </summary>
    internal TResult Use<TResult>(DeckHandle deck, Func<OpenDeck, TResult> use)
    {
        OpenDeck open = Find(deck);
        open.Gate.Wait();
        try
        {
            ThrowIfClosed(open);
            return use(open);
        }
        finally
        {
            _ = open.Gate.Release();
        }
    }

    /// <summary>Runs an asynchronous function on a deck while its lock is held: until it ends, nobody changes the deck.</summary>
    internal async ValueTask<TResult> UseWhileAsync<TResult>(DeckHandle deck, Func<OpenDeck, ValueTask<TResult>> use, CancellationToken cancellationToken)
    {
        if (_shared is not null)
        {
            using SharedDeckLease lease = await EnterSharedAsync(deck, exclusive: false, cancellationToken).ConfigureAwait(false);
            return await lease.Session.UseWhileAsync(deck, use, cancellationToken).ConfigureAwait(false);
        }

        OpenDeck open = Find(deck);
        using (await DeckLease.TakeAsync([open], cancellationToken).ConfigureAwait(false))
        {
            ThrowIfClosed(open);
            return await use(open).ConfigureAwait(false);
        }
    }

    /// <summary>Runs a function on a deck while its lock is held.</summary>
    internal async ValueTask<TResult> UseAsync<TResult>(DeckHandle deck, Func<OpenDeck, TResult> use, CancellationToken cancellationToken)
    {
        if (_shared is not null)
        {
            using SharedDeckLease lease = await EnterSharedAsync(deck, exclusive: false, cancellationToken).ConfigureAwait(false);
            return await lease.Session.UseAsync(deck, use, cancellationToken).ConfigureAwait(false);
        }

        OpenDeck open = Find(deck);
        using (await DeckLease.TakeAsync([open], cancellationToken).ConfigureAwait(false))
        {
            ThrowIfClosed(open);
            return use(open);
        }
    }

    /// <summary>Builds a deck without keeping it: the dry run of a build.</summary>
    internal async ValueTask<DeckBuildResult> BuildCoreAsync(DeckOutline outline, DeckHandle? template, BuildOptions? options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(outline);
        BuildOptions build = options ?? new BuildOptions { Layout = Options.Layout, Capacity = new LayoutCapacityEstimator() };
        return template is { } handle
            ? await UseAsync(handle, deck => DeckBuilder.Build(outline, build with { Template = deck.Presentation }, cancellationToken), cancellationToken).ConfigureAwait(false)
            : DeckBuilder.Build(outline, build, cancellationToken);
    }

    private static void ThrowIfClosed(OpenDeck deck)
    {
        if (deck.IsClosed)
        {
            throw NotOpen(deck.Handle);
        }
    }

    private static DeckNotOpenException NotOpen(DeckHandle deck)
    {
        return new DeckNotOpenException(deck);
    }

    /// <summary>Undoes or redoes up to a number of change sets while the deck is locked once, and publishes each.</summary>
    /// <param name="deck">The handle.</param>
    /// <param name="isUndo">Whether to undo.</param>
    /// <param name="count">The most change sets.</param>
    /// <param name="ifVersion">The version that the deck must have, or <see langword="null"/>.</param>
    /// <param name="origin">The origin tag.</param>
    /// <param name="cancellationToken">Cancels the wait for the deck.</param>
    /// <returns>The change sets with the version of the deck before and after, or <see langword="null"/> for the sets when the deck has another version.</returns>
    internal async ValueTask<(List<ChangeSet>? Sets, long Before, long After)> ReplayAsync(
        DeckHandle deck, bool isUndo, int count, long? ifVersion, string? origin, CancellationToken cancellationToken)
    {
        if (_shared is not null)
        {
            using SharedDeckLease lease = await EnterSharedAsync(deck, exclusive: true, cancellationToken).ConfigureAwait(false);
            return await lease.Session.ReplayAsync(deck, isUndo, count, lease.GuardWith(ifVersion), lease.Origin, cancellationToken).ConfigureAwait(false);
        }

        try
        {
            return await UseAsync(
                deck,
                open =>
                {
                    long start = open.Presentation.Version;
                    if (ifVersion is { } expected && expected != start)
                    {
                        return (null, start, start);
                    }

                    var sets = new List<ChangeSet>();
                    while (sets.Count < count)
                    {
                        long before = open.Presentation.Version;
                        if ((isUndo ? open.History.Undo() : open.History.Redo()) is not { } set)
                        {
                            break;
                        }

                        sets.Add(set);
                        CommitRefs refs = open.RefsOf(set);
                        _publisher.Enqueue(
                            new SessionCommit(
                                deck,
                                isUndo ? SessionCommitKind.Undo : SessionCommitKind.Redo,
                                before,
                                open.Presentation.Version,
                                isUndo ? refs.Reversed : refs,
                                origin));
                    }

                    return ((List<ChangeSet>?)sets, start, open.Presentation.Version);
                },
                cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _publisher.Deliver();
        }
    }

    private async ValueTask<ChangeSet?> ReplayOneAsync(DeckHandle deck, bool isUndo, string? origin, CancellationToken cancellationToken)
    {
        (List<ChangeSet>? sets, _, _) = await ReplayAsync(deck, isUndo, 1, null, origin, cancellationToken).ConfigureAwait(false);
        if (sets is null)
        {
            throw new InvalidOperationException("The deck has changed since the caller saw it.");
        }

        return sets.Count == 0 ? null : sets[0];
    }

    /// <summary>Publishes a change that was made in the session that holds the deck.</summary>
    internal void Forward(SessionCommit commit)
    {
        _publisher.Enqueue(commit);
        _publisher.Deliver();
    }

    /// <summary>Tells the subscribers that there are other decks now.</summary>
    internal void TellListChanged()
    {
        NotifyListObservers();
    }

    private ValueTask<SharedDeckLease> EnterSharedAsync(DeckHandle deck, bool exclusive, CancellationToken cancellationToken)
    {
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
        }

        return _shared!.EnterAsync(deck, exclusive, cancellationToken);
    }

    private void ThrowIfShared()
    {
        if (_shared is not null)
        {
            throw new HostOwnsDecksException();
        }
    }

    private OpenDeck Find(DeckHandle deck)
    {
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            return _decks.TryGetValue(deck, out OpenDeck? open) ? open : throw NotOpen(deck);
        }
    }

    // The decks of the session that the batch copies slides from. A handle that is not open stays out; the engine reports it at its place.
    private Dictionary<string, OpenDeck> FindSources(ApplyRequest request)
    {
        var sources = new Dictionary<string, OpenDeck>(StringComparer.Ordinal);
        lock (_lock)
        {
            foreach (DeckOperation operation in request.Operations)
            {
                if (operation is ImportSlidesOperation { Source.Handle: { } text }
                    && DeckHandle.TryParse(text, out DeckHandle handle)
                    && _decks.TryGetValue(handle, out OpenDeck? deck))
                {
                    sources[text] = deck;
                }
            }
        }

        return sources;
    }

    private Reservation Reserve()
    {
        ThrowIfShared();
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_decks.Count + _reserved >= Options.MaxOpenDecks)
            {
                throw new TooManyDecksException(Options.MaxOpenDecks);
            }

            _reserved++;
            return new Reservation(this);
        }
    }

    private DeckHandle Keep(
        DeckHandle handle, Reservation place, Presentation presentation, string? name, bool leaveOpen, bool isModified, Action<DeckHandle>? commit = null)
    {
        OpenDeck? deck = null;
        try
        {
            deck = new OpenDeck(handle, name, presentation, leaveOpen, isModified, Options, _clock);
            lock (_lock)
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                place.Use();
                _decks.Add(handle, deck);
                commit?.Invoke(handle);
            }
        }
        catch
        {
            if (deck is not null)
            {
                deck.Dispose();
            }
            else if (!leaveOpen)
            {
                presentation.Dispose();
            }

            throw;
        }

        _publisher.Deliver();
        NotifyListObservers();
        return handle;
    }

    // The caller holds the lock of the deck.
    private bool Release(OpenDeck deck, string? origin)
    {
        if (deck.IsClosed)
        {
            return false;
        }

        deck.IsClosed = true;
        long version = deck.Presentation.IsDisposed ? deck.Info.Version : deck.Presentation.Version;
        lock (_lock)
        {
            _ = _decks.Remove(deck.Handle);
        }

        deck.Dispose();
        _publisher.Enqueue(new SessionCommit(deck.Handle, SessionCommitKind.Close, version, version, CommitRefs.None, origin));
        return true;
    }

    private void AfterClose()
    {
        _publisher.Deliver();
        NotifyListObservers();
    }

    private void NotifyListObservers()
    {
        Action[] observers;
        lock (_lock)
        {
            observers = _listObservers;
        }

        foreach (Action observer in observers)
        {
            try
            {
                observer();
            }
            catch (Exception)
            {
                // The list has changed, whatever an observer makes of it.
            }
        }
    }

    // A place among the open decks, taken before a file is read so that concurrent calls cannot exceed the limit together.
    private sealed class Reservation(PresentationSession owner) : IDisposable
    {
        private bool _ended;

        public void Dispose()
        {
            lock (owner._lock)
            {
                Use();
            }
        }

        // The caller holds the lock of the session.
        internal void Use()
        {
            if (!_ended)
            {
                _ended = true;
                owner._reserved--;
            }
        }
    }

    private sealed class Unsubscriber(PresentationSession owner, Action entry) : IDisposable
    {
        public void Dispose()
        {
            lock (owner._lock)
            {
                owner._listObservers = Array.FindAll(owner._listObservers, item => !ReferenceEquals(item, entry));
            }
        }
    }
}

/// <summary>The result of <see cref="PresentationSession.BuildAsync"/>.</summary>
/// <param name="Deck">The handle of the new deck, or <see langword="null"/> when the outline could not be built.</param>
/// <param name="Report">What was built, and what was wrong with the outline.</param>
public sealed record SessionBuildResult(DeckHandle? Deck, BuildReport Report)
{
    /// <summary>Gets the version that the deck has when it was not the one that it had to have, or <see langword="null"/>. Nothing was built then.</summary>
    internal long? StaleVersion { get; init; }
}

/// <summary>The session has no room for another deck; the tools tell the model the limit.</summary>
internal sealed class TooManyDecksException(int limit)
    : InvalidOperationException("The session holds " + limit.ToString(CultureInfo.InvariantCulture) + " open decks, which is the most that MaxOpenDecks allows. Close one first.")
{
    internal int Limit { get; } = limit;
}

/// <summary>The decks belong to a host, which alone makes and closes them.</summary>
internal sealed class HostOwnsDecksException()
    : InvalidOperationException("The host of this session makes and closes its decks. The session itself neither opens, creates, builds nor closes one.");

/// <summary>No deck is open under a handle. The handle is not known to belong to anybody, which the message must not suggest either.</summary>
internal sealed class DeckNotOpenException(DeckHandle deck) : KeyNotFoundException("No deck is open under the handle '" + deck + "'.")
{
    internal DeckHandle Deck { get; } = deck;
}
