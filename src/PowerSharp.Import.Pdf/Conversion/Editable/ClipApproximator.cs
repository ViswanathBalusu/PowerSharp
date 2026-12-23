// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using PowerSharp.Formats;
using PowerSharp.Graphics.Paths;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Conversion.Picture;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Text;
using GraphicsPath = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Import.Pdf.Conversion.Editable;

/// <summary>What a clip leaves visible on the slide, in points.</summary>
/// <param name="Bounds">The rectangle around it.</param>
/// <param name="Outline">Its outline of lines, which is the same under both fill rules, or <see langword="null"/> when it is the whole rectangle.</param>
internal sealed record ClipRegion(PdfRectangle Bounds, GraphicsPath? Outline = null)
{
    /// <summary>Gets a value that tells whether nothing is visible.</summary>
    public bool IsEmpty => Bounds.IsEmpty;
}

/// <summary>How a mark lies to a clip.</summary>
internal enum ClipFit
{
    /// <summary>The whole mark is visible.</summary>
    Inside = 0,

    /// <summary>A part may be visible.</summary>
    Partial,

    /// <summary>Nothing is visible.</summary>
    Outside,
}

/// <summary>Applies the clips of marks to their geometry, as shapes have no clips (spec 31 section 6.6.3, FR-IMP-299).</summary>
/// <param name="operations">Combines paths.</param>
/// <param name="toSlide">The matrix from the page to the slide in points.</param>
/// <param name="page">The box of the page on the slide in points.</param>
/// <param name="slide">The slide in points.</param>
/// <param name="guard">Receives PS3111.</param>
internal sealed class ClipApproximator(PathOperations operations, PdfMatrix toSlide, PdfRectangle page, PdfRectangle slide, LimitGuard guard)
{
    // How far a mark may reach out of its clip without being cut: the precision of the flattened outlines.
    private const double Tolerance = PathOperations.Tolerance;

    private readonly Dictionary<ClipChain, ClipRegion> _regions = new(ReferenceEqualityComparer.Instance);
    private readonly ClipRegion _whole = new(GetFrame(page, slide));

    /// <summary>Gets the part of the page that is on the slide.</summary>
    public PdfRectangle Visible { get; } = page.Intersect(slide);

    /// <summary>Gets what a clip leaves visible.</summary>
    /// <param name="clip">The clip, or <see langword="null"/>.</param>
    /// <returns>The region.</returns>
    public ClipRegion GetRegion(ClipChain? clip)
    {
        // The chain can be as long as the page has operators, so it is not walked by recursion.
        Stack<ClipChain> missing = [];
        ClipRegion region = _whole;
        for (ClipChain? part = clip; part is not null; part = part.Parent)
        {
            if (_regions.TryGetValue(part, out ClipRegion? known))
            {
                region = known;
                break;
            }

            missing.Push(part);
        }

        while (missing.TryPop(out ClipChain? part))
        {
            guard.Tick();
            region = Intersect(region, PathConverter.Transform(part.Path, toSlide), part.Rule);
            _regions.Add(part, region);
        }

        return region;
    }

    /// <summary>Tells how a rectangle lies to a region.</summary>
    /// <param name="region">The region.</param>
    /// <param name="bounds">The rectangle, which may have no width or height.</param>
    /// <returns>The answer; <see cref="ClipFit.Partial"/> also when it is not known.</returns>
    public ClipFit Classify(ClipRegion region, in PdfRectangle bounds)
    {
        ArgumentNullException.ThrowIfNull(region);
        PdfRectangle clip = region.Bounds;
        if (region.IsEmpty || !Meets(bounds, clip) || !Meets(bounds, page))
        {
            return ClipFit.Outside;
        }

        bool isWithin = bounds.X0 >= clip.X0 - Tolerance && bounds.Y0 >= clip.Y0 - Tolerance && bounds.X1 <= clip.X1 + Tolerance && bounds.Y1 <= clip.Y1 + Tolerance;
        if (region.Outline is null || !isWithin)
        {
            return isWithin ? ClipFit.Inside : ClipFit.Partial;
        }

        // The outline is thinned by the tolerance: what is cut off within it does not count.
        PdfRectangle inner = new(bounds.X0 + Tolerance, bounds.Y0 + Tolerance, bounds.X1 - Tolerance, bounds.Y1 - Tolerance);
        if (inner.IsEmpty)
        {
            return ClipFit.Partial;
        }

        GraphicsPath box = MarkWriter.ToPath(PdfPath.FromRectangle(inner, PdfMatrix.Identity), PdfMatrix.Identity)!;
        if (operations.Intersect(box, FillRule.NonZero, region.Outline, FillRule.NonZero) is not { IsEmpty: false } common)
        {
            return ClipFit.Partial;
        }

        return PathConverter.ToRectangle(PathOperations.ToPdfPath(common)) is { } visible
            && visible.Width >= inner.Width - Tolerance && visible.Height >= inner.Height - Tolerance
            ? ClipFit.Inside
            : ClipFit.Partial;
    }

    /// <summary>Gets the visible part of an area.</summary>
    /// <param name="region">The region.</param>
    /// <param name="path">The area on the slide in points.</param>
    /// <param name="rule">Its fill rule.</param>
    /// <returns>The part, which is the same under both fill rules; empty when nothing is visible; <see langword="null"/> when it cannot be computed.</returns>
    public PdfPath? Cut(ClipRegion region, PdfPath path, PdfFillRule rule)
    {
        ArgumentNullException.ThrowIfNull(region);
        if (region.Outline is null && PathConverter.ToRectangle(path) is { } rectangle)
        {
            PdfRectangle common = rectangle.Intersect(region.Bounds);
            return common.IsEmpty ? PdfPath.Empty : PdfPath.FromRectangle(common, PdfMatrix.Identity);
        }

        return MarkWriter.ToPath(path, PdfMatrix.Identity) is { } area
            && operations.Intersect(area, rule == PdfFillRule.EvenOdd ? FillRule.EvenOdd : FillRule.NonZero, ToOutline(region), FillRule.NonZero) is { } result
            ? PathOperations.ToPdfPath(result)
            : null;
    }

    /// <summary>Applies the clip of a text to its glyphs: one that lies outside is left out, and one that is cut stays whole (PS3111).</summary>
    /// <param name="mark">The text.</param>
    /// <returns>The text with the glyphs that are visible, or <see langword="null"/> when none is.</returns>
    public TextMark? Cut(TextMark mark)
    {
        ArgumentNullException.ThrowIfNull(mark);
        ClipRegion region = GetRegion(mark.Clip);
        Span<PdfPoint> corners = stackalloc PdfPoint[4];
        ImmutableArray<TextGlyph>.Builder visible = ImmutableArray.CreateBuilder<TextGlyph>(mark.Glyphs.Length);
        PdfPoint[]? outline = null;
        bool isCut = false;
        foreach (TextGlyph glyph in mark.Glyphs)
        {
            guard.Tick();
            mark.GetBox(glyph, corners);
            for (int i = 0; i < corners.Length; i++)
            {
                corners[i] = toSlide.Transform(corners[i]);
            }

            ClipFit fit = Fit(region, PdfRectangle.Around(corners));
            if (fit == ClipFit.Partial && region.Outline is { } clip && operations.TryTake(5L * clip.PointCount))
            {
                outline ??= [.. ToPolygon(clip)];
                int inside = CountInside(outline, corners);
                fit = inside == 5 ? ClipFit.Inside : inside == 0 ? ClipFit.Outside : ClipFit.Partial;
            }

            isCut |= fit == ClipFit.Partial;
            if (fit != ClipFit.Outside)
            {
                visible.Add(glyph);
            }
        }

        if (isCut)
        {
            guard.Aggregator?.Report(DiagnosticDescriptors.PdfClipApproximated);
        }

        return visible.Count == 0 ? null : visible.Count == mark.Glyphs.Length ? mark : mark.WithGlyphs(visible.ToImmutable());
    }

    // Without the test of a rectangle against an outline, which would be a sweep for every glyph.
    private ClipFit Fit(ClipRegion region, in PdfRectangle bounds)
    {
        return region.Outline is null ? Classify(region, bounds) : !region.IsEmpty && Meets(bounds, region.Bounds) && Meets(bounds, page) ? ClipFit.Partial : ClipFit.Outside;
    }

    // The corners and the center that lie inside.
    private static int CountInside(ReadOnlySpan<PdfPoint> outline, ReadOnlySpan<PdfPoint> corners)
    {
        int count = FillRuleNormalizer.IsInside(outline, new PdfPoint((corners[0].X + corners[2].X) / 2, (corners[0].Y + corners[2].Y) / 2)) ? 1 : 0;
        foreach (PdfPoint corner in corners)
        {
            count += FillRuleNormalizer.IsInside(outline, corner) ? 1 : 0;
        }

        return count;
    }

    // All contours as one polygon: the way to each contour and back crosses a ray twice, so it does not count.
    private static List<PdfPoint> ToPolygon(GraphicsPath outline)
    {
        List<PdfPoint> result = [];
        foreach (Subpath contour in outline.EnumerateSubpaths())
        {
            result.Add(new PdfPoint(0, 0));
            foreach (System.Numerics.Vector2 point in contour.Points)
            {
                result.Add(new PdfPoint(point.X, point.Y));
            }

            result.Add(new PdfPoint(contour.StartPoint.X, contour.StartPoint.Y));
        }

        return result;
    }

    // A page that covers the slide is cut by its edge, so marks may reach out of the page as far as the page is large.
    private static PdfRectangle GetFrame(in PdfRectangle page, in PdfRectangle slide)
    {
        bool covers = page.X0 <= slide.X0 + Tolerance && page.Y0 <= slide.Y0 + Tolerance && page.X1 >= slide.X1 - Tolerance && page.Y1 >= slide.Y1 - Tolerance;
        return covers ? new PdfRectangle(page.X0 - page.Width, page.Y0 - page.Height, page.X1 + page.Width, page.Y1 + page.Height) : page;
    }

    private static bool Meets(in PdfRectangle bounds, in PdfRectangle area)
    {
        return bounds.X0 < area.X1 && bounds.X1 > area.X0 && bounds.Y0 < area.Y1 && bounds.Y1 > area.Y0
            || (bounds.IsEmpty && bounds.X0 <= area.X1 && bounds.X1 >= area.X0 && bounds.Y0 <= area.Y1 && bounds.Y1 >= area.Y0);
    }

    private static GraphicsPath ToOutline(ClipRegion region)
    {
        return region.Outline ?? MarkWriter.ToPath(PdfPath.FromRectangle(region.Bounds, PdfMatrix.Identity), PdfMatrix.Identity)!;
    }

    private ClipRegion Intersect(ClipRegion region, PdfPath path, PdfFillRule rule)
    {
        if (region.IsEmpty || path.Points.IsEmpty)
        {
            return new ClipRegion(default);
        }

        PdfRectangle bounds = region.Bounds.Intersect(path.Bounds);
        if (bounds.IsEmpty || (region.Outline is null && PathConverter.ToRectangle(path) is not null))
        {
            return new ClipRegion(bounds);
        }

        if (Cut(region, path, rule) is not { } common || MarkWriter.ToPath(common, PdfMatrix.Identity) is not { } outline)
        {
            guard.Aggregator?.Report(DiagnosticDescriptors.PdfClipApproximated);
            return new ClipRegion(bounds, region.Outline);
        }

        return common.Points.IsEmpty ? new ClipRegion(default)
            : PathConverter.ToRectangle(common) is { } rectangle ? new ClipRegion(rectangle)
            : new ClipRegion(common.Bounds, outline);
    }
}
