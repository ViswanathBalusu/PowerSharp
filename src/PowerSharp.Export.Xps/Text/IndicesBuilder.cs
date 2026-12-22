// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using PowerSharp.Graphics.Text;

namespace PowerSharp.Export.Xps.Text;

/// <summary>One glyph of a run as <see cref="IndicesBuilder"/> takes it: its place in visual order, the left edge of its advance cell and the cell width in points.</summary>
internal readonly record struct IndexedGlyph(int Visual, uint GlyphId, double CellLeft, double CellWidth, double OffsetX, double OffsetY, double NominalAdvance);

/// <summary>The <c>OriginX</c>, <c>Indices</c> and <c>UnicodeString</c> of one <c>Glyphs</c> element.</summary>
internal readonly record struct GlyphsText(double OriginX, string Indices, string? UnicodeString);

/// <summary>A cluster of a run: glyphs (in logical order) and the UTF-16 code units that they show.</summary>
internal readonly record struct TextCluster(int FirstGlyph, int GlyphCount, int Start, int Length);

/// <summary>Builds the <c>Indices</c> of spec 28 section 6.3 (FR-XPS-061 to FR-XPS-063).</summary>
internal static class IndicesBuilder
{
    /// <summary>Gets the glyphs of a run in logical order: the visual order, reversed for a right-to-left run.</summary>
    public static IndexedGlyph[] Glyphs(GlyphRun run, Func<uint, double> nominalAdvance)
    {
        int count = run.GlyphCount;
        var glyphs = new IndexedGlyph[count];
        double pen = run.Origin.X;
        for (int i = 0; i < count; i++)
        {
            double advance = run.Positions.GetAdvance(i);
            PowerSharp.Primitives.Geometry.PointF offset = run.Positions.GetOffset(i);
            uint id = run.GetGlyphId(i);
            glyphs[run.IsRightToLeft ? count - 1 - i : i] = new IndexedGlyph(i, id, pen, advance, offset.X, offset.Y, nominalAdvance(id));
            pen += advance;
        }

        return glyphs;
    }

    /// <summary>
    /// Splits the logical glyphs into clusters that cover the text in order: a boundary lies where every later glyph starts after the current cluster
    /// and at or after the end of every earlier one, so that reordered glyphs join one cluster.
    /// </summary>
    public static TextCluster[] Clusters(GlyphRun run, ReadOnlySpan<IndexedGlyph> glyphs)
    {
        int count = glyphs.Length;
        int length = run.SourceText.Length;
        if (count == 0)
        {
            return [];
        }

        ReadOnlySpan<GlyphCluster> source = run.Clusters;
        if (length == 0 || source.Length != count)
        {
            var bare = new TextCluster[count];
            for (int i = 0; i < count; i++)
            {
                bare[i] = new TextCluster(i, 1, 0, 0);
            }

            return bare;
        }

        int[] minimum = new int[count];
        int low = int.MaxValue;
        for (int i = count - 1; i >= 0; i--)
        {
            low = Math.Min(low, source[glyphs[i].Visual].Start);
            minimum[i] = low;
        }

        var bounds = new List<(int Glyph, int Start)> { (0, 0) };
        int end = 0;
        for (int i = 0; i < count; i++)
        {
            if (i > 0 && minimum[i] > bounds[^1].Start && minimum[i] >= end && minimum[i] < length)
            {
                bounds.Add((i, minimum[i]));
            }

            GlyphCluster cluster = source[glyphs[i].Visual];
            end = Math.Max(end, cluster.Start + cluster.Length);
        }

        var clusters = new TextCluster[bounds.Count];
        for (int k = 0; k < bounds.Count; k++)
        {
            (int glyph, int start) = bounds[k];
            (int nextGlyph, int nextStart) = k + 1 < bounds.Count ? bounds[k + 1] : (count, length);
            clusters[k] = new TextCluster(glyph, nextGlyph - glyph, start, nextStart - start);
        }

        return clusters;
    }

    /// <summary>Builds one element over consecutive clusters.</summary>
    /// <param name="run">The run.</param>
    /// <param name="glyphs">The glyphs of the run in logical order.</param>
    /// <param name="clusters">The clusters of the element, consecutive.</param>
    public static GlyphsText Build(GlyphRun run, ReadOnlySpan<IndexedGlyph> glyphs, ReadOnlySpan<TextCluster> clusters)
    {
        bool rtl = run.IsRightToLeft;
        double em = run.EmSize;
        IndexedGlyph first = glyphs[clusters[0].FirstGlyph];
        double origin = rtl ? first.CellLeft + first.CellWidth : first.CellLeft;
        double pen = origin;
        var indices = new StringBuilder();
        int textStart = clusters[0].Start;
        int textEnd = clusters[^1].Start + clusters[^1].Length;
        foreach (TextCluster cluster in clusters)
        {
            for (int g = 0; g < cluster.GlyphCount; g++)
            {
                IndexedGlyph glyph = glyphs[cluster.FirstGlyph + g];
                if (indices.Length != 0)
                {
                    _ = indices.Append(';');
                }

                if (g == 0 && cluster.Length > 0 && (cluster.Length > 1 || cluster.GlyphCount > 1))
                {
                    _ = indices.Append(CultureInfo.InvariantCulture, $"({cluster.Length}:{cluster.GlyphCount})");
                }

                // Section 6.3: the advance is measured from the rounded pen to the next cell edge, so that the error never accumulates.
                double next = rtl ? glyph.CellLeft : glyph.CellLeft + glyph.CellWidth;
                double advance = Round2(100d * (rtl ? pen - next : next - pen) / em);
                double u = rtl
                    ? Round2(100d * (pen - glyph.NominalAdvance - (glyph.CellLeft + glyph.OffsetX)) / em)
                    : Round2(100d * (glyph.CellLeft + glyph.OffsetX - pen) / em);
                double v = Round2(-100d * glyph.OffsetY / em);
                string a = advance == Round2(100d * glyph.NominalAdvance / em) ? string.Empty : Format(advance);
                string uText = u == 0d ? string.Empty : Format(u);
                string vText = v == 0d ? string.Empty : Format(v);
                _ = indices.Append(CultureInfo.InvariantCulture, $"{glyph.GlyphId}");
                if (vText.Length != 0)
                {
                    _ = indices.Append(',').Append(a).Append(',').Append(uText).Append(',').Append(vText);
                }
                else if (uText.Length != 0)
                {
                    _ = indices.Append(',').Append(a).Append(',').Append(uText);
                }
                else if (a.Length != 0)
                {
                    _ = indices.Append(',').Append(a);
                }

                pen += (rtl ? -advance : advance) * em / 100d;
            }
        }

        string? text = textEnd > textStart ? Escape(run.SourceText.AsSpan(textStart, textEnd - textStart)) : null;
        return new GlyphsText(origin, indices.ToString(), text);
    }

    /// <summary>Makes the value of a <c>UnicodeString</c>: characters that XML cannot hold become spaces, and a leading brace is escaped (FR-XPS-063).</summary>
    public static string Escape(ReadOnlySpan<char> text)
    {
        var builder = new StringBuilder(text.Length + 2);
        if (text.Length != 0 && text[0] == '{')
        {
            _ = builder.Append("{}");
        }

        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (char.IsHighSurrogate(c) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                _ = builder.Append(c).Append(text[++i]);
                continue;
            }

            _ = builder.Append(c < ' ' || char.IsSurrogate(c) || c >= '\uFFFE' ? ' ' : c);
        }

        return builder.ToString();
    }

    private static double Round2(double value)
    {
        double rounded = Math.Round(value, 2, MidpointRounding.AwayFromZero);
        return rounded == 0d ? 0d : rounded;
    }

    private static string Format(double value)
    {
        return value.ToString("0.##", CultureInfo.InvariantCulture);
    }
}
