// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Numerics;
using PowerSharp.Graphics.Text;

namespace PowerSharp.Export.Pdf.Text;

/// <summary>
/// Builds text matrices (spec 27 FR-PDF-194, FR-PDF-199, FR-PDF-204, section 6.4). The page has y down and text space has y up, so every matrix flips.
/// The em size is not in the matrix; <c>Tf</c> has it.
/// </summary>
internal static class TextMatrixBuilder
{
    /// <summary>Tells whether every glyph of a run needs a matrix of its own, as in vertical text.</summary>
    /// <param name="run">The run.</param>
    /// <returns>Whether the run is vertical.</returns>
    public static bool IsPerGlyph(GlyphRun run)
    {
        return run.Orientation == GlyphOrientation.Vertical;
    }

    /// <summary>Gets the linear part and the origin of each glyph, from the matrices that every backend uses.</summary>
    /// <param name="run">The run.</param>
    /// <returns>One matrix per glyph, from text space at the size of the run to the space of the run.</returns>
    public static Matrix3x2[] GetGlyphMatrices(GlyphRun run)
    {
        Matrix3x2[] matrices = GlyphRunGeometry.GetGlyphTransforms(run);
        float size = run.EmSize;
        for (int i = 0; i < matrices.Length; i++)
        {
            Matrix3x2 matrix = matrices[i];
            matrices[i] = new Matrix3x2(matrix.M11 / size, matrix.M12 / size, matrix.M21 / size, matrix.M22 / size, matrix.M31, matrix.M32);
        }

        return matrices;
    }
}
