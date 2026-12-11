// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Primitives.Limits;

/// <summary>
/// One level of nesting that a recursive parser or renderer has entered (spec 05 section 6.2, FR-DIA-162). Disposing the scope
/// leaves the level again.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="ResourceBudget.EnterDepth(LimitId, DiagnosticLocation?)"/> increments the depth counter that the calling thread keeps for
/// one limit of one budget and returns this scope; the scope restores the counter when it is disposed, also when an exception
/// unwinds the recursion. Entering a level deeper than the limit throws <see cref="ResourceLimitExceededException"/> (PS0511) and
/// leaves the counter as it was, so a recursion to the limit succeeds and one level more fails.
/// </para>
/// <para>
/// The counters are per thread. A parser that hands a subtree to another thread passes the depth explicitly: it reads
/// <see cref="ResourceBudget.GetDepth"/> or <see cref="Depth"/> on its own thread and enters the worker's first level with
/// <see cref="ResourceBudget.EnterInheritedDepth"/>.
/// </para>
/// <para>
/// A scope belongs to the thread that created it. Scopes are left in the reverse order in which they were entered, which
/// <see langword="using"/> statements guarantee. A scope that is disposed on another thread, a second time, or out of order leaves
/// the counters as they are.
/// </para>
/// </remarks>
public readonly struct DepthScope : IDisposable
{
    private readonly ResourceBudget? _budget;
    private readonly LimitId _limit;
    private readonly int _previous;

    internal DepthScope(ResourceBudget budget, LimitId limit, int depth, int previous)
    {
        _budget = budget;
        _limit = limit;
        Depth = depth;
        _previous = previous;
    }

    /// <summary>Gets the depth that this scope entered: 1 for the outermost level, 2 for the next one, and so on; 0 for a default scope.</summary>
    public int Depth { get; }

    /// <summary>Leaves the level that this scope entered, restoring the depth that the thread had before.</summary>
    public void Dispose()
    {
        if (_budget is not null)
        {
            DepthCounters.Leave(_budget, _limit, Depth, _previous);
        }
    }
}

/// <summary>The per-thread depth counters, one per budget and limit (spec 05 section 6.2).</summary>
internal static class DepthCounters
{
    // The array holds the counters of the limits that have an open scope on this thread; an entry is removed when its depth is back
    // at zero, so a thread that has no open scope holds no reference to a budget.
    [ThreadStatic]
    private static Entry[]? s_entries;

    [ThreadStatic]
    private static int s_count;

    /// <summary>Gets the depth that the calling thread has entered for a limit of a budget; 0 when no scope is open.</summary>
    public static int Get(ResourceBudget budget, LimitId limit)
    {
        int index = Find(budget, limit);
        return index < 0 ? 0 : s_entries![index].Depth;
    }

    /// <summary>
    /// Enters one level: the new depth is one more than the larger of the thread's own depth and the inherited one, and the counter
    /// changes only when the new depth is within the limit.
    /// </summary>
    public static DepthScope Enter(ResourceBudget budget, LimitId limit, int inheritedDepth, DiagnosticLocation? location)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(inheritedDepth);
        long configured = budget.Limits.Get(limit);
        int current = Get(budget, limit);
        long depth = (long)Math.Max(current, inheritedDepth) + 1;
        if (depth > configured)
        {
            budget.Diagnostics.ThrowLimitExceeded(limit, configured, depth, location);
        }

        Set(budget, limit, (int)depth);
        return new DepthScope(budget, limit, (int)depth, current);
    }

    /// <summary>Leaves a level: the counter returns to its previous value when the calling thread is at the level that the scope entered.</summary>
    public static void Leave(ResourceBudget budget, LimitId limit, int depth, int previous)
    {
        if (Get(budget, limit) == depth)
        {
            Set(budget, limit, previous);
        }
    }

    private static int Find(ResourceBudget budget, LimitId limit)
    {
        Entry[]? entries = s_entries;
        for (int i = 0; i < s_count; i++)
        {
            if (ReferenceEquals(entries![i].Budget, budget) && entries[i].Limit == limit)
            {
                return i;
            }
        }

        return -1;
    }

    private static void Set(ResourceBudget budget, LimitId limit, int depth)
    {
        int index = Find(budget, limit);
        if (depth == 0)
        {
            if (index >= 0)
            {
                // Swap the last entry into the gap and clear the slot, so that no reference to the budget stays behind.
                s_count--;
                s_entries![index] = s_entries[s_count];
                s_entries[s_count] = default;
            }

            return;
        }

        if (index >= 0)
        {
            s_entries![index].Depth = depth;
            return;
        }

        s_entries ??= new Entry[4];
        if (s_count == s_entries.Length)
        {
            Array.Resize(ref s_entries, s_count * 2);
        }

        s_entries[s_count++] = new Entry { Budget = budget, Limit = limit, Depth = depth };
    }

    private struct Entry
    {
        public ResourceBudget? Budget;
        public LimitId Limit;
        public int Depth;
    }
}
