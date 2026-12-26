// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.AgentInterface;
using PowerSharp.Diffing;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Rendering.Text;
using PowerSharp.RichText;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Vision;

/// <summary>A part of a page that changes are in.</summary>
/// <param name="Bounds">The part, in points of the page.</param>
/// <param name="Changes">The changes, in the order of the diff; one element can have several.</param>
internal sealed record ChangedRegion(RectangleF Bounds, IReadOnlyList<DiffChange> Changes);

/// <summary>
/// Finds where the changes of a diff are on the page of a slide (spec 40 FR-ENH-005, T40.03.01). The places come from the elements of the built page and, for text, from the lines of
/// its layout; pixels are not compared.
/// </summary>
internal static class ChangedRegions
{
    // A line without a height still gets a region that one can see.
    private const float LeastSide = 2;

    /// <summary>Finds the regions of one page.</summary>
    /// <param name="page">The built page.</param>
    /// <param name="presentation">The deck of the page.</param>
    /// <param name="changes">The changes of the slide.</param>
    /// <param name="isAfter">Whether the page is of the after deck.</param>
    /// <param name="fonts">The fonts, or <see langword="null"/> for those that the presentation was loaded with (<see cref="LoadOptions.Fonts"/>).</param>
    /// <param name="ct">A token that cancels the layout of text.</param>
    /// <returns>The regions from top to bottom. No two of them overlap. A change that the page does not show is in none.</returns>
    internal static IReadOnlyList<ChangedRegion> Find(ScenePage page, Presentation presentation, IReadOnlyList<DiffChange> changes, bool isAfter, IFontProvider? fonts, CancellationToken ct)
    {
        SizeF size = page.DisplayList.PageSize;
        var whole = new RectangleF(0, 0, size.Width, size.Height);
        var texts = new Dictionary<TextBody, TextMeasurement?>();
        var regions = new List<(RectangleF Bounds, List<int> Changes)>();
        for (int i = 0; i < changes.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            if ((isAfter ? changes[i].AfterRef : changes[i].BeforeRef) is not { } reference || BoundsOf(changes[i], reference) is not { IsFinite: true } bounds)
            {
                continue;
            }

            bounds = AtLeast(bounds);
            if (bounds.IntersectsWith(whole))
            {
                regions.Add((bounds, [i]));
            }
        }

        return
        [
            .. Merge(regions).OrderBy(static region => region.Bounds.Y).ThenBy(static region => region.Bounds.X)
                .Select(region => new ChangedRegion(region.Bounds, [.. region.Changes.Order().Select(index => changes[index])])),
        ];

        RectangleF? BoundsOf(DiffChange change, ElementRef reference)
        {
            if (reference.Parent is null)
            {
                // The slide itself: all of it is new or gone. Another change of it, such as its transition, has no place on the page.
                return change.Kind is DiffChangeKind.Added or DiffChangeKind.Removed ? whole : null;
            }

            ElementMetrics? element = null;
            for (ElementRef? at = reference.Range is null ? reference : reference.WithRange(null); at is not null && element is null; at = at.Parent)
            {
                element = page.Metrics.Find(at);
            }

            return element is null ? null : (change.ElementKind == DiffElementKind.Text ? LinesOf(reference) : null) ?? element.VisualBounds;
        }

        // The lines that the range of a paragraph touches, or all lines of a paragraph.
        RectangleF? LinesOf(ElementRef reference)
        {
            ElementRef plain = reference.Range is null ? reference : reference.WithRange(null);
            if (plain.Parent is not { } parent
                || !RefResolver.Default.TryResolve(presentation, plain, out object? node, out _) || node is not Paragraph paragraph
                || !RefResolver.Default.TryResolve(presentation, parent, out object? holder, out _) || (holder as TextBody ?? (holder as ITextBodyOwner)?.TextBody) is not { } body)
            {
                return null;
            }

            if (!texts.TryGetValue(body, out TextMeasurement? measured))
            {
                measured = PlacedText.TryCreate(body, SharedFonts.For(presentation, fonts), ct)?.Measure();
                texts.Add(body, measured);
            }

            int index = IndexOf(body, paragraph);
            if (measured is null || index < 0)
            {
                return null;
            }

            ParagraphMeasurement lines = measured.Paragraphs[index];
            if (reference.Range is not { } range)
            {
                return lines.Bounds?.Slide;
            }

            var touched = lines.Runs.Where(run => Touches(run, range)).Select(static run => run.LineIndex).ToHashSet();
            RectangleF? bounds = null;
            foreach (RunMeasurement run in lines.Runs.Where(run => touched.Contains(run.LineIndex)))
            {
                bounds = bounds is { } before ? VisualBounds.Unite(before, run.Bounds.Slide) : run.Bounds.Slide;
            }

            return bounds ?? lines.Bounds?.Slide;
        }
    }

    // Two regions that overlap become the rectangle around both, which can overlap with others in turn.
    private static List<(RectangleF Bounds, List<int> Changes)> Merge(List<(RectangleF Bounds, List<int> Changes)> regions)
    {
        var apart = new List<(RectangleF Bounds, List<int> Changes)>(regions.Count);
        foreach ((RectangleF Bounds, List<int> Changes) region in regions)
        {
            (RectangleF bounds, List<int> changes) = region;
            for (int k; (k = apart.FindIndex(other => other.Bounds.IntersectsWith(bounds))) >= 0; apart.RemoveAt(k))
            {
                bounds = VisualBounds.Unite(apart[k].Bounds, bounds);
                changes.AddRange(apart[k].Changes);
            }

            apart.Add((bounds, changes));
        }

        return apart;
    }

    // An empty range is where text was removed or added; it touches the run that it stands at.
    private static bool Touches(RunMeasurement run, RefRange range)
    {
        int end = run.Start + run.Length;
        return range.Length == 0 ? run.Start <= range.Start && range.Start <= end : run.Start < range.End && range.Start < end;
    }

    private static int IndexOf(TextBody body, Paragraph paragraph)
    {
        for (int i = 0; i < body.Paragraphs.Count; i++)
        {
            if (ReferenceEquals(body.Paragraphs[i], paragraph))
            {
                return i;
            }
        }

        return -1;
    }

    private static RectangleF AtLeast(RectangleF bounds)
    {
        float width = Math.Max(bounds.Width, LeastSide);
        float height = Math.Max(bounds.Height, LeastSide);
        return new RectangleF(bounds.X - ((width - bounds.Width) / 2), bounds.Y - ((height - bounds.Height) / 2), width, height);
    }
}
