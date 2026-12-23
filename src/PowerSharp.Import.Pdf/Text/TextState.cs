// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using PowerSharp.Import.Pdf.Document;

namespace PowerSharp.Import.Pdf.Text;

/// <summary>
/// The text matrix and the text line matrix of a content stream (ISO 32000-2 section 9.4.1). Unlike <see cref="Content.PdfTextState"/> they are not part of the
/// graphics state: <c>BT</c> and <c>ET</c> reset them (spec 31 FR-IMP-220).
/// </summary>
internal sealed class TextPosition
{
    /// <summary>Gets the matrix from text space to user space for the next glyph, without size, scaling and rise.</summary>
    public PdfMatrix Matrix { get; private set; } = PdfMatrix.Identity;

    /// <summary>Gets the matrix of the start of the line.</summary>
    public PdfMatrix Line { get; private set; } = PdfMatrix.Identity;

    /// <summary>Resets both matrices, <c>BT</c> and <c>ET</c>.</summary>
    public void Reset()
    {
        Set(PdfMatrix.Identity);
    }

    /// <summary>Sets both matrices, <c>Tm</c>.</summary>
    /// <param name="matrix">The matrix.</param>
    public void Set(PdfMatrix matrix)
    {
        Matrix = matrix;
        Line = matrix;
    }

    /// <summary>Begins a line at an offset from the start of the current one, <c>Td</c>.</summary>
    /// <param name="x">The offset along the line.</param>
    /// <param name="y">The offset across the line.</param>
    public void MoveLine(double x, double y)
    {
        Set(Translate(Line, x, y));
    }

    /// <summary>Moves on after a glyph or an adjustment.</summary>
    /// <param name="x">The horizontal displacement in text space.</param>
    /// <param name="y">The vertical displacement in text space.</param>
    public void Advance(double x, double y)
    {
        Matrix = Translate(Matrix, x, y);
    }

    private static PdfMatrix Translate(in PdfMatrix matrix, double x, double y)
    {
        PdfPoint origin = matrix.Transform(x, y);
        return matrix with { E = origin.X, F = origin.Y };
    }
}
