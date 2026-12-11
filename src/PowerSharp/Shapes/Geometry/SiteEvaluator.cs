// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Shapes.Geometry;

/// <summary>
/// Evaluates the connection sites of a geometry definition from the values of its guides: step 5 of spec 09 section 6.4
/// (FR-SHP-135; ECMA-376 Part 1 section 20.1.9.9, <c>a:cxnLst</c>).
/// </summary>
/// <remarks>
/// A site is a position and an angle, both resolved in the final scope and in shape coordinates, not path coordinates (section
/// 6.4). The sites are returned in <c>cxnLst</c> order, so the position of a site is its site index. The angle is the outward
/// direction in 60,000ths of a degree, clockwise from the positive x axis; it is returned in radians within one turn
/// (<see cref="EvaluatedConnectionSite.Direction"/>). Geometry without a list has no sites (FR-SHP-167).
/// </remarks>
internal static class SiteEvaluator
{
    private const double FullTurn = 21_600_000.0;

    // pi / 10,800,000: radians per 60,000th of a degree, one division of constants and so the same on every platform.
    private const double RadiansPerUnit = Math.PI / 10_800_000.0;

    /// <summary>Evaluates the connection sites of a body.</summary>
    /// <param name="body">The compiled body of the definition.</param>
    /// <param name="slots">The evaluated guides of the definition (see <see cref="GuideProgram"/>).</param>
    /// <returns>The sites in list order; empty when there are none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="body"/> is <see langword="null"/>.</exception>
    internal static EvaluatedConnectionSite[] Evaluate(GeometryBody body, ReadOnlySpan<double> slots)
    {
        ArgumentNullException.ThrowIfNull(body);
        CompiledSite[] sites = body.Sites;
        if (sites.Length == 0)
        {
            return [];
        }

        var result = new EvaluatedConnectionSite[sites.Length];
        for (int i = 0; i < sites.Length; i++)
        {
            CompiledSite site = sites[i];
            result[i] = new EvaluatedConnectionSite(
                Read(site.X, slots),
                Read(site.Y, slots),
                ToRadians(Read(site.Angle, slots)));
        }

        return result;
    }

    /// <summary>Reads the value of an operand: a literal, or a slot.</summary>
    /// <param name="operand">The operand.</param>
    /// <param name="slots">The evaluated guides.</param>
    /// <returns>The value.</returns>
    internal static double Read(GuideOperand operand, ReadOnlySpan<double> slots)
    {
        return operand.Slot < 0 ? operand.Literal : slots[operand.Slot];
    }

    /// <summary>Converts an angle in 60,000ths of a degree to radians within one turn: 0 (included) to 2π (excluded).</summary>
    /// <param name="angle">The angle.</param>
    /// <returns>The angle in radians; not a number when <paramref name="angle"/> is not finite.</returns>
    internal static double ToRadians(double angle)
    {
        double turn = angle % FullTurn;
        if (turn < 0.0)
        {
            turn += FullTurn;
        }

        // A tiny negative angle rounds up to a full turn in the addition above; it is the angle 0.
        if (turn >= FullTurn)
        {
            turn = 0.0;
        }

        return turn * RadiansPerUnit;
    }
}
