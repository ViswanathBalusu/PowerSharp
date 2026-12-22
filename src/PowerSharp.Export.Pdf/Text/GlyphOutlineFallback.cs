// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics.Paths;
using PowerSharp.Graphics.Text;
using Path = PowerSharp.Graphics.Paths.Path;

namespace PowerSharp.Export.Pdf.Text;

/// <summary>Gets the outlines of glyphs that must not be shown as text, such as glyph 0 in PDF/A-2 and later and PDF/UA (spec 27 FR-PDF-192, FR-PDF-197).</summary>
internal static class GlyphOutlineFallback
{
    /// <summary>Gets the outline of one glyph where the run has it.</summary>
    /// <param name="run">The run.</param>
    /// <param name="index">The index of the glyph.</param>
    /// <returns>The outline in the space of the run, for the nonzero rule.</returns>
    public static Path GetOutline(GlyphRun run, int index)
    {
        Path outline = run.Face.GetOutline(run.GetGlyphId(index));
        if (outline.IsEmpty)
        {
            return Path.Empty;
        }

        if (run.SyntheticStyle.IsBold)
        {
            outline = SyntheticStyle.EmboldenOutline(outline, run.SyntheticStyle.BoldWidth);
        }

        Matrix3x2 matrix = GlyphRunGeometry.GetGlyphTransforms(run)[index];
        return PathTransform.Transform(outline, matrix);
    }
}
