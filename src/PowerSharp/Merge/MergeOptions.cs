// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;

namespace PowerSharp.Diffing;

/// <summary>What a merge does with a conflict: both sides changed the same thing in different ways (spec 40 FR-ENH-007).</summary>
public enum MergePolicy
{
    /// <summary>There is no merged deck, and the result lists every conflict (error <c>PSA4011</c>).</summary>
    Fail,

    /// <summary>The value of ours stays.</summary>
    PreferOurs,

    /// <summary>The value of theirs is taken.</summary>
    PreferTheirs,

    /// <summary>
    /// The value of ours stays, and a copy of the shape or slide of theirs is added after it, with " (theirs)" at the end of its name. When one side deleted what the other edited, the edited one
    /// stays. Where there is nothing to copy, as for a property of the deck, ours stays and the conflict says so.
    /// </summary>
    KeepBoth,
}

/// <summary>The options of <see cref="Presentation.Merge"/> (spec 40 FR-ENH-007).</summary>
public sealed record MergeOptions
{
    /// <summary>Gets the options with every default.</summary>
    public static MergeOptions Default { get; } = new();

    /// <summary>Gets what happens with conflicts. The default is <see cref="MergePolicy.Fail"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The value set is not a policy.</exception>
    public MergePolicy Policy
    {
        get;
        init
        {
            if (!Enum.IsDefined(value))
            {
                throw new ArgumentOutOfRangeException(nameof(Policy), value, "The value must be one of MergePolicy.");
            }

            field = value;
        }
    }

    /// <summary>
    /// Gets how the slides and shapes of the decks are paired: the similarity threshold, the limits and the diagnostics of the diff apply. Its scopes, the comparison of text and
    /// <see cref="DiffOptions.IncludeFormatting"/> do not: a merge looks at every change, because one that it left out would be lost.
    /// </summary>
    /// <exception cref="ArgumentNullException">The value set is <see langword="null"/>.</exception>
    public DiffOptions Diff
    {
        get;
        init
        {
            ArgumentNullException.ThrowIfNull(value, nameof(Diff));
            field = value;
        }
    } = DiffOptions.Default;

    /// <summary>Gets the options for the diffs of a merge: every change counts.</summary>
    internal DiffOptions EveryChange => Diff with { Scopes = DiffScopes.All, CaseSensitive = true, WhitespaceSensitive = true, IncludeFormatting = true };
}
