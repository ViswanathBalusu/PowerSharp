// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Linq;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Conversion.Picture;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Document;
using GraphicsPath = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Import.Pdf.Conversion.Editable;

/// <summary>
/// Changes filled paths so that the nonzero and the even-odd rule show the same area (spec 31 section 6.6.2, FR-IMP-292). A shape has no fill rule of its own, and
/// PowerPoint fills it with the even-odd rule.
/// </summary>
/// <param name="operations">Combines paths.</param>
/// <param name="guard">Receives PS3122.</param>
internal sealed class FillRuleNormalizer(PathOperations operations, LimitGuard guard)
{
    /// <summary>Normalizes a path.</summary>
    /// <param name="path">The path on the slide in points.</param>
    /// <param name="rule">Its fill rule.</param>
    /// <returns>The path itself when both rules show the same, or one that shows the same under both.</returns>
    public PdfPath Normalize(PdfPath path, PdfFillRule rule)
    {
        ArgumentNullException.ThrowIfNull(path);

        // Three lines, or a rectangle, cannot wind around a point twice.
        if ((path.Points.Length <= 3 && !path.Verbs.AsSpan().Contains(PdfPathVerb.Cubic)) || PathConverter.ToRectangle(path) is not null
            || MarkWriter.ToPath(path, PdfMatrix.Identity) is not { } outline
            || operations.DependsOnRule(outline) != true)
        {
            return path;
        }

        if (rule == PdfFillRule.NonZero)
        {
            return operations.Union([outline]) is { IsEmpty: false } union ? PathOperations.ToPdfPath(union) : path;
        }

        PdfPath? turned = Turn(path);
        if (turned is not null && MarkWriter.ToPath(turned, PdfMatrix.Identity) is { } result && operations.DependsOnRule(result) == false)
        {
            return turned;
        }

        guard.Aggregator?.Report(DiagnosticDescriptors.PdfFillRuleApproximated);
        return path;
    }

    // Turns the subpaths so that their direction alternates with their depth.
    private PdfPath? Turn(PdfPath path)
    {
        List<PdfPath> parts = Split(path);
        if (parts.Count < 2 || !operations.TryTake((long)parts.Count * path.Points.Length))
        {
            return null;
        }

        ImmutableArray<PdfPathVerb>.Builder verbs = ImmutableArray.CreateBuilder<PdfPathVerb>(path.Verbs.Length);
        ImmutableArray<PdfPoint>.Builder points = ImmutableArray.CreateBuilder<PdfPoint>(path.Points.Length);
        for (int i = 0; i < parts.Count; i++)
        {
            guard.Tick();
            int depth = 0;
            for (int k = 0; k < parts.Count; k++)
            {
                if (k != i && IsInside(parts[k], parts[i].Points[0]))
                {
                    depth++;
                }
            }

            PdfPath part = GetArea(parts[i]) > 0 == (depth % 2 == 0) ? parts[i] : Reverse(parts[i]);
            verbs.AddRange(part.Verbs);
            points.AddRange(part.Points);
        }

        return new PdfPath(verbs.ToImmutable(), points.ToImmutable());
    }

    private static List<PdfPath> Split(PdfPath path)
    {
        List<PdfPath> parts = [];
        int point = 0;
        int start = 0;
        int firstPoint = 0;
        for (int i = 0; i <= path.Verbs.Length; i++)
        {
            if (i == path.Verbs.Length || (path.Verbs[i] == PdfPathVerb.Move && i > start))
            {
                parts.Add(new PdfPath(path.Verbs[start..i], path.Points[firstPoint..point]));
                (start, firstPoint) = (i, point);
            }

            if (i < path.Verbs.Length)
            {
                point += path.Verbs[i] switch { PdfPathVerb.Close => 0, PdfPathVerb.Cubic => 3, _ => 1 };
            }
        }

        return parts;
    }

    // The control polygon is close enough: the result is checked with the curves.
    private static double GetArea(PdfPath part)
    {
        double sum = 0;
        for (int i = 0; i < part.Points.Length; i++)
        {
            PdfPoint a = part.Points[i];
            PdfPoint b = part.Points[(i + 1) % part.Points.Length];
            sum += (a.X * b.Y) - (b.X * a.Y);
        }

        return sum;
    }

    private static bool IsInside(PdfPath part, PdfPoint point)
    {
        if (!(point.X >= part.Bounds.X0 && point.X <= part.Bounds.X1 && point.Y >= part.Bounds.Y0 && point.Y <= part.Bounds.Y1))
        {
            return false;
        }

        return IsInside(part.Points.AsSpan(), point);
    }

    /// <summary>Tells whether a point lies inside of a polygon, under the even-odd rule.</summary>
    /// <param name="corners">The corners of the polygon.</param>
    /// <param name="point">The point.</param>
    /// <returns>The answer.</returns>
    public static bool IsInside(ReadOnlySpan<PdfPoint> corners, PdfPoint point)
    {
        bool inside = false;
        for (int i = 0; i < corners.Length; i++)
        {
            PdfPoint a = corners[i];
            PdfPoint b = corners[(i + 1) % corners.Length];
            if (a.Y > point.Y != b.Y > point.Y && point.X < a.X + ((point.Y - a.Y) / (b.Y - a.Y) * (b.X - a.X)))
            {
                inside = !inside;
            }
        }

        return inside;
    }

    // The same curve from its last point to its first one.
    private static PdfPath Reverse(PdfPath part)
    {
        bool isClosed = part.Verbs[^1] == PdfPathVerb.Close;
        PdfPathVerb[] middle = [.. part.Verbs.Skip(1).Where(static verb => verb != PdfPathVerb.Close).Reverse()];
        return new PdfPath([PdfPathVerb.Move, .. middle, .. isClosed ? [PdfPathVerb.Close] : Array.Empty<PdfPathVerb>()], [.. part.Points.Reverse()]);
    }
}
