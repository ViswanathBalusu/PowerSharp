// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Primitives.Limits;

namespace PowerSharp.Equations;

/// <summary>The limits of the math model (spec 19 section 8.2): the <see cref="ResourceLimits.Server"/> values of the limit catalog of chapter 05.</summary>
/// <remarks>
/// A model has no operation whose limits it could ask, so it holds at most these values, whoever builds it. A reader applies the limits of its operation where they are lower
/// (<see cref="ForReading"/>), so that content the model would refuse is preserved instead (FR-MTH-230).
/// </remarks>
internal static class MathLimits
{
    /// <summary>The default of <see cref="MathMLReadOptions.MaxLength"/>, which a signature needs as a constant; it is <see cref="ResourceLimits.MathMaxMathMLLength"/>.</summary>
    internal const int MaxMathMLLength = 1_048_576;

    /// <summary>The default length of the formula parsers, which a signature needs as a constant; it is <see cref="ResourceLimits.MathMaxLatexLength"/>.</summary>
    internal const int MaxLatexLength = 65_536;

    /// <summary>
    /// Gets the deepest nesting of structures (FR-MTH-008): the number of structures that enclose one another, counting a structure and a preserved node as one level and a run as none.
    /// </summary>
    internal static int MaxNestingDepth => ResourceLimits.Server.MathMaxNestingDepth;

    /// <summary>Gets the most nodes of one math item: runs, structures and preserved nodes. <see cref="MathNodeCount"/> enforces it on edits.</summary>
    internal static int MaxNodesPerItem => ResourceLimits.Server.MathMaxNodesPerItem;

    /// <summary>Gets the most cells of a matrix.</summary>
    internal static int MaxMatrixCells => ResourceLimits.Server.MathMaxMatrixCells;

    /// <summary>Gets the lower of a limit of an operation and the limit of the model.</summary>
    /// <param name="configured">The limit of the operation.</param>
    /// <param name="model">The limit of the model.</param>
    /// <returns>What the reader applies.</returns>
    internal static int ForReading(int configured, int model)
    {
        return configured < model ? configured : model;
    }
}
