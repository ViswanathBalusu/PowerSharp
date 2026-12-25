// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using PowerSharp.Animation;
using PowerSharp.Graphics.Paths;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Primitives.Limits;
using PowerSharp.Rendering.Animation;
using PowerSharp.Rendering.Export;
using PowerSharp.Rendering.Raster;
using PowerSharp.RichText;
using PowerSharp.Shapes;

namespace PowerSharp.Rendering.Scene;

/// <summary>
/// Where the exporters of documents get their pages from (FR-SCN-493): one session for each export, the slides of its selection and the pages in order.
/// </summary>
internal sealed class ExportPageSource : IDisposable
{
    private readonly Presentation _presentation;

    /// <summary>Creates the session of an export.</summary>
    /// <param name="presentation">The presentation. It must not change during the export.</param>
    /// <param name="rendering">How the pages are built.</param>
    /// <param name="layout">What the pages show; it takes the place of <see cref="RenderOptions.PageLayout"/>.</param>
    /// <param name="limits">The limits of the export, or <see langword="null"/> for <see cref="ResourceLimits.Server"/>.</param>
    internal ExportPageSource(Presentation presentation, RenderOptions rendering, PageLayoutOptions layout, ResourceLimits? limits = null)
    {
        _presentation = presentation;
        Session = SessionIslands.CreateSession(presentation, rendering with { PageLayout = layout }, fonts: null, CacheSwitch.Export, RasterLimits.From(limits ?? ResourceLimits.Server));
    }

    internal RenderSession Session { get; }

    internal Presentation Presentation => _presentation;

    public void Dispose()
    {
        Session.Dispose();
    }

    /// <summary>Lists the pages of a selection; it is empty when the selection has no slide.</summary>
    /// <param name="selection">The slides, by their positions from 1.</param>
    internal IReadOnlyList<PageRef> GetPages(ExportPageSelection selection)
    {
        bool withHidden = Session.Options.IncludeHiddenSlides;
        IReadOnlyList<int> positions = (withHidden ? selection with { IncludeHidden = true } : selection).Resolve(_presentation);
        if (positions.Count == 0)
        {
            return [];
        }

        int[] indexes = new int[positions.Count];
        for (int i = 0; i < indexes.Length; i++)
        {
            indexes[i] = positions[i] - 1;
        }

        return Session.GetPages(PageSelection.Slides(indexes) with { IncludeHidden = true });
    }

    /// <summary>Builds pages in the order of the list, up to a number of them ahead on other threads.</summary>
    internal IEnumerable<ScenePage> Build(IReadOnlyList<PageRef> pages, int maxDegreeOfParallelism, CancellationToken ct)
    {
        return Session.BuildPages(pages, maxDegreeOfParallelism, ct);
    }

    /// <summary>Gets the box around characters of a shape on its page, for exporters that move them by themselves (FR-WEB-161).</summary>
    /// <param name="page">The page.</param>
    /// <param name="reference">The ref of the shape.</param>
    /// <param name="range">The characters, counted from the start of the text, with the bullets of the paragraphs that begin in them; or <see langword="null"/> for all of the text.</param>
    /// <returns>The box in points, or <see langword="null"/> when there is no such text.</returns>
    internal static RectangleF? GetTextBounds(ScenePage page, string reference, (int Start, int Length)? range)
    {
        if (page.Texts.FirstOrDefault(text => text.Ref == reference) is not { } text)
        {
            return null;
        }

        if (range is not { } part)
        {
            return Move(text.Layout.ContentBounds, text);
        }

        RectangleF? box = null;
        for (int i = 0; i < text.Body.Paragraphs.Count; i++)
        {
            int start = AgentText.GetParagraphStart(text.Body, i);
            int length = AgentText.GetLength(text.Body.Paragraphs[i]);
            int from = Math.Max(part.Start - start, 0);
            int to = Math.Min(part.Start + part.Length - start, length);
            IEnumerable<RectangleF> boxes = to > from ? text.Layout.GetRangeRectangles(i, from, to - from) : [];
            if (from == 0 && to >= 0 && part.Start <= start)
            {
                boxes = boxes.Concat(text.Layout.Bullets.Where(bullet => bullet.ParagraphIndex == i).Select(static bullet => bullet.Bounds));
            }

            foreach (RectangleF one in boxes)
            {
                box = box is { } before
                    ? RectangleF.FromEdges(Math.Min(before.Left, one.Left), Math.Min(before.Top, one.Top), Math.Max(before.Right, one.Right), Math.Max(before.Bottom, one.Bottom))
                    : one;
            }
        }

        return box is { } all ? Move(all, text) : null;
    }

    /// <summary>Tells whether a state shows less of a shape than the slide declares: nothing, or not all of its text.</summary>
    /// <param name="state">The state.</param>
    /// <param name="shape">The shape.</param>
    internal static bool HidesPart(SlideAnimationState state, Shape shape)
    {
        for (Shape? at = shape; at is not null; at = at.ParentGroup)
        {
            if (state.Shapes.TryGetValue(at.Id, out TargetAnimationState? found) && (AnimatedSceneBuilder.IsHidden(found) || HidesText(found)))
            {
                return true;
            }
        }

        return false;
    }

    private static bool HidesText(TargetAnimationState state)
    {
        foreach (TextRangeState range in state.TextRanges)
        {
            if (AnimatedSceneBuilder.IsHidden(range))
            {
                return true;
            }
        }

        return false;
    }

    private static RectangleF Move(RectangleF box, SceneText text)
    {
        return PathTransform.Transform(TransitionFrame.Rectangle(box.Left, box.Top, box.Right, box.Bottom), text.Transform).Bounds;
    }
}
