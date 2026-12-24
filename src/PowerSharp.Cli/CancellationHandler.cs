// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace PowerSharp.Cli;

/// <summary>
/// Turns Ctrl+C, the end of the session and <c>--timeout</c> into the token that every command gets (FR-LOW-156), so that the command deletes what it began and the program ends
/// with its own exit code. A second Ctrl+C ends the program at once.
/// </summary>
internal sealed class CancellationHandler : IDisposable
{
    private readonly CancellationTokenSource _source = new();
    private readonly List<PosixSignalRegistration> _signals = [];
    private int _cancelled;
    private int _timedOut;
    private Timer? _timer;

    /// <summary>Gets the token.</summary>
    public CancellationToken Token => _source.Token;

    /// <summary>Gets a value indicating whether the time ran out, and not the user cancelled.</summary>
    public bool IsTimeout => Volatile.Read(ref _timedOut) != 0;

    /// <summary>Listens to the signals of the process.</summary>
    public void Listen()
    {
        foreach (PosixSignal signal in new[] { PosixSignal.SIGINT, PosixSignal.SIGTERM, PosixSignal.SIGHUP })
        {
            _signals.Add(PosixSignalRegistration.Create(signal, context => context.Cancel = Signal()));
        }
    }

    /// <summary>Starts the time of the command.</summary>
    public void Start(TimeSpan timeout)
    {
        _timer = new Timer(
            _ =>
            {
                if (Interlocked.Exchange(ref _cancelled, 1) == 0)
                {
                    Volatile.Write(ref _timedOut, 1);
                    Cancel();
                }
            },
            null,
            timeout,
            Timeout.InfiniteTimeSpan);
    }

    /// <summary>Handles a signal.</summary>
    /// <returns>Whether the program goes on to clean up; <see langword="false"/> for the second signal, which ends it.</returns>
    public bool Signal()
    {
        if (Interlocked.Exchange(ref _cancelled, 1) != 0)
        {
            return false;
        }

        Cancel();
        return true;
    }

    public void Dispose()
    {
        foreach (PosixSignalRegistration signal in _signals)
        {
            signal.Dispose();
        }

        _timer?.Dispose();
        _source.Dispose();
    }

    private void Cancel()
    {
        try
        {
            _source.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // The command ended at the same time.
        }
    }
}
