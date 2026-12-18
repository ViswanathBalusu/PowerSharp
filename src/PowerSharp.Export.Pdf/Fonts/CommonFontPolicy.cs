// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using PowerSharp.Export.Pdf.Security;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Pdf.Fonts;

/// <summary>
/// The settings of the <see cref="CommonFontPolicy"/>. They stand in for <c>PdfFontOptions.EmbedCommonFontsForAscii</c>,
/// <c>PdfFontOptions.AdditionalCommonFamilies</c> and the font part of the resolved profile (spec 27 section 3.4, section 6.1), until the options
/// and the profile resolver of S27.03 exist.
/// </summary>
internal sealed record CommonFontSettings
{
    /// <summary>Gets the default settings: every font is embedded, as <c>EmbedCommonFontsForAscii</c> is true.</summary>
    public static CommonFontSettings Default { get; } = new();

    /// <summary>Gets <c>EmbedCommonFontsForAscii</c>: <see langword="false"/> lets ASCII-only runs of common families use non-embedded simple fonts (FR-PDF-200).</summary>
    public bool EmbedCommonFontsForAscii { get; init; } = true;

    /// <summary>Gets <c>AdditionalCommonFamilies</c>: family names (compared without regard to case) that extend the base-14 families.</summary>
    public IReadOnlyList<string> AdditionalCommonFamilies { get; init; } = [];

    /// <summary>Gets a value that tells whether the resolved profile requires every font to be embedded (PDF/A, PDF/UA and WTPDF, FR-PDF-201).</summary>
    public bool RequiresEmbedding { get; init; }

    /// <summary>Gets the reporter that receives the <c>PS2702</c> of an overridden <c>EmbedCommonFontsForAscii = false</c>, or <see langword="null"/> to report nothing.</summary>
    public DiagnosticsReporter? Diagnostics { get; init; }
}

/// <summary>The reason why a glyph run cannot use a non-embedded common font (FR-PDF-200); the run is then embedded like any other.</summary>
internal enum CommonFontRejection
{
    /// <summary>The run qualifies.</summary>
    None = 0,

    /// <summary><c>EmbedCommonFontsForAscii</c> is true, or the profile requires embedding (FR-PDF-201).</summary>
    Disabled,

    /// <summary>The run has no glyph.</summary>
    Empty,

    /// <summary>The run is vertical or reads right to left, so its glyphs are not in the order of the codes.</summary>
    NotHorizontalLeftToRight,

    /// <summary>The face is not a <see cref="FontFace"/> of the font engine, so neither its <c>cmap</c> nor its <c>hmtx</c> can be read.</summary>
    UnsupportedFace,

    /// <summary>The family is a symbol font (Symbol, Wingdings, Webdings, ZapfDingbats) or the face has a symbol <c>cmap</c>, whose encoding does not follow WinAnsi.</summary>
    SymbolFont,

    /// <summary>The family is neither a base-14 family nor listed in <c>AdditionalCommonFamilies</c>.</summary>
    NotCommonFamily,

    /// <summary>The face is not a regular or bold face of normal width at the default variation coordinates, which the viewer could not reproduce by name.</summary>
    UnsupportedStyle,

    /// <summary>A character of the text is outside U+0020 to U+007E.</summary>
    NotAscii,

    /// <summary>The glyphs are not the <c>cmap</c> glyphs of the characters one for one: a ligature, a substitution, a cluster of several characters or a missing glyph.</summary>
    NotOneToOne,
}

/// <summary>
/// A non-embedded simple font of the document (spec 27 FR-PDF-200, section 6.9): a standard Type 1 font of the base-14 set, or a non-embedded
/// TrueType font with a descriptor, always with <c>/WinAnsiEncoding</c> and the <c>/Widths</c> of the codes 32 to 126 taken from the face that laid the
/// text out. <see cref="CommonFontPolicy"/> creates it at the first use of the face.
/// </summary>
/// <remarks>
/// The code of a character in the text strings of a run is its ASCII value; WinAnsi agrees with ASCII over 0x20 to 0x7E, so no mapping is needed.
/// The object number is the one that the resource dictionaries of the pages name; the dictionary is written at <c>EndDocument</c>.
/// </remarks>
internal sealed class PdfCommonFont
{
    /// <summary>The first code that <c>/Widths</c> covers, 32.</summary>
    public const int FirstChar = 32;

    /// <summary>The last code that <c>/Widths</c> covers, 126.</summary>
    public const int LastChar = 126;

    private readonly int[] _widths;

    internal PdfCommonFont(int index, int objectNumber, string baseFont, bool isStandardType1, FontFace face, int[] widths, bool bold, bool italic)
    {
        Index = index;
        ObjectNumber = objectNumber;
        BaseFont = baseFont;
        IsStandardType1 = isStandardType1;
        Face = face;
        _widths = widths;
        IsBold = bold;
        IsItalic = italic;
    }

    /// <summary>Gets the position of the font in the order of first use, from 0.</summary>
    public int Index { get; }

    /// <summary>Gets the object number of the font dictionary, allocated at the first use of the face and written at <c>EndDocument</c>.</summary>
    public int ObjectNumber { get; }

    /// <summary>Gets the <c>/BaseFont</c> name without the solidus: <c>Helvetica-Bold</c> for a base-14 font, the PostScript name of the face for another.</summary>
    public string BaseFont { get; }

    /// <summary>Gets a value that tells whether the font is one of the standard Type 1 fonts (<c>/Subtype /Type1</c>, no descriptor) and not a non-embedded <c>/TrueType</c> font.</summary>
    public bool IsStandardType1 { get; }

    /// <summary>Gets the face of the first use, which supplied the widths and the descriptor values.</summary>
    public FontFace Face { get; }

    /// <summary>Gets a value that tells whether the face is a bold one (weight 700).</summary>
    public bool IsBold { get; }

    /// <summary>Gets a value that tells whether the face is italic or oblique.</summary>
    public bool IsItalic { get; }

    /// <summary>Gets the widths of the codes <see cref="FirstChar"/> to <see cref="LastChar"/> in 1/1000 em, 95 values.</summary>
    public ReadOnlySpan<int> Widths => _widths;
}

/// <summary>
/// Decides which glyph runs use non-embedded common fonts and writes those fonts (spec 27 FR-PDF-200, FR-PDF-201, section 6.9): when
/// <c>EmbedCommonFontsForAscii</c> is false and the profile allows it, a run whose characters are all in U+0020 to U+007E, whose glyphs are the
/// <c>cmap</c> glyphs of those characters one for one and whose family is in the common set uses a simple font without a font program. Every other
/// run is embedded by the Type 0 path of <see cref="PdfFontRegistry"/>.
/// </summary>
/// <remarks>
/// <para>
/// <b>Common set.</b> Arial and Helvetica map to Helvetica, Times New Roman and Times to Times-Roman, Courier New and Courier to Courier, each in its
/// bold, italic and bold italic names (<see cref="GetStandardName"/>); family names are compared without regard to case. The families of
/// <see cref="CommonFontSettings.AdditionalCommonFamilies"/> are written as non-embedded <c>/TrueType</c> fonts with a font descriptor. Symbol fonts
/// never qualify, whichever list names them. Only the regular (weight 400) and bold (weight 700) faces of normal width at the default variation
/// coordinates qualify, because the viewer finds a font by name and style alone; any other face is embedded.
/// </para>
/// <para>
/// <b>Widths.</b> They are the <c>hmtx</c> advances of the face that laid the text out, scaled to 1000 units per em and rounded half away from zero, so
/// the positions of the text do not depend on the font that the viewer substitutes. A code whose character the face does not map takes the advance of
/// glyph 0.
/// </para>
/// <para>
/// <b>Profiles.</b> PDF/A, PDF/UA and WTPDF require every font to be embedded: with <see cref="CommonFontSettings.RequiresEmbedding"/> the policy is
/// switched off, and a request for non-embedded fonts (<c>EmbedCommonFontsForAscii = false</c>) is reported once with <c>PS2702</c> (FR-PDF-201).
/// </para>
/// <para>
/// <b>Numbering and writing.</b> Like <see cref="PdfFontRegistry"/>, a font is interned by the font program hash and the face index, numbered at its
/// first use, and written in the <see cref="PdfDeferredPhase.Fonts"/> phase at <c>EndDocument</c> in the order of first use. An instance is not thread-safe.
/// </para>
/// </remarks>
internal sealed class CommonFontPolicy
{
    private const int WidthCount = PdfCommonFont.LastChar - PdfCommonFont.FirstChar + 1;
    private const int MaxPostScriptNameLength = 63;
    private const int RegularWeight = 400;
    private const int BoldWeight = 700;
    private const string AdjustmentSetting = "EmbedCommonFontsForAscii";

    // Family names that the spec lists as symbol fonts (section 6.9) and their common variants, compared without regard to case and spaces.
    private static readonly HashSet<string> s_symbolFamilies = new(StringComparer.OrdinalIgnoreCase)
    {
        "Symbol",
        "Wingdings",
        "Wingdings2",
        "Wingdings3",
        "Webdings",
        "ZapfDingbats",
        "ITCZapfDingbats",
    };

    private readonly PdfObjectWriter _objects;
    private readonly HashSet<string> _additionalFamilies = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<FontKey, PdfCommonFont> _byKey = [];
    private readonly List<PdfCommonFont> _fonts = [];
    private bool _written;

    /// <summary>Creates the policy of a document and reports the override of the profile.</summary>
    /// <param name="settings">The settings.</param>
    /// <param name="objects">The object layer that numbers the fonts.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>, or <see cref="CommonFontSettings.AdditionalCommonFamilies"/> is or has a <see langword="null"/> entry.</exception>
    /// <exception cref="ArgumentException">An entry of <see cref="CommonFontSettings.AdditionalCommonFamilies"/> is empty or white space.</exception>
    public CommonFontPolicy(CommonFontSettings settings, PdfObjectWriter objects)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(objects);
        ArgumentNullException.ThrowIfNull(settings.AdditionalCommonFamilies, nameof(settings));
        _objects = objects;
        foreach (string family in settings.AdditionalCommonFamilies)
        {
            ArgumentNullException.ThrowIfNull(family, nameof(settings));
            string trimmed = family.Trim();
            if (trimmed.Length == 0)
            {
                throw new ArgumentException("A name in AdditionalCommonFamilies is empty.", nameof(settings));
            }

            _additionalFamilies.Add(trimmed);
        }

        // FR-PDF-201: the profiles that require embedding win over the option, and the adjustment is reported once.
        if (settings.RequiresEmbedding && !settings.EmbedCommonFontsForAscii)
        {
            PdfSecurityHandler.ReportAdjustment(settings.Diagnostics, AdjustmentSetting, "true");
        }

        UsesNonEmbeddedFonts = !settings.EmbedCommonFontsForAscii && !settings.RequiresEmbedding;
    }

    /// <summary>Gets a value that tells whether runs can use non-embedded fonts: <c>EmbedCommonFontsForAscii</c> is false and the profile does not require embedding.</summary>
    public bool UsesNonEmbeddedFonts { get; }

    /// <summary>Gets the number of non-embedded fonts used so far.</summary>
    public int FontCount => _fonts.Count;

    /// <summary>Gets the non-embedded fonts in the order of their first use.</summary>
    public IReadOnlyList<PdfCommonFont> Fonts => _fonts;

    /// <summary>Gets a value that tells whether the fonts were written, after which <see cref="TryUse"/> is refused.</summary>
    public bool IsWritten => _written;

    /// <summary>Gets the standard Type 1 name of a base-14 family in a style (section 6.9).</summary>
    /// <param name="family">The family name, compared without regard to case: Arial, Helvetica, Times New Roman, Times, Courier New or Courier.</param>
    /// <param name="bold">Whether the face is bold.</param>
    /// <param name="italic">Whether the face is italic or oblique.</param>
    /// <returns>The name, for example <c>Helvetica-BoldOblique</c>; <see langword="null"/> for any other family, symbol fonts included.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="family"/> is <see langword="null"/>.</exception>
    public static string? GetStandardName(string family, bool bold, bool italic)
    {
        ArgumentNullException.ThrowIfNull(family);
        string name = family.Trim();
        if (name.Equals("Arial", StringComparison.OrdinalIgnoreCase) || name.Equals("Helvetica", StringComparison.OrdinalIgnoreCase))
        {
            return (bold, italic) switch
            {
                (false, false) => "Helvetica",
                (true, false) => "Helvetica-Bold",
                (false, true) => "Helvetica-Oblique",
                _ => "Helvetica-BoldOblique",
            };
        }

        if (name.Equals("Times New Roman", StringComparison.OrdinalIgnoreCase) || name.Equals("Times", StringComparison.OrdinalIgnoreCase))
        {
            return (bold, italic) switch
            {
                (false, false) => "Times-Roman",
                (true, false) => "Times-Bold",
                (false, true) => "Times-Italic",
                _ => "Times-BoldItalic",
            };
        }

        if (name.Equals("Courier New", StringComparison.OrdinalIgnoreCase) || name.Equals("Courier", StringComparison.OrdinalIgnoreCase))
        {
            return (bold, italic) switch
            {
                (false, false) => "Courier",
                (true, false) => "Courier-Bold",
                (false, true) => "Courier-Oblique",
                _ => "Courier-BoldOblique",
            };
        }

        return null;
    }

    /// <summary>Tells whether a family name is one of the symbol fonts that are never written non-embedded (section 6.9).</summary>
    /// <param name="family">The family name, compared without regard to case and spaces.</param>
    /// <returns><see langword="true"/> for Symbol, Wingdings (also 2 and 3), Webdings and ZapfDingbats.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="family"/> is <see langword="null"/>.</exception>
    public static bool IsSymbolFamily(string family)
    {
        ArgumentNullException.ThrowIfNull(family);
        return s_symbolFamilies.Contains(family.Replace(" ", string.Empty, StringComparison.Ordinal));
    }

    /// <summary>Tells whether, and why not, a glyph run can use a non-embedded common font.</summary>
    /// <param name="run">The run.</param>
    /// <param name="variation">The variation coordinates of the instance that the run uses; the default for a static face.</param>
    /// <returns><see cref="CommonFontRejection.None"/> when the run qualifies, otherwise the first reason found.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="run"/> is <see langword="null"/>.</exception>
    public CommonFontRejection Evaluate(GlyphRun run, VariationCoordinates variation = default)
    {
        ArgumentNullException.ThrowIfNull(run);
        return Classify(run, variation, out _, out _, out _, out _);
    }

    /// <summary>Gets the non-embedded font of a run that qualifies, and interns it.</summary>
    /// <param name="run">The run.</param>
    /// <param name="variation">The variation coordinates of the instance that the run uses; the default for a static face.</param>
    /// <returns>The font, the same object for every run of one face; <see langword="null"/> when the run does not qualify (see <see cref="Evaluate"/>) and the caller embeds its font.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="run"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The fonts were written already.</exception>
    public PdfCommonFont? TryUse(GlyphRun run, VariationCoordinates variation = default)
    {
        ArgumentNullException.ThrowIfNull(run);
        if (_written)
        {
            throw new InvalidOperationException("The common fonts were written; no font can be used any more.");
        }

        CommonFontRejection rejection = Classify(run, variation, out FontFace? face, out string? standardName, out bool bold, out bool italic);
        if (rejection != CommonFontRejection.None || face is null)
        {
            return null;
        }

        FontKey key = new(run.Face.Identity);
        if (_byKey.TryGetValue(key, out PdfCommonFont? font))
        {
            return font;
        }

        string baseFont = standardName ?? CreateBaseFontName(face, bold, italic);
        font = new PdfCommonFont(_fonts.Count, _objects.AllocateObjectNumber(), baseFont, standardName is not null, face, ComputeWidths(face), bold, italic);
        _byKey.Add(key, font);
        _fonts.Add(font);
        return font;
    }

    /// <summary>Gets the resource name of a font in the resources of a page or Form XObject, listing the font there on its first use.</summary>
    /// <param name="resources">The resource scope of the content that shows the font.</param>
    /// <param name="font">A font of this policy.</param>
    /// <returns>The name without the solidus, for example <c>F3</c>.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public static string NameIn(PdfResourceScope resources, PdfCommonFont font)
    {
        ArgumentNullException.ThrowIfNull(resources);
        ArgumentNullException.ThrowIfNull(font);
        return resources.Use(PdfResourceKind.Font, font.ObjectNumber);
    }

    /// <summary>Queues <see cref="WriteBodies"/> in the <see cref="PdfDeferredPhase.Fonts"/> phase, which runs at <c>EndDocument</c> after the last page.</summary>
    /// <param name="queue">The queue of <c>EndDocument</c>.</param>
    /// <exception cref="ArgumentNullException"><paramref name="queue"/> is <see langword="null"/>.</exception>
    public void Schedule(DeferredObjectQueue queue)
    {
        ArgumentNullException.ThrowIfNull(queue);
        queue.Add(PdfDeferredPhase.Fonts, WriteBodies);
    }

    /// <summary>Writes the dictionary of every font, and the descriptor of each non-embedded TrueType font, in the order of first use, and closes the policy.</summary>
    /// <exception cref="InvalidOperationException">The fonts were written already, or an object is open.</exception>
    public void WriteBodies()
    {
        if (_written)
        {
            throw new InvalidOperationException("The common fonts were written already.");
        }

        _written = true;
        foreach (PdfCommonFont font in _fonts)
        {
            if (_objects.OpenObjectNumber != 0)
            {
                throw new InvalidOperationException("Object " + _objects.OpenObjectNumber.ToString(CultureInfo.InvariantCulture) + " is open; the fonts are written at the top level.");
            }

            int descriptor = font.IsStandardType1 ? 0 : _objects.AllocateObjectNumber();
            _objects.WriteObject(font.ObjectNumber, (font, descriptor), static (values, state) => WriteFontDictionary(values, state.font, state.descriptor));
            if (descriptor != 0)
            {
                _objects.WriteObject(descriptor, font, static (values, f) => WriteDescriptor(values, f));
            }
        }
    }

    private CommonFontRejection Classify(GlyphRun run, VariationCoordinates variation, out FontFace? face, out string? standardName, out bool bold, out bool italic)
    {
        face = null;
        standardName = null;
        bold = false;
        italic = false;
        if (!UsesNonEmbeddedFonts)
        {
            return CommonFontRejection.Disabled;
        }

        if (run.GlyphCount == 0)
        {
            return CommonFontRejection.Empty;
        }

        if (run.Orientation != GlyphOrientation.Horizontal || run.IsRightToLeft)
        {
            return CommonFontRejection.NotHorizontalLeftToRight;
        }

        if (run.Face is not FontFace fontFace)
        {
            return CommonFontRejection.UnsupportedFace;
        }

        FontFaceIdentity identity = run.Face.Identity;
        string family = identity.Family;
        if (IsSymbolFamily(family) || fontFace.IsSymbolFont)
        {
            return CommonFontRejection.SymbolFont;
        }

        bool isStandardFamily = GetStandardName(family, false, false) is not null;
        if (!isStandardFamily && !_additionalFamilies.Contains(family.Trim()))
        {
            return CommonFontRejection.NotCommonFamily;
        }

        if ((identity.Weight != RegularWeight && identity.Weight != BoldWeight)
            || identity.Stretch != FontFaceStretch.Normal
            || !variation.Equals(default(VariationCoordinates)))
        {
            return CommonFontRejection.UnsupportedStyle;
        }

        string text = run.SourceText;
        foreach (char c in text)
        {
            if (c is < ' ' or > '~')
            {
                return CommonFontRejection.NotAscii;
            }
        }

        if (!IsOneToOne(run, fontFace, text))
        {
            return CommonFontRejection.NotOneToOne;
        }

        face = fontFace;
        bold = identity.Weight == BoldWeight;
        italic = identity.Style != FontFaceStyle.Normal;
        standardName = GetStandardName(family, bold, italic);
        return CommonFontRejection.None;
    }

    // One glyph per character, each cluster that one character, and every glyph the cmap glyph of its character (a missing glyph is no match).
    private static bool IsOneToOne(GlyphRun run, FontFace face, string text)
    {
        if (run.GlyphCount != text.Length)
        {
            return false;
        }

        ReadOnlySpan<uint> glyphs = run.GlyphIds;
        ReadOnlySpan<GlyphCluster> clusters = run.Clusters;
        for (int i = 0; i < text.Length; i++)
        {
            if (clusters[i].Start != i || clusters[i].Length != 1)
            {
                return false;
            }

            if (!face.TryGetGlyph(text[i], out ushort glyph) || glyph != glyphs[i])
            {
                return false;
            }
        }

        return true;
    }

    // The hmtx advance of the glyph of each code, in 1/1000 em rounded half away from zero; glyph 0 stands for a character without a glyph.
    private static int[] ComputeWidths(FontFace face)
    {
        int[] widths = new int[WidthCount];
        long unitsPerEm = face.UnitsPerEm;
        for (int i = 0; i < widths.Length; i++)
        {
            if (!face.TryGetGlyph(PdfCommonFont.FirstChar + i, out ushort glyph))
            {
                glyph = 0;
            }

            widths[i] = (int)ScaleTo1000(face.GetGlyphMetrics(glyph).Advance, unitsPerEm);
        }

        return widths;
    }

    private static long ScaleTo1000(long value, long unitsPerEm)
    {
        long scaled = value * 1000;
        long half = unitsPerEm / 2;
        return scaled >= 0 ? (scaled + half) / unitsPerEm : -((-scaled + half) / unitsPerEm);
    }

    // The PostScript name of the face when it is a usable PDF name, otherwise the family without spaces with the style appended, as Windows names TrueType fonts.
    private static string CreateBaseFontName(FontFace face, bool bold, bool italic)
    {
        string? postScript = face.PostScriptName;
        if (IsUsableName(postScript))
        {
            return postScript!;
        }

        string family = face.FamilyName.Replace(" ", string.Empty, StringComparison.Ordinal);
        string suffix = (bold, italic) switch
        {
            (false, false) => string.Empty,
            (true, false) => "-Bold",
            (false, true) => "-Italic",
            _ => "-BoldItalic",
        };
        return family + suffix;
    }

    private static bool IsUsableName(string? name)
    {
        if (name is null || name.Length == 0 || name.Length > MaxPostScriptNameLength)
        {
            return false;
        }

        foreach (char c in name)
        {
            if (c is <= ' ' or > '~' || c is '[' or ']' or '(' or ')' or '{' or '}' or '<' or '>' or '/' or '%')
            {
                return false;
            }
        }

        return true;
    }

    private static void WriteFontDictionary(PdfValueWriter values, PdfCommonFont font, int descriptor)
    {
        values.BeginDictionary();
        values.WriteName("Type"u8);
        values.WriteName("Font"u8);
        values.WriteName("Subtype"u8);
        values.WriteName(font.IsStandardType1 ? "Type1"u8 : "TrueType"u8);
        values.WriteName("BaseFont"u8);
        values.WriteName(font.BaseFont);
        values.WriteName("Encoding"u8);
        values.WriteName("WinAnsiEncoding"u8);
        values.WriteName("FirstChar"u8);
        values.WriteInteger(PdfCommonFont.FirstChar);
        values.WriteName("LastChar"u8);
        values.WriteInteger(PdfCommonFont.LastChar);
        values.WriteName("Widths"u8);
        values.BeginArray();
        foreach (int width in font.Widths)
        {
            values.WriteInteger(width);
        }

        values.EndArray();
        if (descriptor != 0)
        {
            values.WriteName("FontDescriptor"u8);
            values.WriteReference(descriptor);
        }

        values.EndDictionary();
    }

    // The descriptor of a non-embedded TrueType font: the values the viewer needs to pick and fit a substitute, from the face and in 1/1000 em.
    private static void WriteDescriptor(PdfValueWriter values, PdfCommonFont font)
    {
        FontFace face = font.Face;
        FontMetrics metrics = face.Metrics;
        long unitsPerEm = face.UnitsPerEm;
        long ascent = ScaleTo1000(metrics.Ascender, unitsPerEm);
        long descent = ScaleTo1000(Math.Min(metrics.Descender, 0), unitsPerEm);
        long capHeight = metrics.CapHeight > 0 ? ScaleTo1000(metrics.CapHeight, unitsPerEm) : ascent;
        int flags = 32;
        if (metrics.IsFixedPitch)
        {
            flags |= 1;
        }

        if (font.IsItalic)
        {
            flags |= 64;
        }

        values.BeginDictionary();
        values.WriteName("Type"u8);
        values.WriteName("FontDescriptor"u8);
        values.WriteName("FontName"u8);
        values.WriteName(font.BaseFont);
        values.WriteName("Flags"u8);
        values.WriteInteger(flags);
        values.WriteName("FontBBox"u8);
        values.BeginArray();
        values.WriteInteger(0);
        values.WriteInteger(descent);
        values.WriteInteger(1000);
        values.WriteInteger(ascent);
        values.EndArray();
        values.WriteName("ItalicAngle"u8);
        values.WriteReal(metrics.ItalicAngle.Degrees);
        values.WriteName("Ascent"u8);
        values.WriteInteger(ascent);
        values.WriteName("Descent"u8);
        values.WriteInteger(descent);
        values.WriteName("CapHeight"u8);
        values.WriteInteger(capHeight);
        values.WriteName("StemV"u8);
        values.WriteInteger(font.IsBold ? 160 : 80);
        values.EndDictionary();
    }

    // The font program hash and the face index make the identity of a face, as in PdfFontRegistry.
    private readonly struct FontKey : IEquatable<FontKey>
    {
        private readonly FontFaceIdentity _identity;

        public FontKey(FontFaceIdentity identity)
        {
            _identity = identity;
        }

        public bool Equals(FontKey other)
        {
            return _identity.FaceIndex == other._identity.FaceIndex && _identity.ContentHash.SequenceEqual(other._identity.ContentHash);
        }

        public override bool Equals(object? obj)
        {
            return obj is FontKey other && Equals(other);
        }

        public override int GetHashCode()
        {
            HashCode hash = default;
            hash.AddBytes(_identity.ContentHash);
            hash.Add(_identity.FaceIndex);
            return hash.ToHashCode();
        }
    }
}
