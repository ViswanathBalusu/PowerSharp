// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Enhancements;

namespace PowerSharp.Localization;

/// <summary>
/// The bounds that XLIFF import puts on a document (spec 40 FR-ENH-407): how many translation units it holds and how deep the inline
/// codes of one source or target nest. The size of the document, its element depth and the lengths of its names and attribute values are
/// bounded by the <see cref="PowerSharp.Primitives.Limits.ResourceLimits"/> of the operation, which the safe XML reader enforces.
/// </summary>
/// <remarks>
/// The values are those of <see cref="EnhancementLimits"/> (<see cref="EnhancementLimits.MaxXliffUnits"/> and
/// <see cref="EnhancementLimits.MaxXliffInlineNestingDepth"/>), so that export and import of one deck agree. A document that goes beyond
/// either bound fails with PS0511 before the excess is read.
/// </remarks>
internal sealed class XliffLimits
{
    /// <summary>Initializes a new instance.</summary>
    /// <param name="maxUnits">The most units a document may hold; at least 1.</param>
    /// <param name="maxInlineNestingDepth">The deepest nesting of paired inline codes (<c>pc</c> and <c>mrk</c>) in one source or target; at least 1.</param>
    /// <exception cref="ArgumentOutOfRangeException">An argument is less than 1.</exception>
    internal XliffLimits(int maxUnits, int maxInlineNestingDepth)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(maxUnits, 1, nameof(maxUnits));
        ArgumentOutOfRangeException.ThrowIfLessThan(maxInlineNestingDepth, 1, nameof(maxInlineNestingDepth));
        MaxUnits = maxUnits;
        MaxInlineNestingDepth = maxInlineNestingDepth;
    }

    /// <summary>Gets the defaults: 200,000 units and a nesting depth of 32.</summary>
    internal static XliffLimits Default { get; } = new(EnhancementLimits.DefaultMaxXliffUnits, EnhancementLimits.DefaultMaxXliffInlineNestingDepth);

    /// <summary>Gets the most units a document may hold.</summary>
    internal int MaxUnits { get; }

    /// <summary>Gets the deepest nesting of paired inline codes in one source or target; a flat span has depth 1.</summary>
    internal int MaxInlineNestingDepth { get; }

    /// <summary>Takes the XLIFF bounds from the enhancement limits.</summary>
    /// <param name="limits">The limits.</param>
    /// <returns>The bounds.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="limits"/> is <see langword="null"/>.</exception>
    internal static XliffLimits From(EnhancementLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);
        return new XliffLimits(limits.MaxXliffUnits, limits.MaxXliffInlineNestingDepth);
    }
}
