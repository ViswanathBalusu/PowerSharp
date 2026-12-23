// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using PowerSharp.Charts;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Rendering.Charts;

/// <summary>Which side of a bar a face is, for the pictures of <c>c:pictureOptions</c>.</summary>
internal enum SolidSide
{
    /// <summary>The front or the back.</summary>
    Front = 0,

    /// <summary>A side.</summary>
    Side = 1,

    /// <summary>An end.</summary>
    End = 2,
}

/// <summary>A flat convex face of a solid.</summary>
/// <param name="Points">The corners in order; the first is the start of the lower edge as seen from outside, where a picture stands.</param>
/// <param name="Normal">The direction outwards with the length 1.</param>
/// <param name="Side">Which side of a bar it is.</param>
internal readonly record struct SolidFace(ImmutableArray<ScenePoint> Points, ScenePoint Normal, SolidSide Side)
{
    /// <summary>Gets a value indicating whether PowerPoint lights the face as if it were turned to the other side.</summary>
    internal bool IsLitFromBehind { get; init; }
}

/// <summary>A convex solid.</summary>
/// <param name="Faces">The faces.</param>
/// <param name="IsRound">Whether the faces of its side stand for a round one, so that no lines are drawn between them.</param>
/// <param name="IsHorizontal">Whether stacked pictures follow each other to the right.</param>
internal sealed record SceneSolid(ImmutableArray<SolidFace> Faces, bool IsRound, bool IsHorizontal = false);

/// <summary>A bar in the space of the chart.</summary>
/// <param name="Cell">Its box: from the value where it starts to the one where it ends, in either order of the values.</param>
/// <param name="IsHorizontal">Whether the values run along X.</param>
/// <param name="Start">The coordinate where the bar starts.</param>
/// <param name="End">The coordinate where it ends.</param>
/// <param name="Foot">The coordinate where a cone or a pyramid is as wide as the box.</param>
/// <param name="Apex">The coordinate where it would have no width.</param>
internal readonly record struct BarBody(SceneCell Cell, bool IsHorizontal, double Start, double End, double Foot, double Apex);

/// <summary>Makes the solids of 3D bars (T17.14.02, RR-CHR-151).</summary>
internal static class BarSolids
{
    /// <summary>Creates a bar.</summary>
    /// <param name="shape">The shape.</param>
    /// <param name="body">The place.</param>
    /// <param name="segments">The number of flat faces that stand for a round side.</param>
    internal static SceneSolid Create(BarShape shape, BarBody body, int segments)
    {
        bool isRound = shape is BarShape.Cylinder or BarShape.Cone or BarShape.ConeToMax;
        bool isPointed = shape is not (BarShape.Box or BarShape.Cylinder);
        SceneCell cell = body.Cell;
        (double across1, double across2) = body.IsHorizontal ? (cell.Y1, cell.Y2) : (cell.X1, cell.X2);
        double middle = (across1 + across2) / 2;
        double middleZ = (cell.Z1 + cell.Z2) / 2;
        double half = (across2 - across1) / 2;
        double halfZ = (cell.Z2 - cell.Z1) / 2;
        (double Across, double Z)[] ring = GetRing(isRound, Math.Clamp(segments, 3, 360));
        ScenePoint[] first = At(body.Start);
        ScenePoint[] last = At(body.End);
        var inside = new ScenePoint((cell.X1 + cell.X2) / 2, (cell.Y1 + cell.Y2) / 2, middleZ);
        ImmutableArray<SolidFace>.Builder faces = ImmutableArray.CreateBuilder<SolidFace>(ring.Length + 2);
        for (int i = 0; i < ring.Length; i++)
        {
            int next = (i + 1) % ring.Length;
            Add(body.IsHorizontal && !isRound ? [first[i], last[i], last[next], first[next]] : [first[i], first[next], last[next], last[i]], isRound || i % 2 == 0 ? SolidSide.Front : SolidSide.Side);
        }

        Add(ToCap(first), SolidSide.End);
        Add(ToCap(last), SolidSide.End);
        return new SceneSolid(faces.ToImmutable(), isRound, body.IsHorizontal);

        // The lower edge of a cap is the one at the front, or at the bottom of a horizontal bar.
        ScenePoint[] ToCap(ScenePoint[] points)
        {
            return body.IsHorizontal ? [points[0], .. points[1..].Reverse()] : points;
        }

        ScenePoint[] At(double place)
        {
            double size = isPointed && body.Apex != body.Foot ? Math.Clamp((body.Apex - place) / (body.Apex - body.Foot), 0, 1) : 1;
            return Array.ConvertAll(ring, point =>
            {
                (double across, double z) = (middle + (point.Across * half * size), middleZ + (point.Z * halfZ * size));
                return body.IsHorizontal ? new ScenePoint(place, across, z) : new ScenePoint(across, place, z);
            });
        }

        void Add(ScenePoint[] points, SolidSide side)
        {
            if (GetNormal(points) is not { } normal)
            {
                return;
            }

            // The corners run in the same direction for every bar, so that a normal can point inwards.
            normal = normal.Dot(points[0] - inside) < 0 ? normal * -1 : normal;
            faces.Add(new SolidFace([.. points], normal, side));
        }
    }

    /// <summary>Creates a box.</summary>
    internal static SceneSolid CreateBox(SceneCell cell)
    {
        return Create(BarShape.Box, new BarBody(cell, false, cell.Y1, cell.Y2, cell.Y1, cell.Y2), 4);
    }

    /// <summary>Gets the normal of a flat polygon, or <see langword="null"/> when it has no area.</summary>
    internal static ScenePoint? GetNormal(IReadOnlyList<ScenePoint> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        var sum = new ScenePoint(0, 0, 0);
        for (int i = 1; i + 1 < points.Count; i++)
        {
            sum += (points[i] - points[0]).Cross(points[i + 1] - points[0]);
        }

        return sum.Dot(sum) is > 1e-30 and < double.PositiveInfinity ? sum.Normalize() : null;
    }

    // The front comes first, and the side at the right after it.
    private static (double Across, double Z)[] GetRing(bool isRound, int segments)
    {
        if (!isRound)
        {
            return [(-1, -1), (1, -1), (1, 1), (-1, 1)];
        }

        return [.. Enumerable.Range(0, segments).Select(i =>
        {
            (double sin, double cos) = DeterministicMath.SinCos(i * Math.Tau / segments);
            return (sin, -cos);
        })];
    }
}
