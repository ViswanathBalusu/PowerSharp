// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Linq;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Layout;

namespace PowerSharp.Rendering.Scene;

/// <summary>Cuts glyph runs where a marker ends (FR-SCN-502). Every glyph keeps its place and its cluster.</summary>
internal static class GlyphRunSplitter
{
    /// <summary>
    /// Cuts a run of the layout, which joins neighboring runs of the presentation that look the same, at the ends of those runs. The pieces are in visual
    /// order. A cluster that crosses an end, for example a ligature, stays whole in the run in which it starts.
    /// </summary>
    /// <param name="run">The run.</param>
    /// <param name="getUnit">Gets the index of the run of the presentation that holds an offset in the paragraph.</param>
    /// <returns>The pieces with their units; the run itself when it lies in one unit or shows other characters than the presentation has.</returns>
    internal static IEnumerable<(PositionedGlyphRun Piece, int Unit)> Split(PositionedGlyphRun run, Func<int, int> getUnit)
    {
        GlyphRun glyphs = run.Run;
        int first = getUnit(run.Start);
        if (glyphs.SourceText.Length != run.Length || run.Length == 0 || getUnit(run.Start + run.Length - 1) == first)
        {
            yield return (run, first);
            yield break;
        }

        int start = 0;
        double pen = 0;
        while (start < glyphs.GlyphCount)
        {
            int unit = getUnit(run.Start + glyphs.Clusters[start].Start);
            int end = start;
            double advance = 0;
            for (; end < glyphs.GlyphCount && getUnit(run.Start + glyphs.Clusters[end].Start) == unit; end++)
            {
                advance += glyphs.Positions.Advances[end];
            }

            yield return (Cut(run, start, end, (float)pen), unit);
            pen += advance;
            start = end;
        }
    }

    private static PositionedGlyphRun Cut(PositionedGlyphRun run, int start, int end, float pen)
    {
        GlyphRun glyphs = run.Run;
        GlyphCluster[] clusters = glyphs.Clusters[start..end].ToArray();
        int from = clusters.Min(static cluster => cluster.Start);
        int to = clusters.Max(static cluster => cluster.End);
        for (int i = 0; i < clusters.Length; i++)
        {
            clusters[i] = new GlyphCluster(clusters[i].Start - from, clusters[i].Length);
        }

        PointF origin = glyphs.Orientation == GlyphOrientation.Vertical
            ? new PointF(glyphs.Origin.X, glyphs.Origin.Y + pen)
            : new PointF(glyphs.Origin.X + pen, glyphs.Origin.Y);
        var piece = GlyphRun.Create(
            glyphs.Face,
            glyphs.EmSize,
            glyphs.GlyphIds[start..end],
            GlyphPositions.Create(glyphs.Positions.Advances[start..end], glyphs.Positions.Offsets[start..end]),
            origin,
            glyphs.Orientation,
            glyphs.BidiLevel,
            glyphs.Language,
            glyphs.SourceText[from..to],
            clusters,
            glyphs.GlyphForms[start..end],
            glyphs.SyntheticStyle);
        return run with
        {
            Run = piece,
            Start = run.Start + from,
            Length = to - from,
            HeightTransforms = run.HeightTransforms is { } heights ? [.. heights.Skip(start).Take(end - start)] : null,
        };
    }
}
