// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;

namespace PowerSharp.Shapes.Geometry;

/// <summary>
/// Evaluates the adjust handles of a geometry definition from the values of its guides: step 5 of spec 09 section 6.4
/// (FR-SHP-137; ECMA-376 Part 1 section 20.1.9.3, <c>a:ahLst</c>).
/// </summary>
/// <remarks>
/// The position (<c>a:pos</c>) and the limits (<c>minX</c>, <c>maxX</c>, <c>minY</c>, <c>maxY</c>, <c>minR</c>, <c>maxR</c>,
/// <c>minAng</c> and <c>maxAng</c>) are resolved in the final scope and in shape coordinates. The adjust value a coordinate is
/// bound to (<c>gdRefX</c>, <c>gdRefY</c>, <c>gdRefR</c>, <c>gdRefAng</c>) is given by its name. Handles come in <c>ahLst</c> order.
/// </remarks>
internal static class HandleEvaluator
{
    /// <summary>Evaluates the handles of a body.</summary>
    /// <param name="program">The compiled adjust values and guides of the definition, which name the bound adjust values.</param>
    /// <param name="body">The compiled body of the definition.</param>
    /// <param name="slots">The evaluated guides of the definition.</param>
    /// <returns>The handles in list order; empty when there are none.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="program"/> or <paramref name="body"/> is <see langword="null"/>.</exception>
    internal static EvaluatedHandle[] Evaluate(GuideProgram program, GeometryBody body, ReadOnlySpan<double> slots)
    {
        ArgumentNullException.ThrowIfNull(program);
        ArgumentNullException.ThrowIfNull(body);
        CompiledHandle[] handles = body.Handles;
        if (handles.Length == 0)
        {
            return [];
        }

        var result = new EvaluatedHandle[handles.Length];
        for (int i = 0; i < handles.Length; i++)
        {
            CompiledHandle handle = handles[i];
            result[i] = new EvaluatedHandle(
                handle.Polar ? HandleKind.Polar : HandleKind.XY,
                SiteEvaluator.Read(handle.X, slots),
                SiteEvaluator.Read(handle.Y, slots),
                Bind(program, handle.Reference1, handle.Minimum1, handle.Maximum1, slots),
                Bind(program, handle.Reference2, handle.Minimum2, handle.Maximum2, slots));
        }

        return result;
    }

    private static EvaluatedHandleBinding Bind(GuideProgram program, int reference, GuideOperand? minimum, GuideOperand? maximum, ReadOnlySpan<double> slots)
    {
        return new EvaluatedHandleBinding(
            reference < 0 ? null : program.GetName(reference),
            minimum is GuideOperand low ? SiteEvaluator.Read(low, slots) : null,
            maximum is GuideOperand high ? SiteEvaluator.Read(high, slots) : null);
    }
}
