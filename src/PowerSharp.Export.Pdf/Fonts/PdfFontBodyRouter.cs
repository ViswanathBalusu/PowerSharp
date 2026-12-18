// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Globalization;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Text;
using PowerSharp.Text.Embedding;

namespace PowerSharp.Export.Pdf.Fonts;

/// <summary>
/// The font body writer of a document that embeds both outline formats (spec 27 FR-PDF-181, FR-PDF-182, FR-PDF-211): it hands each font to the
/// embedder that the outline format of <see cref="PdfFont.Face"/> needs, <see cref="TrueTypeEmbedder"/> (<c>CIDFontType2</c>) for a face with
/// TrueType outlines and <see cref="CffEmbedder"/> (<c>CIDFontType0</c>, <c>CIDFontType0C</c> program) for a face with CFF outlines.
/// </summary>
/// <remarks>
/// <para>
/// The face of a font is the instance that <see cref="PdfFontRegistry"/> made of a variable face, so the choice follows the instance and not the
/// variable face: a face with <c>gvar</c> and TrueType outlines stays TrueType, and a face with <c>CFF2</c> outlines, which no embedder takes as it
/// is, becomes a CID-keyed CFF font (<see cref="StaticInstancer"/>) that <see cref="CffEmbedder"/> writes.
/// </para>
/// <para>An instance is not thread-safe.</para>
/// </remarks>
internal sealed class PdfFontBodyRouter : IPdfFontBodyWriter
{
    private readonly TrueTypeEmbedder _trueType;
    private readonly CffEmbedder _cff;

    /// <summary>Creates a router.</summary>
    /// <param name="trueType">The embedder of faces with TrueType outlines.</param>
    /// <param name="cff">The embedder of faces with CFF outlines.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public PdfFontBodyRouter(TrueTypeEmbedder trueType, CffEmbedder cff)
    {
        ArgumentNullException.ThrowIfNull(trueType);
        ArgumentNullException.ThrowIfNull(cff);
        _trueType = trueType;
        _cff = cff;
    }

    /// <summary>Tells whether an embedder takes a face: a face with TrueType outlines or with CFF outlines. The run writer asks before it names a font, and draws the text of other faces as outlines.</summary>
    /// <param name="face">The face of a font, from <see cref="PdfFontRegistry.Resolve"/> for a run at variation coordinates.</param>
    /// <returns><see langword="true"/> when <see cref="WriteFont"/> can embed the face; a program that cannot be read is reported with <c>PS2719</c> (once per face) and refused.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="face"/> is <see langword="null"/>.</exception>
    public bool CanEmbed(IFontFaceRef face)
    {
        ArgumentNullException.ThrowIfNull(face);
        return _trueType.TryOpen(face, out _) || CffEmbedder.CanEmbed(face);
    }

    /// <summary>Writes the objects of a font with the embedder of its outline format.</summary>
    /// <param name="font">The font, with every glyph that the document shows.</param>
    /// <param name="objects">The object layer; no object is open.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">No embedder takes the face: it has outlines of another kind (a <c>CFF2</c> face that was not instanced, a face with bitmaps only) or its program cannot be read; the run writer draws such text as outlines before it names the font (PS2719).</exception>
    public void WriteFont(PdfFont font, PdfObjectWriter objects)
    {
        ArgumentNullException.ThrowIfNull(font);
        ArgumentNullException.ThrowIfNull(objects);
        if (_trueType.TryOpen(font.Face, out _))
        {
            _trueType.WriteFont(font, objects);
        }
        else if (CffEmbedder.CanEmbed(font.Face))
        {
            _cff.WriteFont(font, objects);
        }
        else
        {
            throw new InvalidOperationException(
                "Font " + font.Index.ToString(CultureInfo.InvariantCulture) + " has no outlines that an embedder takes (TrueType or CFF); its text needs the outline fallback.");
        }
    }
}
