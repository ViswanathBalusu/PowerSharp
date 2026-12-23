// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using PowerSharp.Import.Pdf.Syntax;

namespace PowerSharp.Import.Pdf.Fonts;

/// <summary>The font flags of ISO 32000-2 Table 121 (Table 123 of ISO 32000-1).</summary>
[Flags]
internal enum PdfFontFlags
{
    /// <summary>No flag.</summary>
    None = 0,

    /// <summary>All glyphs have the same width.</summary>
    FixedPitch = 1,

    /// <summary>The glyphs have serifs.</summary>
    Serif = 1 << 1,

    /// <summary>The font has glyphs outside the standard Latin character set.</summary>
    Symbolic = 1 << 2,

    /// <summary>The glyphs look like cursive handwriting.</summary>
    Script = 1 << 3,

    /// <summary>The font uses the standard Latin character set or a subset of it.</summary>
    Nonsymbolic = 1 << 5,

    /// <summary>The glyphs are slanted.</summary>
    Italic = 1 << 6,

    /// <summary>The font has no lower-case letters.</summary>
    AllCap = 1 << 16,

    /// <summary>The lower-case letters are small capitals.</summary>
    SmallCap = 1 << 17,

    /// <summary>Bold glyphs are drawn bold at small sizes too.</summary>
    ForceBold = 1 << 18,
}

/// <summary>The font descriptor of a PDF font (ISO 32000-2 section 9.8, T31.11.01, FR-IMP-200), with the style that it and the font name give.</summary>
internal sealed class FontDescriptor
{
    private const double MaxMetric = 1e6;
    private const int BoldWeight = 600;

    private FontDescriptor(FontNames names, PdfDictionary? dictionary)
    {
        Names = names;
        Dictionary = dictionary;
    }

    /// <summary>Gets the parts of the font name.</summary>
    public FontNames Names { get; }

    /// <summary>Gets the dictionary, or <see langword="null"/> for a font without a descriptor.</summary>
    public PdfDictionary? Dictionary { get; }

    /// <summary>Gets <c>/Flags</c>.</summary>
    public PdfFontFlags Flags { get; private init; }

    /// <summary>Gets <c>/FontWeight</c>, or 0 when it is absent.</summary>
    public int FontWeight { get; private init; }

    /// <summary>Gets <c>/ItalicAngle</c> in degrees.</summary>
    public double ItalicAngle { get; private init; }

    /// <summary>Gets <c>/Ascent</c> in thousandths of an em, or 0.</summary>
    public double Ascent { get; private init; }

    /// <summary>Gets <c>/Descent</c> in thousandths of an em, never above 0 (some producers leave out the sign).</summary>
    public double Descent { get; private init; }

    /// <summary>Gets <c>/MissingWidth</c> in thousandths of an em.</summary>
    public double MissingWidth { get; private init; }

    /// <summary>Gets <c>/FontFamily</c>, or <see langword="null"/>.</summary>
    public string? FontFamily { get; private init; }

    /// <summary>Gets a value that tells whether the font is symbolic: the flag is set, and the opposite flag is not.</summary>
    public bool IsSymbolic => (Flags & (PdfFontFlags.Symbolic | PdfFontFlags.Nonsymbolic)) == PdfFontFlags.Symbolic;

    /// <summary>Gets a value that tells whether the <c>Nonsymbolic</c> flag is set.</summary>
    public bool IsNonsymbolic => (Flags & PdfFontFlags.Nonsymbolic) != 0;

    /// <summary>Gets the weight: <c>/FontWeight</c>, or that of the name, or 700 with <c>ForceBold</c>, or 400.</summary>
    public int Weight => FontWeight > 0 ? FontWeight : Names.Weight > 0 ? Names.Weight : (Flags & PdfFontFlags.ForceBold) != 0 ? 700 : 400;

    /// <summary>Gets a value that tells whether text in the font is bold (FR-IMP-200).</summary>
    public bool IsBold => FontWeight >= BoldWeight || Names.IsBold || (Flags & PdfFontFlags.ForceBold) != 0;

    /// <summary>Gets a value that tells whether text in the font is italic (FR-IMP-200).</summary>
    public bool IsItalic => (Flags & PdfFontFlags.Italic) != 0 || ItalicAngle != 0 || Names.IsItalic;

    /// <summary>Gets a value that tells whether the font has capitals in the place of lower-case letters.</summary>
    public bool IsAllCaps => (Flags & PdfFontFlags.AllCap) != 0;

    /// <summary>Gets a value that tells whether the font has small capitals in the place of lower-case letters.</summary>
    public bool IsSmallCaps => (Flags & PdfFontFlags.SmallCap) != 0;

    /// <summary>Reads a descriptor.</summary>
    /// <param name="store">Resolves references.</param>
    /// <param name="descriptor">The value of <c>/FontDescriptor</c>; anything but a dictionary counts as absent.</param>
    /// <param name="baseFont">The value of <c>/BaseFont</c>, or <see langword="null"/>; the name of the descriptor takes its place.</param>
    /// <returns>The descriptor.</returns>
    public static FontDescriptor Read(PdfObjectStore store, PdfObject? descriptor, string? baseFont)
    {
        ArgumentNullException.ThrowIfNull(store);
        PdfDictionary? dictionary = store.Resolve(descriptor).AsDictionary();
        if (dictionary is null)
        {
            return new FontDescriptor(FontNames.Parse(baseFont), null);
        }

        string? name = string.IsNullOrEmpty(baseFont) ? store.Resolve(dictionary.Get("FontName"u8)).AsName()?.Text : baseFont;
        string? family = store.Resolve(dictionary.Get("FontFamily"u8)).AsString() is { } text ? PdfTextString.Decode(text).Text : null;
        double weight = Metric(store, dictionary, "FontWeight"u8);
        return new FontDescriptor(FontNames.Parse(name), dictionary)
        {
            Flags = (PdfFontFlags)(int)Metric(store, dictionary, "Flags"u8),
            FontWeight = weight is >= 1 and <= 1000 ? (int)weight : 0,
            ItalicAngle = Metric(store, dictionary, "ItalicAngle"u8),
            Ascent = Metric(store, dictionary, "Ascent"u8),
            Descent = -Math.Abs(Metric(store, dictionary, "Descent"u8)),
            MissingWidth = Metric(store, dictionary, "MissingWidth"u8),
            FontFamily = string.IsNullOrWhiteSpace(family) ? null : family.Trim(),
        };
    }

    private static double Metric(PdfObjectStore store, PdfDictionary dictionary, ReadOnlySpan<byte> key)
    {
        double value = store.Resolve(dictionary.Get(key)).AsNumber() ?? 0;
        return double.IsFinite(value) ? Math.Clamp(value, -MaxMetric, MaxMetric) : 0;
    }
}
