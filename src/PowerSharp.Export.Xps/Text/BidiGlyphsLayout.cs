// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using System.Numerics;
using PowerSharp.Export.Xps.Fonts;
using PowerSharp.Export.Xps.Writer;
using PowerSharp.Graphics.Text;

namespace PowerSharp.Export.Xps.Text;

/// <summary>
/// Places vertical runs, one element per glyph (spec 28 FR-XPS-064). Right-to-left runs need no element of their own: <see cref="IndicesBuilder"/> takes them
/// in logical order and measures from the right edge (section 6.3).
/// </summary>
internal static class BidiGlyphsLayout
{
    // FR-XPS-064: one element per glyph, placed by the glyph transform of the display list (y-up em space), expressed for a y-down element at the origin.
    public static void WriteVertical(XpsPageEmitter emitter, GlyphRun run, XpsFont font, IndexedGlyph[] glyphs, ReadOnlySpan<TextCluster> clusters, string? color)
    {
        var transforms = new Matrix3x2[run.GlyphCount];
        GlyphRunGeometry.CopyGlyphTransforms(run, run.SyntheticStyle, transforms);
        double em = run.EmSize;
        foreach (TextCluster cluster in clusters)
        {
            for (int g = 0; g < cluster.GlyphCount; g++)
            {
                IndexedGlyph glyph = glyphs[cluster.FirstGlyph + g];
                Matrix3x2 m = transforms[glyph.Visual];
                string transform = XpsNumberFormat.Matrix(m.M11 / em, m.M12 / em, -m.M21 / em, -m.M22 / em, m.M31, m.M32);
                string? unicode = g == 0 && cluster.Length > 0 ? IndicesBuilder.Escape(run.SourceText.AsSpan(cluster.Start, cluster.Length)) : null;
                string indices = string.Create(CultureInfo.InvariantCulture, $"{glyph.GlyphId}");
                if (unicode is not null && cluster.Length > 1)
                {
                    indices = string.Create(CultureInfo.InvariantCulture, $"({cluster.Length}:1){indices}");
                }

                GlyphsWriter.Element(emitter, run, font, run.EmSize, 0d, 0d, indices, unicode, color, brush: null, bold: false, transform, level: 0);
            }
        }
    }
}
