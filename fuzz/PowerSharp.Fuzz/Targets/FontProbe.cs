// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Primitives.Colors;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.Color;
using PowerSharp.Text.Shaping;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// What the font table targets do with a font once it is loaded (T12.21.03, FR-LYT-435, TR-LYT-002): every public way to read a face
/// (character mapping, metrics, outlines, raw tables, names, the font program, a subset) and the shaping of a fixed battery of texts.
/// The loader reads the tables lazily, so only this use reaches <c>glyf</c>, <c>loca</c>, <c>hmtx</c>, the vertical tables, the CFF
/// charstrings and the layout tables. Everything that the probes observe goes into a text, whose hash is the digest of the run for the
/// determinism check of FR-TST-213.
/// </summary>
internal static class FontProbe
{
    /// <summary>The label of a run in which no face could be used.</summary>
    public const string NoFace = "no-face";

    /// <summary>The most faces of a collection that a run probes.</summary>
    public const int MaxFaces = 4;

    // The most glyphs, from glyph 0, whose metrics and outlines a probe reads; the last glyph and the middle one are read too.
    private const int MaxGlyphs = 48;

    // The start of the message of the InvalidOperationException that the subsetter throws for a face whose CFF table was refused.
    private const string CffUnusable = "The CFF table of the face is unusable";

    private static readonly int[] s_codePoints = [0x20, 0x41, 0x42, 0x43, 0x61, 0x66, 0x69, 0xA0, 0xC1, 0x301, 0x628, 0xFB01, 0x1F600, 0xFFFD, 0xFFFF, 0x10FFFF];

    private static readonly int[] s_variationSelectors = [0xFE00, 0xFE0F, 0xE0100];

    private static readonly string[] s_tables =
    [
        "head", "hhea", "hmtx", "maxp", "cmap", "name", "OS/2", "post", "glyf", "loca", "CFF ", "CFF2", "GDEF", "GSUB", "GPOS", "kern",
        "vhea", "vmtx", "VORG", "BASE", "MATH", "COLR", "CPAL", "SVG ", "CBDT", "CBLC", "sbix", "fvar", "gvar", "avar", "HVAR", "STAT",
    ];

    private static readonly SubsetRequest s_subsetDefault = new(new HashSet<int> { 0x41, 0x42, 0x66, 0x69, 0x301, 0xC1, 0x628 });

    private static readonly SubsetRequest s_subsetRetained = new(new HashSet<int> { 0x41, 0x43, 0x628, 0xFB01 }, new HashSet<ushort> { 1, 13, ushort.MaxValue }, RetainGlyphIds: true, KeepHinting: true)
    {
        KeepGlyphNames = true,
        Desubroutinize = true,
    };

    // The texts that the shaping battery shapes, with the direction, the script and the language of each. The characters are those of the seed fonts.
    private static readonly (string Text, TextDirection Direction, string? Script, string? Language, bool Vertical, bool DisableLigatures, bool SmallCaps)[] s_cases =
    [
        ("AB", TextDirection.LeftToRight, null, null, false, false, false),
        ("ABC ABC", TextDirection.LeftToRight, "latn", "tr-TR", false, false, false),
        ("fi f i ffi", TextDirection.LeftToRight, null, null, false, false, false),
        ("\u00C1 A\u0301 \u0301 A\u0301\u0301", TextDirection.LeftToRight, null, null, false, false, false),
        ("\u0628\u0628\u0628 \u0628", TextDirection.RightToLeft, "arab", null, false, false, false),
        ("A\u0301B\u0301 fi", TextDirection.LeftToRight, null, null, true, false, false),
        ("fi\u0301 ABC", TextDirection.LeftToRight, null, null, false, true, false),
        ("ABC abc", TextDirection.LeftToRight, null, null, false, false, true),
        ("ABABABABABABABABABABABABABABABABAB AAAAAAAAAAAAAAAAAAAAAAAAAAAA CBACBACBA", TextDirection.LeftToRight, null, null, false, false, false),
        ("\uFB01 A\uFE0F B\uFE0F A\U000E0100 \u00A0", TextDirection.LeftToRight, null, null, false, false, false),
        ("A\u200DB\u200CC\u2060A", TextDirection.LeftToRight, null, null, false, false, false),
        ("A\U0001F600\uFFFFB\u0628", TextDirection.RightToLeft, null, null, false, false, false),
    ];

    /// <summary>Loads the faces of a font.</summary>
    /// <param name="font">The font data.</param>
    /// <param name="faults">Receives the diagnostics of the load and of the tables that the faces read later.</param>
    /// <param name="tolerance">How tolerant loading is.</param>
    /// <returns>The faces that could be used, at most <see cref="MaxFaces"/>.</returns>
    public static IReadOnlyList<FontFace> Load(ReadOnlySpan<byte> font, FontDiagnostics faults, FontTolerance tolerance = FontTolerance.Tolerant)
    {
        IReadOnlyList<FontFace> faces = FontFace.Load(font.ToArray(), new FontLoadOptions { Tolerance = tolerance, Diagnostics = faults });
        return faces.Count <= MaxFaces ? faces : [.. faces.Take(MaxFaces)];
    }

    /// <summary>Gets the result of a run from what the probes wrote.</summary>
    /// <param name="faces">The faces of the run.</param>
    /// <param name="log">What the probes observed.</param>
    /// <param name="elements">The number of elements that the run produced (the glyphs of the faces, or the glyphs that were shaped).</param>
    /// <returns>The elements, the outcome label (<see cref="TextInput.Ok"/> or <see cref="NoFace"/>) and the hash of the log.</returns>
    public static FuzzRunResult Result(IReadOnlyList<FontFace> faces, StringBuilder log, int elements)
    {
        string digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(log.ToString())));
        return new FuzzRunResult(elements, faces.Count == 0 ? NoFace : TextInput.Ok, digest);
    }
    /// <summary>Gets the number of glyphs of the faces.</summary>
    /// <param name="faces">The faces.</param>
    /// <returns>The sum of their glyph counts.</returns>
    public static int GlyphCount(IReadOnlyList<FontFace> faces)
    {
        int glyphs = 0;
        foreach (FontFace face in faces)
        {
            glyphs += face.GlyphCount;
        }

        return glyphs;
    }
    /// <summary>Gets the glyphs that a probe reads: the first glyphs, the middle one and the last one.</summary>
    /// <param name="face">The face.</param>
    /// <returns>The glyph IDs in ascending order, every one below the glyph count.</returns>
    public static ushort[] SampleGlyphs(FontFace face)
    {
        int count = Math.Min(face.GlyphCount, ushort.MaxValue + 1);
        SortedSet<ushort> glyphs = [];
        for (int glyph = 0; glyph < Math.Min(count, MaxGlyphs); glyph++)
        {
            _ = glyphs.Add((ushort)glyph);
        }

        if (count > 0)
        {
            _ = glyphs.Add((ushort)(count / 2));
            _ = glyphs.Add((ushort)(count - 1));
        }

        return [.. glyphs];
    }

    /// <summary>Reads a face through its public members and writes what it found.</summary>
    /// <param name="face">The face.</param>
    /// <param name="log">The log.</param>
    public static void Read(FontFace face, StringBuilder log)
    {
        log.Append(CultureInfo.InvariantCulture, $"[{face.OutlineFormat} {face.GlyphCount} {face.UnitsPerEm} {face.ColorFormats} {face.Weight} {face.Stretch} {face.Slope} {face.IsBold} {face.IsItalic} {face.IsSymbolFont} {face.HasMathTable} {face.EmbeddingPermissions} {face.FamilyName.Length} {face.SubfamilyName.Length} {face.FullName.Length} {face.Names.Count}]");
        FontMetrics metrics = face.Metrics;
        log.Append(CultureInfo.InvariantCulture, $"m{metrics.Ascender},{metrics.Descender},{metrics.LineGap},{metrics.XHeight},{metrics.CapHeight},{metrics.UnderlinePosition},{metrics.StrikeoutPosition},{metrics.HasVerticalMetrics},{metrics.VerticalAscender};");

        foreach (int codePoint in s_codePoints)
        {
            log.Append(CultureInfo.InvariantCulture, $"c{(face.TryGetGlyph(codePoint, out ushort glyph) ? glyph : -1)}");
            foreach (int selector in s_variationSelectors)
            {
                log.Append(CultureInfo.InvariantCulture, $"v{(face.TryGetGlyph(codePoint, selector, out ushort variant) ? variant : -1)}");
            }
        }

        foreach (string name in new[] { ".notdef", "A", "space", "f_i", "uni0628", string.Empty })
        {
            log.Append(CultureInfo.InvariantCulture, $"n{(face.TryGetGlyphByName(name, out ushort named) ? named : -1)}");
        }

        foreach (int cid in new[] { -1, 0, 1, 13, ushort.MaxValue, int.MaxValue })
        {
            log.Append(CultureInfo.InvariantCulture, $"i{(face.TryGetGlyphByCid(cid, out ushort byCid) ? byCid : -1)}");
        }

        foreach (byte code in new byte[] { 0, 32, 65, 102, 200, 255 })
        {
            log.Append(CultureInfo.InvariantCulture, $"k{(face.TryGetGlyphByCode(code, out ushort byCode) ? byCode : -1)}");
        }

        foreach (ushort glyph in SampleGlyphs(face))
        {
            ReadGlyph(face, glyph, log);
        }

        foreach (string tag in s_tables)
        {
            log.Append(CultureInfo.InvariantCulture, $"t{face.GetTable(OpenTypeTag.Create(tag)).Length}");
        }

        log.Append(CultureInfo.InvariantCulture, $"p{face.GetFontProgram().Length}");
    }

    /// <summary>Makes subsets of a face and writes what they hold, for a face with TrueType or CFF outlines.</summary>
    /// <param name="face">The face.</param>
    /// <param name="log">The log.</param>
    public static void Subset(FontFace face, StringBuilder log)
    {
        if (face.OutlineFormat is not (FontOutlineFormat.TrueType or FontOutlineFormat.Cff))
        {
            return;
        }

        foreach (SubsetRequest request in new[] { s_subsetDefault, s_subsetRetained })
        {
            FontSubset subset;
            try
            {
                subset = FontSubsetter.Subset(face, request);
            }
            catch (InvalidOperationException e) when (face.OutlineFormat == FontOutlineFormat.Cff && e.Message.StartsWith(CffUnusable, StringComparison.Ordinal))
            {
                // The documented answer for a face whose CFF table was refused when it was read (PS1201 says why): an outcome, not a finding.
                log.Append("s-cff-unusable;");
                continue;
            }

            log.Append(CultureInfo.InvariantCulture, $"s{subset.GlyphCount},{subset.KeptGlyphs.Count},{subset.CharacterMap.Count},{subset.FontProgram.Length},{Convert.ToHexString(SHA256.HashData(subset.FontProgram.Span))};");
        }
    }

    /// <summary>
    /// Shapes the texts of the battery with a face and writes the glyphs. The shaper promises that every glyph ID is a glyph of the face and
    /// that clusters lie inside the item and run in the direction of the text (chapter 12 section 3.4); a result that breaks it is a finding.
    /// </summary>
    /// <param name="face">The face.</param>
    /// <param name="log">The log.</param>
    /// <returns>The number of glyphs that were shaped.</returns>
    /// <exception cref="InvalidOperationException">The shaper returned a glyph that the face does not have or clusters out of order.</exception>
    public static int Shape(FontFace face, StringBuilder log)
    {
        int shaped = 0;
        foreach ((string text, TextDirection direction, string? script, string? language, bool vertical, bool disableLigatures, bool smallCaps) in s_cases)
        {
            var request = new ShapingRequest(
                face,
                12f,
                direction,
                script is null ? ScriptTag.Unspecified : ScriptTag.Parse(script),
                language is null ? LanguageSystemTag.Default : LanguageSystemTag.FromLanguage(language),
                vertical,
                new FeatureSettings { DisableLigatures = disableLigatures, SmallCaps = smallCaps });

            // Once as one item, and once as the middle of a longer context, as a paragraph is shaped item by item.
            ShapedText whole = TextShaper.Shared.Shape(text, 0, text.Length, request);
            Check(face, whole, text.Length, 0);
            Write(whole, log);
            shaped += whole.GlyphCount;

            string context = "AB " + text + " ba";
            ShapedText inner = TextShaper.Shared.Shape(context, 3, text.Length, request);
            Check(face, inner, text.Length, 3);
            Write(inner, log);
            shaped += inner.GlyphCount;
        }

        return shaped;
    }

    private static void ReadGlyph(FontFace face, ushort glyph, StringBuilder log)
    {
        GlyphMetrics horizontal = face.GetGlyphMetrics(glyph);
        GlyphMetrics vertical = face.GetGlyphMetrics(glyph, vertical: true);
        GlyphOutline outline = face.GetOutline(glyph);
        log.Append(CultureInfo.InvariantCulture, $"g{glyph}:{horizontal.Advance},{horizontal.SideBearing},{vertical.Advance},{vertical.SideBearing},{vertical.OriginY},{outline.Path.VerbCount},{outline.Path.PointCount},{outline.Path.SubpathCount}");
        if (!outline.IsEmpty)
        {
            log.Append(CultureInfo.InvariantCulture, $",{outline.Bounds.Left:R},{outline.Bounds.Top:R},{outline.Bounds.Right:R},{outline.Bounds.Bottom:R}");
        }

        if (face.ColorFormats != ColorGlyphFormats.None)
        {
            // The commands of COLR, the strikes of sbix and CBDT, and the documents of SVG.
            ColorGlyph? color = face.GetColorGlyph(glyph, new ColorF(0, 0, 0, 1));
            ColorGlyphBitmap? bitmap = face.GetBitmapGlyph(glyph, 100);
            log.Append(CultureInfo.InvariantCulture, $",c{color?.Content.Commands.Length},{bitmap?.PixelsPerEm},{bitmap?.Data.Length},{face.GetSvgGlyphDocument(glyph)?.Length}");
        }

        log.Append(';');
    }

    private static void Write(ShapedText shaped, StringBuilder log)
    {
        log.Append(CultureInfo.InvariantCulture, $"h{shaped.GlyphCount}:");
        for (int i = 0; i < shaped.GlyphCount; i++)
        {
            GlyphPosition position = shaped.Positions[i];
            log.Append(CultureInfo.InvariantCulture, $"{shaped.GlyphIds[i]}/{shaped.Clusters[i]}/{(int)shaped.Flags[i]}/{position.XAdvance},{position.YAdvance},{position.XOffset},{position.YOffset} ");
        }

        log.Append(';');
    }

    private static void Check(FontFace face, ShapedText shaped, int length, int start)
    {
        int previous = shaped.Direction == TextDirection.LeftToRight ? start : start + length;
        for (int i = 0; i < shaped.GlyphCount; i++)
        {
            if (shaped.GlyphIds[i] >= face.GlyphCount)
            {
                throw new InvalidOperationException($"The shaper returned glyph {shaped.GlyphIds[i]} of a face with {face.GlyphCount} glyphs.");
            }

            int cluster = shaped.Clusters[i];
            bool inside = cluster >= start && cluster <= start + length;
            bool ordered = shaped.Direction == TextDirection.LeftToRight ? cluster >= previous : cluster <= previous;
            if (!inside || !ordered)
            {
                throw new InvalidOperationException($"The shaper returned cluster {cluster} for glyph {i} of an item at {start} with {length} characters.");
            }

            previous = cluster;
        }
    }
}

/// <summary>
/// Passes the diagnostics that loading and using a font report (PS1201 a font or face was refused, PS1202 a fault was repaired, PS1220
/// shaping met a limit) to the reporter of the operation, so that the engine's behaviour signature has their codes and an input that damages
/// a table in a way that no other input did counts as new behaviour.
/// </summary>
internal sealed class FontDiagnostics(DiagnosticsReporter reporter) : IDiagnosticsSink
{
    /// <inheritdoc />
    public DiagnosticAction Report(Diagnostic diagnostic)
    {
        reporter.Report(diagnostic);
        return DiagnosticAction.Continue;
    }
}
