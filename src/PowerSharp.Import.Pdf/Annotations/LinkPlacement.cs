// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Text;

namespace PowerSharp.Import.Pdf.Annotations;

/// <summary>Glyphs that follow each other in a text mark and belong to a link.</summary>
/// <param name="Mark">The mark.</param>
/// <param name="First">The index of the first glyph.</param>
/// <param name="Count">The number of glyphs.</param>
internal readonly record struct LinkedGlyphs(TextMark Mark, int First, int Count);

/// <summary>A link with the text that it is on.</summary>
/// <param name="Link">The link.</param>
/// <param name="Glyphs">The text that gets the hyperlink; empty when the link needs a transparent shape above the content.</param>
internal sealed record PlacedLink(PdfLink Link, IReadOnlyList<LinkedGlyphs> Glyphs)
{
    /// <summary>Gets a value that tells whether the link becomes a transparent shape: it is on an image, or it does not cover text.</summary>
    public bool IsShape => Glyphs.Count == 0;
}

/// <summary>Finds the text that links are on (spec 31 FR-IMP-261).</summary>
internal static class LinkPlacement
{
    private const double MinCoverage = 0.5;

    // Links that cover the whole page many times would otherwise be compared with every glyph; those that are left become shapes.
    private const long MaxComparisons = 5_000_000;

    // A box that is cut by the four sides of an area gets at most one corner more for each side.
    private const int MaxCorners = 8;

    /// <summary>Places links.</summary>
    /// <param name="links">The links of the page.</param>
    /// <param name="marks">The text of the page. Invisible text takes no link, because it may not be imported.</param>
    /// <returns>The links in the same order.</returns>
    public static IReadOnlyList<PlacedLink> Place(IReadOnlyList<PdfLink> links, IEnumerable<TextMark> marks)
    {
        ArgumentNullException.ThrowIfNull(links);
        ArgumentNullException.ThrowIfNull(marks);
        List<(TextMark Mark, PdfRectangle Bounds)> texts = [];
        if (links.Count != 0)
        {
            foreach (TextMark mark in marks)
            {
                if (!mark.IsInvisible)
                {
                    texts.Add((mark, GetBounds(mark)));
                }
            }
        }

        long comparisons = 0;
        List<PlacedLink> placed = [];
        foreach (PdfLink link in links)
        {
            List<LinkedGlyphs> glyphs = [];
            ImmutableArray<PdfPoint> areas = link.Areas.IsEmpty ? Corners(link.Bounds) : link.Areas;
            foreach ((TextMark mark, PdfRectangle bounds) in texts)
            {
                if (++comparisons > MaxComparisons)
                {
                    break;
                }

                if (!bounds.Intersect(link.Bounds).IsEmpty)
                {
                    comparisons += (long)mark.Glyphs.Length * (areas.Length / 4);
                    AddCovered(mark, areas, glyphs);
                }
            }

            placed.Add(new PlacedLink(link, glyphs));
        }

        return placed;
    }

    private static ImmutableArray<PdfPoint> Corners(in PdfRectangle box)
    {
        return [new PdfPoint(box.X0, box.Y0), new PdfPoint(box.X1, box.Y0), new PdfPoint(box.X1, box.Y1), new PdfPoint(box.X0, box.Y1)];
    }

    private static PdfRectangle GetBounds(TextMark mark)
    {
        Span<PdfPoint> box = stackalloc PdfPoint[4];
        PdfRectangle bounds = default;
        for (int i = 0; i < mark.Glyphs.Length; i++)
        {
            mark.GetBox(mark.Glyphs[i], box);
            var next = PdfRectangle.Around(box);
            bounds = i == 0 ? next : new PdfRectangle(
                Math.Min(bounds.X0, next.X0), Math.Min(bounds.Y0, next.Y0), Math.Max(bounds.X1, next.X1), Math.Max(bounds.Y1, next.Y1));
        }

        return bounds;
    }

    private static void AddCovered(TextMark mark, ImmutableArray<PdfPoint> areas, List<LinkedGlyphs> glyphs)
    {
        int first = -1;
        for (int i = 0; i <= mark.Glyphs.Length; i++)
        {
            // A glyph without a width, such as a combining accent, belongs to the one in front of it.
            bool covered = i < mark.Glyphs.Length && (mark.Glyphs[i].Width == 0 ? first >= 0 : IsCovered(mark, mark.Glyphs[i], areas));
            if (covered && first < 0)
            {
                first = i;
            }
            else if (!covered && first >= 0)
            {
                glyphs.Add(new LinkedGlyphs(mark, first, i - first));
                first = -1;
            }
        }
    }

    private static bool IsCovered(TextMark mark, in TextGlyph glyph, ImmutableArray<PdfPoint> areas)
    {
        Span<PdfPoint> box = stackalloc PdfPoint[4];
        mark.GetBox(glyph, box);
        double whole = Math.Abs(GetArea(box));
        double covered = 0;
        for (int i = 0; i + 3 < areas.Length; i += 4)
        {
            covered += GetCommonArea(box, areas.AsSpan(i, 4));
        }

        return whole > 0 && covered >= MinCoverage * whole;
    }

    // Cuts the box by the sides of the area, one after the other (both are convex).
    private static double GetCommonArea(ReadOnlySpan<PdfPoint> box, ReadOnlySpan<PdfPoint> area)
    {
        Span<PdfPoint> current = stackalloc PdfPoint[MaxCorners * 2];
        Span<PdfPoint> next = stackalloc PdfPoint[MaxCorners * 2];
        box.CopyTo(current);
        int count = box.Length;
        double sign = Math.Sign(GetArea(area));
        for (int side = 0; side < area.Length && count != 0; side++)
        {
            PdfPoint from = area[side];
            PdfPoint to = area[(side + 1) % area.Length];
            int kept = 0;
            for (int i = 0; i < count && kept + 2 <= next.Length; i++)
            {
                PdfPoint a = current[i];
                PdfPoint b = current[(i + 1) % count];
                double inA = sign * Side(from, to, a);
                double inB = sign * Side(from, to, b);
                if (inA >= 0)
                {
                    next[kept++] = a;
                }

                if (inA > 0 != inB > 0 && inA != 0 && inB != 0)
                {
                    double t = inA / (inA - inB);
                    next[kept++] = new PdfPoint(a.X + (t * (b.X - a.X)), a.Y + (t * (b.Y - a.Y)));
                }
            }

            next[..kept].CopyTo(current);
            count = kept;
        }

        return Math.Abs(GetArea(current[..count]));
    }

    private static double Side(PdfPoint from, PdfPoint to, PdfPoint point)
    {
        return ((to.X - from.X) * (point.Y - from.Y)) - ((to.Y - from.Y) * (point.X - from.X));
    }

    private static double GetArea(ReadOnlySpan<PdfPoint> polygon)
    {
        double twice = 0;
        for (int i = 0; i < polygon.Length; i++)
        {
            PdfPoint a = polygon[i];
            PdfPoint b = polygon[(i + 1) % polygon.Length];
            twice += ((a.X - polygon[0].X) * (b.Y - polygon[0].Y)) - ((b.X - polygon[0].X) * (a.Y - polygon[0].Y));
        }

        return twice / 2;
    }
}
