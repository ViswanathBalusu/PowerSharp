// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Threading;

namespace PowerSharp.Mcp.Transports;

/// <summary>Counts what each principal has running, so that one of them cannot take the whole server.</summary>
internal sealed class PrincipalGate(int maxCalls, int maxSubscriptions)
{
    private readonly Lock _lock = new();
    private readonly Dictionary<(string Principal, bool IsSubscription), int> _running = [];

    /// <summary>Takes a place.</summary>
    /// <returns>The place, which ends when it is disposed, or <see langword="null"/> when the principal has too many.</returns>
    internal IDisposable? TryEnter(string principal, bool isSubscription)
    {
        (string, bool) key = (principal, isSubscription);
        lock (_lock)
        {
            int running = _running.GetValueOrDefault(key);
            if (running >= (isSubscription ? maxSubscriptions : maxCalls))
            {
                return null;
            }

            _running[key] = running + 1;
        }

        return new Place(this, key);
    }

    private void Leave((string, bool) key)
    {
        lock (_lock)
        {
            if (--_running[key] == 0)
            {
                _ = _running.Remove(key);
            }
        }
    }

    private sealed class Place(PrincipalGate gate, (string, bool) key) : IDisposable
    {
        private int _left;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _left, 1) == 0)
            {
                gate.Leave(key);
            }
        }
    }
}
