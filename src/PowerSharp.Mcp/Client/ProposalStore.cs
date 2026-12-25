// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;

namespace PowerSharp.Mcp.Client;

/// <summary>
/// Keeps what a model has made while a person decides about it (FR-AIS-114, FR-AIS-161). The call that asked has ended, and the one with the answer goes on with exactly this and not
/// with a new answer of the model. It lives as long as a request state, belongs to one principal, is given back once, and never leaves the server: the client gets an ID that nobody
/// can guess, inside the protected state.
/// </summary>
internal sealed class ProposalStore(TimeProvider clock)
{
    /// <summary>The number of open proposals that a principal can have. The oldest one gives way.</summary>
    internal const int MaxPerPrincipal = 8;

    /// <summary>The number of open proposals of all principals.</summary>
    internal const int MaxAll = 256;

    private readonly Lock _lock = new();
    private readonly List<Entry> _entries = [];

    /// <summary>Gets the number of proposals that are kept.</summary>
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

    internal string Keep(string principal, object proposal)
    {
        string id = RandomNumberGenerator.GetHexString(32, lowercase: true);
        lock (_lock)
        {
            RemoveOld();
            if (_entries.Count(entry => entry.Principal == principal) >= MaxPerPrincipal)
            {
                _entries.RemoveAt(_entries.FindIndex(entry => entry.Principal == principal));
            }
            else if (_entries.Count >= MaxAll)
            {
                // Whoever has the most gives way, so that one principal cannot push out the others.
                string most = _entries.GroupBy(static entry => entry.Principal, StringComparer.Ordinal).MaxBy(static group => group.Count())!.Key;
                _entries.RemoveAt(_entries.FindIndex(entry => entry.Principal == most));
            }

            _entries.Add(new Entry(id, principal, clock.GetUtcNow() + RequestStateProtector.Lifetime, proposal));
        }

        return id;
    }

    /// <summary>Gives a proposal back, which is then forgotten.</summary>
    /// <returns>The proposal, or <see langword="null"/> when the principal has none with the ID any more.</returns>
    internal object? Take(string principal, string id)
    {
        lock (_lock)
        {
            RemoveOld();
            int index = _entries.FindIndex(entry => entry.Id == id && entry.Principal == principal);
            if (index < 0)
            {
                return null;
            }

            object proposal = _entries[index].Proposal;
            _entries.RemoveAt(index);
            return proposal;
        }
    }

    private void RemoveOld()
    {
        DateTimeOffset now = clock.GetUtcNow();
        _ = _entries.RemoveAll(entry => entry.End <= now);
    }

    private sealed record Entry(string Id, string Principal, DateTimeOffset End, object Proposal);
}
