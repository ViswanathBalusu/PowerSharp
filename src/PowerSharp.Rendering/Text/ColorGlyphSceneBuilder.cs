// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Numerics;
using PowerSharp.Diagnostics;
using PowerSharp.Formatting;
using PowerSharp.Graphics.Building;
using PowerSharp.Graphics.Paints;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Resources;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Rendering.Scene;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Rendering.Text;

/// <summary>A run cut where glyphs with colors of their own begin and end.</summary>
/// <param name="Run">The glyphs of the part with their text.</param>
/// <param name="Glyphs">The color glyphs, one entry per glyph and <see langword="null"/> for one without; <see langword="null"/> for a part that is ordinary text.</param>
internal readonly record struct ColorGlyphSegment(GlyphRun Run, ColorGlyphContent?[]? Glyphs);

/// <summary>
/// Draws emoji and other color glyphs of a run (FR-LYT-334 to FR-LYT-338). Each color glyph is a sub-list that every page has once; an
/// invisible glyph run over them keeps the text searchable.
/// </summary>
internal static class ColorGlyphSceneBuilder
{
    /// <summary>Cuts a run into color glyphs and ordinary text.</summary>
    /// <param name="run">The run.</param>
    /// <param name="coordinates">The variation instance of the face.</param>
    /// <param name="fill">The fill of the text.</param>
    /// <param name="hasOutline">Whether the text has an outline.</param>
    /// <param name="line">The line of the run.</param>
    /// <returns>The parts in visual order, or <see langword="null"/> when all of the run is ordinary text.</returns>
    internal static ColorGlyphSegment[]? Split(GlyphRun run, in VariationCoordinates coordinates, Fill fill, bool hasOutline, in TextLineFrame line)
    {
        if (run.Face is not FontFace face || face.ColorFormats == ColorGlyphFormats.None)
        {
            return null;
        }

        PageBuildState page = line.Element.Page;
        ColorGlyphMode mode = page.Options.ColorGlyphs;
        bool usesTextPaint = mode == ColorGlyphMode.Never || (mode == ColorGlyphMode.PowerPoint && (fill is not SolidFill || hasOutline));
        if (mode == ColorGlyphMode.PowerPoint && fill is NoFill)
        {
            return null;
        }

        // PowerPoint ignores the transparency of the fill for color glyphs, also where a glyph uses the color of the text.
        ColorF textColor = fill is SolidFill solid ? SolidPaintMapper.Map(solid.Color, page.Colors.Theme).Color with { A = 1f } : new ColorF(0, 0, 0, 1);
        var glyphs = new ColorGlyphContent?[run.GlyphCount];
        bool any = false;
        for (int i = 0; i < glyphs.Length; i++)
        {
            ushort glyph = (ushort)run.GetGlyphId(i);
            bool isPlain = usesTextPaint || (mode == ColorGlyphMode.PowerPoint && IsKeycap(run, i));
            bool hasOutlineForm = isPlain && !face.GetOutline(glyph, coordinates).IsEmpty;
            if (isPlain && (hasOutlineForm || mode == ColorGlyphMode.Never))
            {
                if (mode == ColorGlyphMode.Never && page.Request.Caches.ColorGlyphs.Get(page, ColorGlyphSelector.GetKey(face, glyph, coordinates, textColor, run.EmSize)) is not null)
                {
                    page.ReportOnce(DiagnosticDescriptors.ColourGlyphFormatNotSupported, face.FamilyName, line.Element.Ref);
                }

                continue;
            }

            glyphs[i] = page.Request.Caches.ColorGlyphs.Get(page, ColorGlyphSelector.GetKey(face, glyph, coordinates, textColor, run.EmSize));
            any |= glyphs[i] is not null;
        }

        return any ? Cut(run, glyphs, face, coordinates) : null;
    }

    // PowerPoint shows a keycap, for example 1 with U+FE0F and U+20E3, always in the color of the text.
    private static bool IsKeycap(GlyphRun run, int glyph)
    {
        GlyphCluster cluster = run.Clusters[glyph];
        return run.SourceText.AsSpan(cluster.Start, cluster.Length).Contains('\u20E3');
    }

    /// <summary>Draws a part with color glyphs.</summary>
    /// <param name="segment">The part.</param>
    /// <param name="coordinates">The variation instance of the face.</param>
    /// <param name="paint">The paint of the glyphs in the part that have no colors of their own.</param>
    /// <param name="line">The line of the run.</param>
    internal static void Draw(in ColorGlyphSegment segment, in VariationCoordinates coordinates, PaintId? paint, in TextLineFrame line)
    {
        PageBuildState page = line.Element.Page;
        DisplayListBuilder builder = line.Element.Builder;
        GlyphRun run = segment.Run;
        Matrix3x2[] transforms = GlyphRunGeometry.GetGlyphTransforms(run);
        for (int i = 0; i < transforms.Length; i++)
        {
            if (segment.Glyphs![i] is { } glyph)
            {
                if (!page.ColorGlyphs.TryGetValue(glyph, out SubListId content))
                {
                    content = builder.ImportSubList(glyph.Content);
                    page.ColorGlyphs.Add(glyph, content);
                }

                builder.DrawList(content, glyph.ToEm * transforms[i]);
            }
            else if (paint is { } fill && ((FontFace)run.Face).GetOutline((ushort)run.GetGlyphId(i), coordinates) is { IsEmpty: false } outline)
            {
                float scale = 1f / ((FontFace)run.Face).UnitsPerEm;
                builder.FillPath(builder.AddPath(PathTransform.Transform(outline.Path, Matrix3x2.CreateScale(scale) * transforms[i])), fill);
            }
        }

        builder.DrawGlyphRun(builder.AddGlyphRun(run));
    }

    private static ColorGlyphSegment[] Cut(GlyphRun run, ColorGlyphContent?[] glyphs, FontFace face, in VariationCoordinates coordinates)
    {
        // Glyphs that share characters stay together. A blank belongs to what is before it, so that emoji with spaces are one part.
        int count = glyphs.Length;
        int[] kinds = new int[count];
        ReadOnlySpan<GlyphCluster> clusters = run.Clusters;
        for (int start = 0; start < count;)
        {
            int end = start + 1;
            while (end < count && clusters[end] == clusters[start])
            {
                end++;
            }

            bool isColor = false;
            bool isBlank = true;
            for (int i = start; i < end; i++)
            {
                isColor |= glyphs[i] is not null;
                isBlank &= face.GetOutline((ushort)run.GetGlyphId(i), coordinates).IsEmpty;
            }

            kinds.AsSpan(start, end - start).Fill(isColor ? 1 : isBlank && start > 0 ? kinds[start - 1] : 0);
            start = end;
        }

        if (Array.IndexOf(kinds, 0) < 0)
        {
            return [new ColorGlyphSegment(run, glyphs)];
        }

        var segments = new List<ColorGlyphSegment>();
        for (int start = 0; start < count;)
        {
            int end = start + 1;
            while (end < count && kinds[end] == kinds[start])
            {
                end++;
            }

            segments.Add(new ColorGlyphSegment(Slice(run, start, end), kinds[start] == 1 ? glyphs[start..end] : null));
            start = end;
        }

        return [.. segments];
    }

    // The glyphs from start to end with the characters they stand for.
    private static GlyphRun Slice(GlyphRun run, int start, int end)
    {
        ReadOnlySpan<GlyphCluster> clusters = run.Clusters[start..end];
        int first = int.MaxValue;
        int last = 0;
        foreach (GlyphCluster cluster in clusters)
        {
            first = Math.Min(first, cluster.Start);
            last = Math.Max(last, cluster.End);
        }

        var own = new GlyphCluster[clusters.Length];
        for (int i = 0; i < own.Length; i++)
        {
            own[i] = new GlyphCluster(clusters[i].Start - first, clusters[i].Length);
        }

        // The pen moves by the advances before the part, along the run.
        float pen = 0f;
        for (int i = 0; i < start; i++)
        {
            pen += run.Positions.GetAdvance(i);
        }

        PointF origin = run.Orientation == GlyphOrientation.Vertical ? new PointF(run.Origin.X, run.Origin.Y + pen) : new PointF(run.Origin.X + pen, run.Origin.Y);
        return GlyphRun.Create(
            run.Face,
            run.EmSize,
            run.GlyphIds[start..end],
            GlyphPositions.Create(run.Positions.Advances[start..end], run.Positions.Offsets[start..end]),
            origin,
            run.Orientation,
            run.BidiLevel,
            run.Language,
            run.SourceText[first..last],
            own,
            run.GlyphForms[start..end],
            run.SyntheticStyle);
    }
}
