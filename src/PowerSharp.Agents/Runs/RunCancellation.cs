// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Threading;

namespace PowerSharp.Agents;

/// <summary>Why a run has to stop before the agent is finished.</summary>
internal enum RunStop
{
    /// <summary>It goes on.</summary>
    None = 0,

    /// <summary>Somebody cancelled it, or nobody listens any more.</summary>
    Cancelled = 1,

    /// <summary>Its time is up.</summary>
    OutOfTime = 2,

    /// <summary>It has ended. Nothing stops it any more.</summary>
    Ended = 3,

    /// <summary>The sign-in under which it worked is over.</summary>
    SignedOut = 4,
}

/// <summary>
/// Stops a run (FR-AGT-098). The first reason counts. The token reaches the chat client and the tool in progress; the operations engine takes a batch back that it is
/// in the middle of. Whoever stops a run does not run any of its code.
/// </summary>
internal sealed class RunCancellation : IDisposable
{
    private readonly CancellationTokenSource _source = new();
    private readonly Action<string>? _hook;
    private int _reason;

    /// <param name="hook">Is called at each point where the run can be stopped, for tests; or <see langword="null"/>.</param>
    internal RunCancellation(Action<string>? hook)
    {
        _hook = hook;
        Token = _source.Token;
    }

    internal CancellationToken Token { get; }

    internal RunStop Reason => (RunStop)Volatile.Read(ref _reason);

    internal void Stop(RunStop reason)
    {
        if (Interlocked.CompareExchange(ref _reason, (int)reason, (int)RunStop.None) == (int)RunStop.None)
        {
            // The token is cancelled when the call returns; what waits for it goes on elsewhere.
            _ = _source.CancelAsync();
        }
    }

    /// <summary>Marks a point where the run can be stopped, and stops there.</summary>
    /// <exception cref="OperationCanceledException">The run has to stop.</exception>
    internal void Checkpoint(string point)
    {
        _hook?.Invoke(point);
        Token.ThrowIfCancellationRequested();
    }

    public void Dispose()
    {
        // A source that somebody is just cancelling is left alone: it holds nothing but memory.
        if (Interlocked.CompareExchange(ref _reason, (int)RunStop.Ended, (int)RunStop.None) == (int)RunStop.None)
        {
            _source.Dispose();
        }
    }
}
