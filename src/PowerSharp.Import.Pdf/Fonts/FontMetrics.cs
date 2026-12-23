// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Graphics.Text;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.Fonts;

/// <summary>
/// The widths of a simple font (ISO 32000-2 section 9.2.4, T31.11.03, FR-IMP-183): <c>/Widths</c> with <c>/FirstChar</c> and <c>/LastChar</c>, and
/// <c>/MissingWidth</c> for the other codes. Without <c>/Widths</c> the widths are those of the face: the embedded program or its substitute.
/// </summary>
internal sealed class FontMetrics
{
    private const double MaxWidth = 1e6;

    private readonly double[]? _widths;
    private readonly IFontFaceRef _face;
    private readonly double _missingWidth;

    private FontMetrics(double[]? widths, IFontFaceRef face, double missingWidth)
    {
        _widths = widths;
        _face = face;
        _missingWidth = missingWidth;
    }

    /// <summary>Gets a value that tells whether the file gives the widths.</summary>
    public bool HasWidths => _widths is not null;

    /// <summary>Reads the widths of a font dictionary.</summary>
    /// <param name="store">Resolves references.</param>
    /// <param name="font">The font dictionary.</param>
    /// <param name="descriptor">The font descriptor.</param>
    /// <param name="face">The face whose advances are used when the dictionary has no widths.</param>
    /// <param name="scale">The factor from the numbers of the file to text space: a thousandth, except for Type 3 fonts.</param>
    /// <returns>The widths.</returns>
    public static FontMetrics Read(PdfObjectStore store, PdfDictionary font, FontDescriptor descriptor, IFontFaceRef face, double scale = 0.001)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(font);
        ArgumentNullException.ThrowIfNull(descriptor);
        double missingWidth = descriptor.MissingWidth * scale;
        if (store.Resolve(font.Get("Widths"u8)).AsArray() is not { Count: > 0 } array)
        {
            return new FontMetrics(null, face, missingWidth);
        }

        double[] widths = new double[256];
        Array.Fill(widths, missingWidth);
        long first = store.Resolve(font.Get("FirstChar"u8)).AsInteger() ?? 0;
        long last = store.Resolve(font.Get("LastChar"u8)).AsInteger() ?? 255;
        for (int i = 0; i < Math.Min(array.Count, 256); i++)
        {
            long code = first + i;
            if (code is >= 0 and < 256 && code <= last && store.Resolve(array[i]).AsNumber() is { } width && double.IsFinite(width))
            {
                widths[code] = Math.Clamp(width, -MaxWidth, MaxWidth) * scale;
            }
        }

        return new FontMetrics(widths, face, missingWidth);
    }

    /// <summary>Gets the width of a code.</summary>
    /// <param name="code">The code.</param>
    /// <param name="glyphId">Its glyph in the face.</param>
    /// <returns>The width in text space.</returns>
    public double GetWidth(int code, uint glyphId)
    {
        return _widths is not null ? ((uint)code < 256 ? _widths[code] : _missingWidth)
            : glyphId > 0 && glyphId < _face.GlyphCount ? _face.GetHorizontalAdvance(glyphId)
            : _missingWidth;
    }
}
