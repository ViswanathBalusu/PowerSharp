// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using PowerSharp.Ai;

namespace PowerSharp.Mcp.Sandbox;

/// <summary>
/// The sessions of the principals (FR-AIS-108, FR-AIS-132): those of the provider of the host, or sessions that the server keeps itself. A principal gets
/// its own session and no other, whatever the connection, and in the sessions of the server a deck that nobody used for the idle time is closed.
/// </summary>
/// <remarks>The sessions of the host live by the rules of the host: the server neither closes their decks nor disposes them.</remarks>
internal sealed class SessionManager : IDisposable
{
    private static readonly TimeSpan s_longestPeriod = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan s_shortestPeriod = TimeSpan.FromSeconds(1);

    private readonly Lock _lock = new();
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);
    private readonly ConditionalWeakTable<PresentationSession, string> _ids = [];
    private readonly IPresentationSessionProvider? _provider;
    private readonly PresentationSessionOptions _options;
    private readonly TimeSpan _idle;
    private readonly TimeProvider _clock;
    private readonly SandboxProvider? _sandboxes;
    private readonly ITimer? _timer;
    private bool _disposed;

    internal SessionManager(IPresentationSessionProvider? provider, PresentationSessionOptions options, TimeSpan idle, TimeProvider clock, SandboxProvider? sandboxes = null)
    {
        _provider = provider;
        _options = options;
        _idle = idle;
        _clock = clock;
        _sandboxes = sandboxes;
        if (provider is null && idle != Timeout.InfiniteTimeSpan)
        {
            // A call looks for idle decks as well, so the timer only decides when the memory comes back.
            var period = TimeSpan.FromTicks(Math.Clamp(idle.Ticks / 4, s_shortestPeriod.Ticks, s_longestPeriod.Ticks));
            _timer = clock.CreateTimer(static state => ((SessionManager)state!).CloseIdle(), this, period, period);
        }
    }

    /// <summary>Gets the number of principals that the server keeps a session for.</summary>
    internal int Count
    {
        get
        {
            lock (_lock)
            {
                return _entries.Count;
            }
        }
    }

    public void Dispose()
    {
        Entry[] entries;
        lock (_lock)
        {
            _disposed = true;
            entries = [.. _entries.Values];
            _entries.Clear();
        }

        _timer?.Dispose();
        foreach (Entry entry in entries)
        {
            entry.Session.Dispose();
        }
    }

    /// <summary>Gives the session of a principal. The session stays until the lease ends, even when it has no deck.</summary>
    internal async ValueTask<SessionLease> AcquireAsync(string principal, CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrEmpty(principal);
        cancellationToken.ThrowIfCancellationRequested();
        if (_provider is not null)
        {
            PresentationSession session = await _provider.GetSessionAsync(principal, cancellationToken).ConfigureAwait(false);
            return new SessionLease(session, IdOf(session), null);
        }

        CloseIdle();
        lock (_lock)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (!_entries.TryGetValue(principal, out Entry? entry))
            {
                entry = new Entry(new PresentationSession(OptionsOf(principal), _clock));
                _entries.Add(principal, entry);
            }

            entry.Users++;
            return new SessionLease(entry.Session, IdOf(entry.Session), () => Return(entry));
        }
    }

    // The files of the import operations are those that the principal may open, unless the host reads files itself.
    private PresentationSessionOptions OptionsOf(string principal)
    {
        return _sandboxes is not null ? _options with { ImportFiles = new SandboxImportResolver(_sandboxes, principal) } : _options;
    }

    /// <summary>Closes the idle decks, and forgets the principals that have no deck and no call for as long.</summary>
    internal void CloseIdle()
    {
        if (_idle == Timeout.InfiniteTimeSpan)
        {
            return;
        }

        Entry[] entries;
        lock (_lock)
        {
            entries = [.. _entries.Values];
        }

        foreach (Entry entry in entries)
        {
            entry.Session.CloseIdle(_idle);
        }

        var forgotten = new List<PresentationSession>();
        lock (_lock)
        {
            foreach ((string principal, Entry entry) in _entries.ToArray())
            {
                if (entry.Users == 0 && _clock.GetElapsedTime(entry.LastUsed) >= _idle && entry.Session.GetDecks().Count == 0)
                {
                    _ = _entries.Remove(principal);
                    forgotten.Add(entry.Session);
                }
            }
        }

        foreach (PresentationSession session in forgotten)
        {
            session.Dispose();
        }
    }

    // A name for the session in the audit log, which says nothing about the principal and opens nothing.
    private string IdOf(PresentationSession session)
    {
        return _ids.GetValue(session, static _ => RandomNumberGenerator.GetHexString(32, lowercase: true));
    }

    private void Return(Entry entry)
    {
        lock (_lock)
        {
            entry.Users--;
            entry.LastUsed = _clock.GetTimestamp();
        }
    }

    // Used only under the lock.
    private sealed class Entry(PresentationSession session)
    {
        internal PresentationSession Session { get; } = session;

        internal int Users { get; set; }

        internal long LastUsed { get; set; }
    }
}

/// <summary>A session in use.</summary>
internal sealed class SessionLease(PresentationSession session, string id, Action? release) : IDisposable
{
    private Action? _release = release;

    internal PresentationSession Session { get; } = session;

    /// <summary>Gets the random name of the session for the audit log.</summary>
    internal string Id { get; } = id;

    public void Dispose()
    {
        Interlocked.Exchange(ref _release, null)?.Invoke();
    }
}
