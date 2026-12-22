// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Text;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Export.Svg.Text;

/// <summary>A piece of a glyph run that is written as one inner <c>tspan</c> (spec 29 section 6.4).</summary>
/// <param name="Text">The characters, which XML can hold.</param>
/// <param name="X">The absolute positions: one per character of a segment of single-character clusters, otherwise one.</param>
/// <param name="Y">The absolute baselines, one per position, or <see langword="null"/> when every glyph of the run is on its baseline.</param>
internal sealed record SvgTextSegment(string Text, float[] X, float[]? Y);

/// <summary>A cluster of a glyph run: characters and the glyphs that show them.</summary>
/// <param name="Start">The first character in the source text.</param>
/// <param name="Length">The number of UTF-16 units.</param>
/// <param name="FirstGlyph">The first glyph, in visual order.</param>
/// <param name="GlyphCount">The number of glyphs.</param>
internal readonly record struct SvgCluster(int Start, int Length, int FirstGlyph, int GlyphCount);

/// <summary>
/// Splits a horizontal glyph run into the segments of spec 29 section 6.4 (T29.08.01, FR-SVG-061): consecutive clusters of one BMP
/// character share a segment with an <c>x</c> list, every other cluster is a segment with one position.
/// </summary>
/// <remarks>
/// The segments are in the order of the text, also in a right-to-left run: every position is absolute, so the order on the page does not depend on
/// it, and a copy of the text is in reading order. Characters that XML does not allow, and control characters, are written as spaces, one for one, so
/// that a list keeps its length.
/// </remarks>
internal static class SvgTextSegmenter
{
    /// <summary>Lists the clusters of a run in the order of its text.</summary>
    /// <param name="run">The run.</param>
    /// <returns>The clusters; glyphs without characters are not listed.</returns>
    public static List<SvgCluster> GetClusters(GlyphRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        var clusters = new List<SvgCluster>(run.GlyphCount);
        ReadOnlySpan<GlyphCluster> sources = run.Clusters;
        for (int i = 0; i < sources.Length;)
        {
            GlyphCluster source = sources[i];
            int end = i + 1;
            while (end < sources.Length && sources[end] == source)
            {
                end++;
            }

            if (source.Length > 0)
            {
                clusters.Add(new SvgCluster(source.Start, source.Length, i, end - i));
            }

            i = end;
        }

        clusters.Sort(static (a, b) => a.Start != b.Start ? a.Start.CompareTo(b.Start) : a.FirstGlyph.CompareTo(b.FirstGlyph));
        return clusters;
    }

    /// <summary>Splits a run into segments.</summary>
    /// <param name="run">A horizontal run.</param>
    /// <returns>The segments in the order of the text; empty for a run without characters.</returns>
    public static List<SvgTextSegment> Split(GlyphRun run)
    {
        ArgumentNullException.ThrowIfNull(run);
        List<SvgCluster> clusters = GetClusters(run);
        var origins = new PointF[run.GlyphCount];
        run.CopyGlyphOrigins(origins);

        bool shifted = false;
        foreach (SvgCluster cluster in clusters)
        {
            shifted |= origins[Anchor(run, origins, cluster)].Y != run.Origin.Y;
        }

        var segments = new List<SvgTextSegment>();
        var text = new StringBuilder();
        var x = new List<float>();
        var y = new List<float>();
        void Close()
        {
            if (text.Length != 0)
            {
                segments.Add(new SvgTextSegment(text.ToString(), [.. x], shifted ? [.. y] : null));
                _ = text.Clear();
                x.Clear();
                y.Clear();
            }
        }

        foreach (SvgCluster cluster in clusters)
        {
            PointF origin = origins[Anchor(run, origins, cluster)];
            ReadOnlySpan<char> source = run.SourceText.AsSpan(cluster.Start, cluster.Length);
            if (cluster.Length > 1)
            {
                Close();
            }

            foreach (char c in source)
            {
                _ = text.Append(Clean(c));
            }

            x.Add(origin.X);
            y.Add(origin.Y);
            if (cluster.Length > 1)
            {
                Close();
            }
        }

        Close();
        return segments;
    }

    /// <summary>Replaces the characters that would change the length of a list or that XML does not allow.</summary>
    /// <param name="c">A UTF-16 unit.</param>
    /// <returns>The unit, or a space.</returns>
    public static char Clean(char c)
    {
        return c < ' ' || c is '\u007F' or '\uFFFE' or '\uFFFF' ? ' ' : c;
    }

    // The glyph whose origin is the position of the cluster: its first glyph on the line, which is the base of a left-to-right cluster, and the leftmost one of a right-to-left cluster.
    private static int Anchor(GlyphRun run, PointF[] origins, SvgCluster cluster)
    {
        int anchor = cluster.FirstGlyph;
        if (run.IsRightToLeft)
        {
            for (int i = 1; i < cluster.GlyphCount; i++)
            {
                if (origins[cluster.FirstGlyph + i].X < origins[anchor].X)
                {
                    anchor = cluster.FirstGlyph + i;
                }
            }
        }

        return anchor;
    }
}
