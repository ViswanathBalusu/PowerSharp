// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace PowerSharp.Agents.A2A;

/// <summary>Reads the events of a run. Whoever stops reading leaves the run alone: over A2A it goes on without a client (FR-AGT-256).</summary>
internal sealed class EventReader : IAsyncDisposable
{
    private readonly CancellationTokenSource _stop;
    private readonly IAsyncEnumerator<AgentEvent> _events;
    private Task<bool>? _next;

    /// <summary>Makes the reader.</summary>
    /// <param name="open">Opens the events, with the token that ends them.</param>
    /// <param name="cancellationToken">Ends them as well.</param>
    internal EventReader(Func<CancellationToken, IAsyncEnumerable<AgentEvent>> open, CancellationToken cancellationToken)
    {
        _stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        _events = open(_stop.Token).GetAsyncEnumerator(_stop.Token);
    }

    /// <summary>Gets the present event.</summary>
    internal AgentEvent Current => _events.Current;

    /// <summary>Asks for the next event. The one before must have come.</summary>
    internal Task<bool> MoveNextAsync()
    {
        return _next = _events.MoveNextAsync().AsTask();
    }

    public async ValueTask DisposeAsync()
    {
        // The enumeration of the host can only end when nobody waits for its next event.
        await _stop.CancelAsync().ConfigureAwait(false);
        if (_next is not null)
        {
            await ((Task)_next).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }

        await _events.DisposeAsync().ConfigureAwait(false);
        _stop.Dispose();
    }
}
