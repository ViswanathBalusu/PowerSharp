// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Primitives.Colors;

namespace PowerSharp.Rendering.Vision;

/// <summary>Draws the marks of a slide over its finished page (FR-AIX-171, FR-SCN-525).</summary>
/// <remarks>
/// The places depend on where the page has text, so a page is built twice in one session: first without marks, and again after <see cref="SetMarks"/>.
/// </remarks>
/// <param name="below">The overlay of the caller, which is drawn first, or <see langword="null"/>.</param>
internal sealed class MarkOverlay(ISceneOverlay? below) : ISceneOverlay
{
    // Half of the white line below an outline, and the shortest piece of an outline between two texts.
    private const float LineReach = 1.75f;
    private const float ShortestLine = 4;

    // White text has a contrast of at least 4.5 to 1 on each of them, and neighbours in the list differ in hue.
    private static readonly Rgba32[] s_colors =
    [
        new(0xC6, 0x28, 0x28, 255),
        new(0x15, 0x58, 0xC0, 255),
        new(0x1B, 0x7A, 0x2E, 255),
        new(0x8E, 0x24, 0xAA, 255),
        new(0xA8, 0x4B, 0x00, 255),
        new(0x00, 0x69, 0x7A, 255),
        new(0xAD, 0x14, 0x57, 255),
        new(0x3D, 0x3D, 0x3D, 255),
    ];

    private IReadOnlyList<MarkMapEntry> _entries = [];
    private VisionView? _view;
    private IReadOnlyList<PixelBounds>? _text;

    /// <summary>Gives the marks that are drawn from now on.</summary>
    /// <param name="entries">The elements with their badges.</param>
    /// <param name="view">The image that the pixels of the elements are of.</param>
    /// <param name="text">Where the image shows text, which outlines leave free, or <see langword="null"/> to draw no outlines.</param>
    internal void SetMarks(IReadOnlyList<MarkMapEntry> entries, VisionView view, IReadOnlyList<PixelBounds>? text)
    {
        _entries = entries;
        _view = view;
        _text = text;
    }

    /// <summary>Gets the color of a mark.</summary>
    internal static Rgba32 GetColor(int mark)
    {
        return s_colors[(mark - 1) % s_colors.Length];
    }

    /// <inheritdoc/>
    public void Render(DisplayListBuilder builder, SceneMetrics metrics, PageRef page)
    {
        below?.Render(builder, metrics, page);
        if (_view is not { } view || _entries.Count == 0)
        {
            return;
        }

        // From here on in pixels of the image.
        using BuilderScope pixels = builder.Transform(Matrix3x2.CreateScale(1 / view.ScaleX, 1 / view.ScaleY) * Matrix3x2.CreateTranslation(view.Region.X, view.Region.Y));
        PaintId white = builder.AddPaint(new SolidPaint(new ColorF(1, 1, 1, 1)));
        if (_text is { } text)
        {
            foreach (MarkMapEntry entry in _entries)
            {
                if (entry.Badge is { } badge)
                {
                    DrawOutline(builder, entry, badge, view.Image, text, white);
                }
            }
        }

        // Badges come last, so that no outline crosses a number.
        foreach (MarkMapEntry entry in _entries)
        {
            if (entry.Badge is { } badge)
            {
                DrawBadge(builder, entry.Mark, badge, GetColor(entry.Mark));
            }
        }
    }

    private static void DrawOutline(DisplayListBuilder builder, MarkMapEntry entry, PixelBounds badge, PixelBounds image, IReadOnlyList<PixelBounds> text, PaintId white)
    {
        PixelBounds element = MarkPlacer.Cut(entry.Bounds, image);

        // The line runs through the middle of the outermost pixels.
        var path = new PathBuilder();
        float left = element.X + 0.75f;
        float top = element.Y + 0.75f;
        float right = Math.Max(element.Right - 0.75f, left + 0.5f);
        float bottom = Math.Max(element.Bottom - 0.75f, top + 0.5f);
        foreach (float y in (ReadOnlySpan<float>)[top, bottom])
        {
            foreach ((float from, float to) in GetFreeParts(left, right, text, run => (run.Y - LineReach < y && y < run.Bottom + LineReach, run.X, run.Right)))
            {
                _ = path.MoveTo(new(from, y)).LineTo(new(to, y));
            }
        }

        foreach (float x in (ReadOnlySpan<float>)[left, right])
        {
            foreach ((float from, float to) in GetFreeParts(top, bottom, text, run => (run.X - LineReach < x && x < run.Right + LineReach, run.Y, run.Bottom)))
            {
                _ = path.MoveTo(new(x, from)).LineTo(new(x, to));
            }
        }
        if (MarkPlacer.GetDistance(badge, element) > 1)
        {
            Vector2 from = new(badge.X + (badge.Width / 2f), badge.Y + (badge.Height / 2f));
            _ = path.MoveTo(from).LineTo(new(Math.Clamp(from.X, element.X, element.Right), Math.Clamp(from.Y, element.Y, element.Bottom)));
        }

        var line = path.ToPath();
        if (line.IsEmpty)
        {
            return;
        }

        PathId outline = builder.AddPath(line);
        builder.StrokePath(outline, builder.AddStroke(new StrokeStyle(3.5f, StrokeCap.Round, StrokeJoin.Round)), white);
        builder.StrokePath(outline, builder.AddStroke(new StrokeStyle(1.5f, StrokeCap.Round, StrokeJoin.Round)), AddColor(builder, GetColor(entry.Mark)));
    }

    /// <summary>Gets the parts of an edge that cross no text, so that a line does not strike letters through.</summary>
    /// <param name="start">Where the edge starts.</param>
    /// <param name="end">Where it ends.</param>
    /// <param name="text">Where the image shows text.</param>
    /// <param name="project">Gets whether a run of text is on the line of the edge, and from where to where.</param>
    internal static List<(float From, float To)> GetFreeParts(float start, float end, IReadOnlyList<PixelBounds> text, Func<PixelBounds, (bool Crosses, float From, float To)> project)
    {
        var parts = new List<(float From, float To)> { (start, end) };
        foreach (PixelBounds run in text)
        {
            (bool crosses, float from, float to) = project(run);
            for (int i = parts.Count - 1; crosses && i >= 0; i--)
            {
                (float a, float b) = parts[i];
                if (from - LineReach < b && a < to + LineReach)
                {
                    parts.RemoveAt(i);
                    if (from - LineReach - a >= ShortestLine)
                    {
                        parts.Insert(i, (a, from - LineReach));
                    }

                    if (b - to - LineReach >= ShortestLine)
                    {
                        parts.Insert(i, (to + LineReach, b));
                    }
                }
            }
        }

        return parts;
    }

    /// <summary>Draws the badge of a number in a color on which white text can be read.</summary>
    internal static void DrawBadge(DisplayListBuilder builder, int mark, PixelBounds badge, Rgba32 color)
    {
        PaintId white = builder.AddPaint(new SolidPaint(new ColorF(1, 1, 1, 1)));
        float radius = badge.Height * 0.25f;
        var outer = new PathBuilder();
        AddRectangle(outer, badge.X, badge.Y, badge.Width, badge.Height, radius);
        builder.FillPath(builder.AddPath(outer.ToPath()), white);
        var inner = new PathBuilder();
        AddRectangle(inner, badge.X + 1.5f, badge.Y + 1.5f, badge.Width - 3, badge.Height - 3, Math.Max(radius - 1.5f, 0));
        builder.FillPath(builder.AddPath(inner.ToPath()), AddColor(builder, color));

        string number = mark.ToString(CultureInfo.InvariantCulture);
        float capHeight = MarkGlyphs.GetBadgeCapHeight(badge.Height);
        float x = badge.X + ((badge.Width - MarkGlyphs.Measure(number, capHeight)) / 2);
        MarkGlyphs.Draw(builder, number, x, badge.Y + ((badge.Height - capHeight) / 2), capHeight, 1.9f, white);
    }

    /// <summary>Adds a color as a paint.</summary>
    internal static PaintId AddColor(DisplayListBuilder builder, Rgba32 color, float alpha = 1)
    {
        return builder.AddPaint(new SolidPaint(new ColorF(color.R / 255f, color.G / 255f, color.B / 255f, alpha)));
    }

    /// <summary>Adds a rectangle, with round corners when a radius is given.</summary>
    internal static void AddRectangle(PathBuilder path, float x, float y, float width, float height, float radius)
    {
        float r = Math.Min(radius, Math.Min(width, height) / 2);
        float right = x + width;
        float bottom = y + height;
        if (r <= 0)
        {
            _ = path.MoveTo(new(x, y)).LineTo(new(right, y)).LineTo(new(right, bottom)).LineTo(new(x, bottom)).Close();
            return;
        }

        const float Quarter = MathF.PI / 2;
        var radii = new Vector2(r);
        _ = path.MoveTo(new(x + r, y)).LineTo(new(right - r, y)).ArcTo(new Vector2(right - r, y + r), radii, 0, -Quarter, Quarter)
            .LineTo(new(right, bottom - r)).ArcTo(new Vector2(right - r, bottom - r), radii, 0, 0, Quarter)
            .LineTo(new(x + r, bottom)).ArcTo(new Vector2(x + r, bottom - r), radii, 0, Quarter, Quarter)
            .LineTo(new(x, y + r)).ArcTo(new Vector2(x + r, y + r), radii, 0, 2 * Quarter, Quarter).Close();
    }
}
