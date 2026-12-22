// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Equations;

/// <summary>
/// The limits of the math model, with the defaults of spec 19 section 8.2.
/// </summary>
/// <remarks>
/// The limit catalog of chapter 05 (<c>eng/limits/limits.json</c>) does not list the limits of chapter 19: their dotted names
/// (<c>Math.MaxNestingDepth</c>) break its name rule, and the spec scan baseline records the gap (<c>chapter 19, Missing</c>). Until the
/// catalog registers them, the model enforces these defaults, which are the <c>Server</c> values that chapter 19 states. Readers apply
/// the same numbers, so that content the model would refuse is preserved instead (FR-MTH-230). <c>Math.MaxAssemblyRepetitions</c> is not here:
/// it belongs to the layout in <c>PowerSharp.Rendering</c>, <c>StretchyGlyphs.MaxAssemblyRepetitions</c>.
/// </remarks>
internal static class MathLimits
{
    /// <summary>
    /// The deepest nesting of structures, <c>Math.MaxNestingDepth</c> (spec 19 section 8.2, FR-MTH-008): the number of structures that
    /// enclose one another, counting a structure and a preserved node as one level and a run as none.
    /// </summary>
    internal const int MaxNestingDepth = 64;

    /// <summary>
    /// The most nodes of one math item, <c>Math.MaxNodesPerItem</c> (spec 19 section 8.2): runs, structures and preserved nodes. The OMML reader preserves an
    /// <c>a14:m</c> with more as a whole (FR-MTH-230).
    /// </summary>
    internal const int MaxNodesPerItem = 100_000;

    /// <summary>The most cells of a matrix, <c>Math.MaxMatrixCells</c> (spec 19 section 8.2).</summary>
    internal const int MaxMatrixCells = 10_000;

    /// <summary>The longest LaTeX formula, <c>Math.MaxLatexLength</c> (spec 19 section 8.2), in UTF-16 code units; the parser enforces it.</summary>
    internal const int MaxLatexLength = LatexParser.DefaultMaxLength;

    /// <summary>The largest MathML document, <c>Math.MaxMathMLLength</c> (spec 19 section 8.2), in bytes, for the MathML importer.</summary>
    internal const int MaxMathMLLength = 1_048_576;
}
