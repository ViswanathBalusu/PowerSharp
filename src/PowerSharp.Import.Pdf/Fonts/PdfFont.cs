// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Formats;
using PowerSharp.Graphics.Text;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Fonts.Cid;

namespace PowerSharp.Import.Pdf.Fonts;

/// <summary>What a character code of a font shows.</summary>
/// <param name="GlyphId">The glyph of <see cref="PdfFont.Face"/>; 0 when the font has none for the code.</param>
/// <param name="Width">The horizontal displacement in text space: 1 is one em.</param>
/// <param name="Text">The Unicode text; U+FFFD when nothing tells it.</param>
/// <param name="HasText">Whether <paramref name="Text"/> is known.</param>
/// <param name="VerticalAdvance">The vertical displacement in text space, negative as a rule; 0 for horizontal writing.</param>
/// <param name="VerticalOriginX">The x coordinate, in text space, of the origin for vertical writing relative to that for horizontal writing.</param>
/// <param name="VerticalOriginY">The y coordinate of that origin.</param>
internal readonly record struct PdfGlyph(
    uint GlyphId,
    double Width,
    string Text,
    bool HasText,
    double VerticalAdvance = 0,
    double VerticalOriginX = 0,
    double VerticalOriginY = 0);

/// <summary>
/// A font of a PDF file as the content interpreter and the text conversion use it (T31.11.01): it splits strings into character codes, and gives the glyph, the
/// width and the text of each. Fonts come from <see cref="PdfFontFactory"/>.
/// </summary>
/// <remarks>Not thread-safe, like the object store it reads from.</remarks>
internal abstract class PdfFont
{
    /// <summary>The text of codes that nothing maps to Unicode.</summary>
    public const string UnknownText = "\uFFFD";

    private readonly LimitGuard _guard;

    /// <summary>Initializes a new instance of the <see cref="PdfFont"/> class.</summary>
    /// <param name="descriptor">The font descriptor.</param>
    /// <param name="face">The face that has the glyphs.</param>
    /// <param name="substitute">The font that stands in for a program that is not embedded, or <see langword="null"/>.</param>
    /// <param name="guard">Receives PS3109.</param>
    protected PdfFont(FontDescriptor descriptor, IFontFaceRef face, SubstituteFont? substitute, LimitGuard guard)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        ArgumentNullException.ThrowIfNull(face);
        ArgumentNullException.ThrowIfNull(guard);
        Descriptor = descriptor;
        Face = face;
        Substitute = substitute;
        _guard = guard;
    }

    /// <summary>Gets the parts of the font name.</summary>
    public FontNames Names => Descriptor.Names;

    /// <summary>Gets the font descriptor, with the weight, the slant and the flags of the font.</summary>
    public FontDescriptor Descriptor { get; }

    /// <summary>Gets the face that the display list refers to: the embedded program, a substitute, or a face without outlines.</summary>
    public IFontFaceRef Face { get; }

    /// <summary>Gets the substitute whose face <see cref="Face"/> is, or <see langword="null"/> when the program of the file is used.</summary>
    public SubstituteFont? Substitute { get; }

    /// <summary>Gets a value that tells whether the font writes vertically.</summary>
    public virtual bool IsVertical => false;

    /// <summary>Gets the height above the baseline in text space: that of the descriptor, or else of the face.</summary>
    public double Ascent => Descriptor.Ascent > 0 ? Descriptor.Ascent / 1000 : Face.Metrics.Ascender;

    /// <summary>Gets the depth below the baseline in text space, negative: that of the descriptor, or else of the face.</summary>
    public double Descent => Descriptor.Descent < 0 ? Descriptor.Descent / 1000 : Face.Metrics.Descender;

    /// <summary>Takes the next character code from a string.</summary>
    /// <param name="bytes">The rest of the string, not empty.</param>
    /// <returns>The code, at least one byte long.</returns>
    public virtual PdfCode ReadCode(ReadOnlySpan<byte> bytes)
    {
        ArgumentOutOfRangeException.ThrowIfZero(bytes.Length, nameof(bytes));
        return new PdfCode(bytes[0], 1);
    }

    /// <summary>
    /// Gets what a code shows. Call it once for every glyph that is shown: a code without text is counted there, as PS3109 of the current page (FR-IMP-198).
    /// </summary>
    /// <param name="code">The code.</param>
    /// <returns>The glyph.</returns>
    public PdfGlyph GetGlyph(in PdfCode code)
    {
        PdfGlyph glyph = Map(code);
        if (!glyph.HasText)
        {
            _guard.Aggregator?.Report(DiagnosticDescriptors.PdfUnmappedGlyphs);
        }

        return glyph;
    }

    /// <summary>Maps a code.</summary>
    /// <param name="code">The code.</param>
    /// <returns>The glyph.</returns>
    protected abstract PdfGlyph Map(in PdfCode code);
}
