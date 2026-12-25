// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using PowerSharp.Import.Pdf.Content;
using PowerSharp.Import.Pdf.Document;
using PowerSharp.Import.Pdf.Fonts;
using PowerSharp.Primitives.Geometry;

namespace PowerSharp.Import.Pdf.Text;

/// <summary>A glyph of a text mark.</summary>
/// <param name="Code">The character code in the string of the file.</param>
/// <param name="GlyphId">The glyph of the face of the font; 0 for every code of a font without outlines.</param>
/// <param name="Text">Its Unicode text. It is empty for a glyph whose text another glyph of its marked-content sequence has.</param>
/// <param name="Origin">The origin of its outline in page space.</param>
/// <param name="Advance">The displacement to the next glyph in page space, character and word spacing included.</param>
/// <param name="Width">The width in text space: 1 is one em, before size and scaling.</param>
/// <param name="Drawing">What a glyph of a Type 3 font paints, in the space that <see cref="TextMark.GetGlyphMatrix"/> leads from; <see langword="null"/> for other fonts.</param>
internal readonly record struct TextGlyph(uint Code, uint GlyphId, string Text, PdfPoint Origin, PdfPoint Advance, double Width, PageContent? Drawing = null);

/// <summary>The text that one operator shows (spec 31 FR-IMP-222).</summary>
internal sealed class TextMark : PageMark
{
    private const int InvisibleMode = 3;

    /// <summary>Initializes a mark.</summary>
    /// <param name="state">The graphics state.</param>
    /// <param name="scope">The marked-content sequence, or <see langword="null"/>.</param>
    /// <param name="font">The font.</param>
    /// <param name="matrix">The matrix from text space with the size of one em to page space, without a translation.</param>
    /// <param name="glyphs">The glyphs in the order of the file.</param>
    public TextMark(GraphicsState state, MarkedContentScope? scope, PdfFont font, in PdfMatrix matrix, ImmutableArray<TextGlyph> glyphs)
        : base(state, scope)
    {
        ArgumentNullException.ThrowIfNull(font);
        Font = font;
        Matrix = matrix;
        Glyphs = glyphs;
        Mode = state.Text.RenderingMode;
        Fill = RenderModes.Fills(Mode) && !state.Fill.IsNone ? state.Fill : null;
        Stroke = RenderModes.Strokes(Mode) && !state.Stroke.IsNone ? PdfStroke.From(state) : null;

        double length = Math.Sqrt((matrix.A * matrix.A) + (matrix.B * matrix.B));
        double lean = Math.Sqrt((matrix.C * matrix.C) + (matrix.D * matrix.D));
        Size = Math.Abs(matrix.Determinant) / length;
        Angle = DeterministicMath.Atan2(matrix.B, matrix.A);
        IsMirrored = matrix.Determinant < 0;
        Shear = DeterministicMath.Asin(Math.Clamp(((matrix.A * matrix.C) + (matrix.B * matrix.D)) / (length * lean), -1, 1));
        HorizontalScale = length / Size;
        CharacterSpacing = state.Text.CharacterSpacing * length / state.Text.FontSize;
        Rise = Size * state.Text.Rise / state.Text.FontSize;
    }

    /// <summary>Gets the font.</summary>
    public PdfFont Font { get; }

    /// <summary>Gets the matrix from text space with the size of one em to page space, without a translation.</summary>
    public PdfMatrix Matrix { get; }

    /// <summary>Gets the glyphs in the order of the file.</summary>
    public ImmutableArray<TextGlyph> Glyphs { get; private set; }

    /// <summary>Gets the text rendering mode from 0 to 7.</summary>
    public int Mode { get; private set; }

    /// <summary>Gets the paint of the glyphs, or <see langword="null"/> when they are not filled.</summary>
    public PdfPaint? Fill { get; private set; }

    /// <summary>Gets the line around the glyphs, or <see langword="null"/>.</summary>
    public PdfStroke? Stroke { get; private set; }

    /// <summary>Gets the size of the font in page space: the height of one em across the baseline.</summary>
    public double Size { get; }

    /// <summary>Gets the angle of the baseline in page space, in radians, counterclockwise.</summary>
    public double Angle { get; }

    /// <summary>Gets the angle by which the glyphs lean along the baseline, in radians; positive like italic type.</summary>
    public double Shear { get; }

    /// <summary>Gets a value that tells whether the glyphs are mirrored.</summary>
    public bool IsMirrored { get; }

    /// <summary>Gets the width of the glyphs relative to their height; 1 when they are not stretched.</summary>
    public double HorizontalScale { get; }

    /// <summary>Gets the character spacing in page space along the baseline.</summary>
    public double CharacterSpacing { get; }

    /// <summary>Gets the rise in page space across the baseline. The origins of the glyphs include it.</summary>
    public double Rise { get; }

    /// <summary>Gets a value that tells whether nothing is painted (modes 3 and 7).</summary>
    public bool IsInvisible => RenderModes.IsInvisible(Mode);

    /// <summary>Gets a value that tells whether the text is not part of the document, such as page numbers (FR-IMP-226).</summary>
    public bool IsArtifact => Scope?.IsArtifact == true;

    /// <summary>Gets a value that tells whether the text is written vertically (FR-IMP-225).</summary>
    public bool IsVertical => Font.IsVertical;

    /// <summary>Gets the matrix from text space with the size of one em to page space for a glyph.</summary>
    /// <param name="glyph">The glyph.</param>
    /// <returns>The matrix.</returns>
    public PdfMatrix GetGlyphMatrix(in TextGlyph glyph)
    {
        return Matrix with { E = glyph.Origin.X, F = glyph.Origin.Y };
    }

    /// <summary>Makes a copy with some of the glyphs.</summary>
    /// <param name="glyphs">The glyphs; at least one.</param>
    /// <returns>The copy.</returns>
    public TextMark WithGlyphs(ImmutableArray<TextGlyph> glyphs)
    {
        var copy = (TextMark)MemberwiseClone();
        copy.Glyphs = glyphs;
        return copy;
    }

    /// <summary>Makes a copy that paints nothing, for text over a picture that shows it.</summary>
    /// <param name="glyphs">The glyphs; at least one.</param>
    /// <returns>The copy.</returns>
    public TextMark ToInvisible(ImmutableArray<TextGlyph> glyphs)
    {
        TextMark copy = WithGlyphs(glyphs);
        copy.Mode = InvisibleMode;
        copy.Fill = null;
        copy.Stroke = null;
        return copy;
    }

    /// <summary>Gets the corners of the box of a glyph in order around it: its width, from the descent to the ascent of the font.</summary>
    /// <param name="glyph">The glyph.</param>
    /// <param name="corners">Receives the four corners in page space.</param>
    public void GetBox(in TextGlyph glyph, Span<PdfPoint> corners)
    {
        PdfMatrix matrix = GetGlyphMatrix(glyph);
        corners[0] = matrix.Transform(0, Font.Descent);
        corners[1] = matrix.Transform(glyph.Width, Font.Descent);
        corners[2] = matrix.Transform(glyph.Width, Font.Ascent);
        corners[3] = matrix.Transform(0, Font.Ascent);
    }

    /// <inheritdoc/>
    protected override void Fade(double factor)
    {
        base.Fade(factor);
        Stroke = Stroke is null ? null : Stroke with { Alpha = Stroke.Alpha * factor };
    }
}
