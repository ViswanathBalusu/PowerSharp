// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;

namespace PowerSharp.Graphics.Backends;

/// <summary>
/// What a backend with a given capability set cannot draw natively on one page: the result of <see cref="FallbackPlanner.Plan"/>
/// (spec 03 section 5, FR-DLS-073).
/// </summary>
/// <remarks>
/// <para>
/// The plan lists every construct that needs a missing capability, in page order (page entries first, then the entries of the
/// sub-lists the page draws, by sub-list ID), each with the rule of spec 03 section 5.2 that replaces it. It changes nothing: the
/// rewriter of T03.08.03 applies the rules and creates the list the backend receives. When nothing is missing, <see cref="IsEmpty"/>
/// is <see langword="true"/> and <see cref="List"/> is the list the backend receives as it is, the same instance that was planned.
/// </para>
/// <para>
/// Entries of nested constructs are all listed: a layer with effects inside a layer with a blend mode has an entry of its own. The
/// island of the outer construct covers the inner one, so the rewriter skips an entry whose command range lies inside the range
/// of an entry it already turned into an island. A plan is immutable and can be read from any number of threads.
/// </para>
/// </remarks>
public sealed class FallbackPlan
{
    private readonly FallbackEntry[] _entries;

    internal FallbackPlan(DisplayList list, BackendCapabilities capabilities, FallbackEntry[] entries)
    {
        List = list;
        Capabilities = capabilities;
        _entries = entries;
        BackendCapabilities affected = BackendCapabilities.None;
        foreach (FallbackEntry entry in entries)
        {
            affected |= entry.Capability;
        }

        AffectedCapabilities = affected;
    }

    /// <summary>Gets the display list that was planned. For an empty plan this is the list to hand to the backend unchanged.</summary>
    public DisplayList List { get; }

    /// <summary>Gets the capabilities of the backend that the list was planned for.</summary>
    public BackendCapabilities Capabilities { get; }

    /// <summary>Gets the number of entries.</summary>
    public int Count => _entries.Length;

    /// <summary>Gets a value that tells whether the backend can draw the list as it is (no entries).</summary>
    public bool IsEmpty => _entries.Length == 0;

    /// <summary>Gets the capabilities that entries need: the missing capabilities that the list actually uses.</summary>
    public BackendCapabilities AffectedCapabilities { get; }

    /// <summary>Gets the entries in plan order. The span is a read-only view of the plan's storage; enumerating it does not allocate.</summary>
    public ReadOnlySpan<FallbackEntry> Entries => _entries;

    /// <summary>Gets one entry.</summary>
    /// <param name="index">The zero-based index of the entry.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="index"/> is negative or not less than <see cref="Count"/>.</exception>
    public FallbackEntry this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _entries.Length);
            return _entries[index];
        }
    }

    /// <summary>Counts the entries of one capability.</summary>
    /// <param name="capability">The capability to count; any of its flags counts, so a combination adds the counts of its flags.</param>
    /// <returns>The number of entries whose capability is in <paramref name="capability"/>.</returns>
    public int CountOf(BackendCapabilities capability)
    {
        int count = 0;
        foreach (FallbackEntry entry in _entries)
        {
            if ((entry.Capability & capability) != BackendCapabilities.None)
            {
                count++;
            }
        }

        return count;
    }

    /// <summary>Formats the number of entries and the capabilities they need with the invariant culture, for debugging.</summary>
    /// <returns>For example <c>FallbackPlan: 3 fallbacks (BlendModes, Effects)</c> or <c>FallbackPlan: none</c>.</returns>
    public override string ToString()
    {
        return IsEmpty
            ? "FallbackPlan: none"
            : string.Create(CultureInfo.InvariantCulture, $"FallbackPlan: {_entries.Length} fallbacks ({AffectedCapabilities})");
    }

    internal static FallbackPlan CreateEmpty(DisplayList list, BackendCapabilities capabilities)
    {
        return new FallbackPlan(list, capabilities, []);
    }
}
