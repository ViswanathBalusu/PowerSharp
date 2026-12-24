// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Diffing;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Rendering.Vision;

/// <summary>A highlighted region in the pixels of an image.</summary>
/// <param name="Number">The number of its badge and of its row in the legend.</param>
/// <param name="Kind">The kind of its changes; <see cref="DiffChangeKind.Changed"/> when it has several.</param>
/// <param name="Bounds">Where it is.</param>
/// <param name="Badge">Where the badge is, or <see langword="null"/> when the image has no room for it.</param>
internal sealed record DiffHighlight(int Number, DiffChangeKind Kind, PixelBounds Bounds, PixelBounds? Badge);

/// <summary>
/// Draws the highlighted regions of a visual diff over a finished page (spec 40 RR-ENH-001, T40.03.02): a fill that the content shows through, and an outline. Each kind of change has a
/// color and a dash pattern, so that the kinds can be told apart without color.
/// </summary>
/// <param name="below">The overlay of the caller, which is drawn first, or <see langword="null"/>.</param>
internal sealed class DiffOverlay(ISceneOverlay? below) : ISceneOverlay
{
    private const float FillAlpha = 0.16f;
    private const float LineWidth = 2;
    private const float EdgeWidth = 4;
    private const int Margin = 4;

    private IReadOnlyList<DiffHighlight> _highlights = [];
    private VisionView? _view;

    /// <summary>Gives the regions that are drawn from now on.</summary>
    /// <param name="highlights">The regions.</param>
    /// <param name="view">The image that their pixels are of.</param>
    internal void SetHighlights(IReadOnlyList<DiffHighlight> highlights, VisionView view)
    {
        _highlights = highlights;
        _view = view;
    }

    /// <summary>Gets the color of a kind of change; white text on it has a contrast of at least 4.5 to 1.</summary>
    internal static Rgba32 GetColor(DiffChangeKind kind)
    {
        return kind switch
        {
            DiffChangeKind.Added => new(0x1B, 0x7A, 0x2E, 255),
            DiffChangeKind.Removed => new(0xC6, 0x28, 0x28, 255),
            DiffChangeKind.Moved => new(0x8E, 0x24, 0xAA, 255),
            _ => new(0x15, 0x58, 0xC0, 255),
        };
    }

    /// <summary>Gets the dashes and gaps of the outline of a kind: a full line for added, long dashes for removed, short ones for changed, and a dash and a dot for moved.</summary>
    internal static ReadOnlySpan<float> GetDashes(DiffChangeKind kind)
    {
        return kind switch
        {
            DiffChangeKind.Added => [],
            DiffChangeKind.Removed => [12, 5],
            DiffChangeKind.Moved => [10, 4, 2, 4],
            _ => [4, 3],
        };
    }

    /// <inheritdoc/>
    public void Render(DisplayListBuilder builder, SceneMetrics metrics, PageRef page)
    {
        below?.Render(builder, metrics, page);
        if (_view is not { } view || _highlights.Count == 0)
        {
            return;
        }

        // From here on in pixels of the image.
        using BuilderScope pixels = builder.Transform(Matrix3x2.CreateScale(1 / view.ScaleX, 1 / view.ScaleY) * Matrix3x2.CreateTranslation(view.Region.X, view.Region.Y));
        foreach (DiffHighlight highlight in _highlights)
        {
            // The line goes around the region: on it, it would cover a line of text.
            PixelBounds region = highlight.Bounds;
            Draw(builder, highlight.Kind, MarkPlacer.Cut(new PixelBounds(region.X - Margin, region.Y - Margin, region.Width + (2 * Margin), region.Height + (2 * Margin)), view.Image));
        }

        // Badges come last, so that no outline crosses a number.
        foreach (DiffHighlight highlight in _highlights)
        {
            if (highlight.Badge is { } badge)
            {
                MarkOverlay.DrawBadge(builder, highlight.Number, badge, GetColor(highlight.Kind));
            }
        }
    }

    /// <summary>Draws the fill and the outline of one region, or of the sample in a legend.</summary>
    internal static void Draw(DisplayListBuilder builder, DiffChangeKind kind, PixelBounds bounds)
    {
        Rgba32 color = GetColor(kind);
        var area = new PathBuilder();
        MarkOverlay.AddRectangle(area, bounds.X, bounds.Y, bounds.Width, bounds.Height, 0);
        builder.FillPath(builder.AddPath(area.ToPath()), MarkOverlay.AddColor(builder, color, FillAlpha));

        // The line stays inside of the area, so that it is not cut at the edge of the slide.
        float inset = Math.Min(EdgeWidth / 2, Math.Min(bounds.Width, bounds.Height) / 2f);
        var line = new PathBuilder();
        MarkOverlay.AddRectangle(line, bounds.X + inset, bounds.Y + inset, bounds.Width - (2 * inset), bounds.Height - (2 * inset), 0);
        PathId outline = builder.AddPath(line.ToPath());
        builder.StrokePath(outline, builder.AddStroke(new StrokeStyle(EdgeWidth)), builder.AddPaint(new SolidPaint(new ColorF(1, 1, 1, 0.85f))));
        builder.StrokePath(outline, builder.AddStroke(new StrokeStyle(LineWidth, dashArray: GetDashes(kind))), MarkOverlay.AddColor(builder, color));
    }
}
