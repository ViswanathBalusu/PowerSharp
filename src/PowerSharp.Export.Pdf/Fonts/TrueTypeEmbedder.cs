// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO.Compression;
using System.Text;
using PowerSharp.Export.Pdf.Diagnostics;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Pdf.Fonts;

/// <summary>
/// Embeds fonts with TrueType outlines as <c>CIDFontType2</c> (spec 27 FR-PDF-181, FR-PDF-183, FR-PDF-184, FR-PDF-208, FR-PDF-211): the Type 0
/// font with <c>/Encoding /Identity-H</c>, its descendant font with <c>/CIDToGIDMap /Identity</c> and <c>/CIDSystemInfo</c> Adobe-Identity-0,
/// the font descriptor and the program in <c>/FontFile2</c>. CIDs are glyph IDs.
/// </summary>
/// <remarks>
/// <para>
/// <b>The program.</b> A <see cref="PdfFontEmbedding.Subset"/> font gets the subset that <see cref="FontSubsetter"/> makes of the glyphs the
/// document shows, with glyph IDs kept (the glyphs that are not shown are empty placeholders), glyph 0 and the components of composite glyphs,
/// without layout tables or hinting, under the name <c>ABCDEF+PostScriptName</c>. A <see cref="PdfFontEmbedding.Full"/> font gets the whole
/// program without a tag. A face of a collection is embedded as the standalone font of that face. A variable face at coordinates other than the
/// default is normally already the static instance of chapter 12 when it reaches this embedder (<see cref="PdfFontRegistry"/>, T27.09.08); only when
/// the instancer failed does the embedder make the instance itself (<see cref="TrueTypeInstanceBuilder"/>). At the default coordinates the
/// subsetter's output is the static default instance.
/// </para>
/// <para>
/// <b>Failures.</b> When a subset (or an instance) cannot be made, the font is embedded in full and <c>PS2718</c> is reported. A font program
/// that cannot be read at all is found by <see cref="TryOpen"/>, which the caller asks before it chooses text operators for a face: it reports
/// <c>PS2719</c> and the caller draws the text as outlines. The pages are already written when the bodies are, so <see cref="WriteFont"/> cannot
/// fall back to outlines any more and fails for a font that <see cref="TryOpen"/> refused.
/// </para>
/// <para>
/// An instance is used by one document and is not thread-safe.
/// </para>
/// </remarks>
internal sealed class TrueTypeEmbedder : IPdfFontBodyWriter
{
    // PostScript names of fonts are at most 63 characters; the tag and the plus sign come before the name.
    private const int MaxPostScriptNameLength = 63;

    private static readonly byte[] s_registry = "Adobe"u8.ToArray();
    private static readonly byte[] s_ordering = "Identity"u8.ToArray();

    private readonly DiagnosticsReporter? _diagnostics;
    private readonly PdfStreamFilter _filter;
    private readonly CompressionLevel _level;
    private readonly Func<FontFace, SubsetRequest, FontSubset> _subsetter;
    private readonly Dictionary<string, FontFace?> _faces = [];
    private readonly HashSet<string> _reported = [];

    /// <summary>Creates an embedder.</summary>
    /// <param name="diagnostics">Receives <c>PS2718</c> and <c>PS2719</c>; <see langword="null"/> to report nothing.</param>
    /// <param name="programFilter">What is done to the font program stream; Flate by default, as for page content.</param>
    /// <param name="compressionLevel">The compression level of <see cref="PdfStreamFilter.Flate"/>.</param>
    /// <param name="subsetter">Makes the subsets; <see langword="null"/> for <see cref="FontSubsetter.Subset"/>. A seam for tests of the failure path.</param>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="programFilter"/> or <paramref name="compressionLevel"/> is not a defined value.</exception>
    public TrueTypeEmbedder(
        DiagnosticsReporter? diagnostics = null,
        PdfStreamFilter programFilter = PdfStreamFilter.Flate,
        CompressionLevel compressionLevel = CompressionLevel.Optimal,
        Func<FontFace, SubsetRequest, FontSubset>? subsetter = null)
    {
        if (!Enum.IsDefined(programFilter))
        {
            throw new ArgumentOutOfRangeException(nameof(programFilter), programFilter, "The stream filter is not defined.");
        }

        if (!Enum.IsDefined(compressionLevel))
        {
            throw new ArgumentOutOfRangeException(nameof(compressionLevel), compressionLevel, "The compression level is not defined.");
        }

        _diagnostics = diagnostics;
        _filter = programFilter;
        _level = compressionLevel;
        _subsetter = subsetter ?? FontSubsetter.Subset;
    }

    /// <summary>
    /// Gets or sets the source of the <c>ToUnicode</c> CMap of a font (S27.11): it returns the bytes of the CMap, or an empty memory for a font
    /// that has none. <see langword="null"/> writes no <c>ToUnicode</c> entry.
    /// </summary>
    public Func<PdfFont, ReadOnlyMemory<byte>>? ToUnicodeSource { get; set; }

    /// <summary>
    /// Gets or sets the PDF/A part of the profile, 1 to 4, or 0 for none (the default). Under PDF/A-1 the descriptor of a subset carries a
    /// <c>/CIDSet</c> of exactly the glyphs of the program (FR-PDF-209, <see cref="CidSetWriter"/>); no other profile and no full font has one.
    /// </summary>
    public int PdfAPart { get; set; }

    /// <summary>
    /// Reads the font program of a face and tells whether this embedder handles it: the program must read as a face with TrueType outlines.
    /// </summary>
    /// <param name="face">The face of a glyph run.</param>
    /// <param name="opened">The face as the font engine reads the program; <see langword="null"/> when this method returns <see langword="false"/>.</param>
    /// <returns>
    /// <see langword="true"/> when the face has TrueType outlines. <see langword="false"/> for a face with other outlines (the caller tries another
    /// embedder, nothing is reported) and for a program that cannot be read, which is reported once per face with <c>PS2719</c> and which the
    /// caller draws as outlines (FR-PDF-208).
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="face"/> is <see langword="null"/>.</exception>
    public bool TryOpen(IFontFaceRef face, [NotNullWhen(true)] out FontFace? opened)
    {
        ArgumentNullException.ThrowIfNull(face);
        FontFace? loaded = Read(face);
        opened = loaded is { OutlineFormat: FontOutlineFormat.TrueType } ? loaded : null;
        return opened is not null;
    }

    /// <summary>Writes the objects of a font: the Type 0 font under <see cref="PdfFont.ObjectNumber"/>, the CIDFont, the descriptor, the program and the optional <c>ToUnicode</c> map.</summary>
    /// <param name="font">The font, with every glyph that the document shows.</param>
    /// <param name="objects">The object layer; no object is open.</param>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The face of the font is not a readable face with TrueType outlines (<see cref="TryOpen"/> says so before the font is used).</exception>
    public void WriteFont(PdfFont font, PdfObjectWriter objects)
    {
        ArgumentNullException.ThrowIfNull(font);
        ArgumentNullException.ThrowIfNull(objects);
        if (!TryOpen(font.Face, out FontFace? face))
        {
            throw new InvalidOperationException(
                "Font " + font.Index.ToString(CultureInfo.InvariantCulture) + " has no readable TrueType program; TrueTypeEmbedder.TryOpen must accept a face before it is used.");
        }

        ushort[] used = font.GetUsedGlyphs();
        EmbeddedProgram program = BuildProgram(font, face, used);
        string baseFont = SubsetTag.BaseFontName(BaseName(face), program.IsSubset, font.Identity, font.Variation, used);

        int cidFont = objects.AllocateObjectNumber();
        int descriptor = objects.AllocateObjectNumber();
        int fontFile = objects.AllocateObjectNumber();
        ReadOnlyMemory<byte> toUnicode = ToUnicodeSource?.Invoke(font) ?? default;
        int toUnicodeObject = toUnicode.IsEmpty ? 0 : objects.AllocateObjectNumber();
        int cidSetObject = CidSetWriter.IsRequired(PdfAPart, program.IsSubset) ? objects.AllocateObjectNumber() : 0;

        WriteType0(objects, font.ObjectNumber, baseFont, cidFont, toUnicodeObject);
        WriteCidFont(objects, cidFont, baseFont, descriptor, face, font, used);
        WriteDescriptor(objects, descriptor, baseFont, fontFile, cidSetObject, face, font);

        using PdfStreamWriter streams = new(objects, _level);
        streams.Write(fontFile, program.Bytes.Span, _filter, program.Bytes.Length, static (values, length) =>
        {
            values.WriteName("Length1"u8);
            values.WriteInteger(length);
        });
        if (toUnicodeObject != 0)
        {
            streams.Write(toUnicodeObject, toUnicode.Span, _filter);
        }

        if (cidSetObject != 0)
        {
            CidSetWriter.WriteStream(objects, cidSetObject, program.KeptGlyphs, _filter, _level);
        }
    }

    // The face as the font engine reads it, once per program and face index; null (with PS2719) when it does not read.
    private FontFace? Read(IFontFaceRef face)
    {
        FontFaceIdentity identity = face.Identity;
        string key = Convert.ToHexString(identity.ContentHash) + "#" + identity.FaceIndex.ToString(CultureInfo.InvariantCulture);
        if (_faces.TryGetValue(key, out FontFace? known))
        {
            return known;
        }

        FontFace? loaded = face as FontFace ?? Load(face);

        // A glyph ID that the registry accepted must exist in the program, or the subset and the widths would read beyond it.
        if (loaded is not null && loaded.GlyphCount < face.GlyphCount)
        {
            loaded = null;
        }

        _faces.Add(key, loaded);
        if (loaded is null)
        {
            ReportOnce(DiagnosticDescriptors.FontProgramUnreadable, "PS2719|" + key);
        }

        return loaded;
    }

    private static FontFace? Load(IFontFaceRef face)
    {
        try
        {
            IReadOnlyList<FontFace> faces = FontFace.Load(face.Program.Bytes, new FontLoadOptions { FaceIndex = face.Identity.FaceIndex });
            return faces.Count == 1 ? faces[0] : null;
        }
        catch (Exception e) when (e is CorruptDocumentException or InvalidOperationException or ArgumentException or NotSupportedException)
        {
            return null;
        }
    }

    private void ReportOnce(DiagnosticDescriptor descriptor, string key)
    {
        DiagnosticsReporter? reporter = _diagnostics;
        if (reporter is null || !_reported.Add(key))
        {
            return;
        }

        if (reporter.IsEnabled(descriptor))
        {
            reporter.Report(descriptor, deduplicationKey: key);
        }

        reporter.ThrowIfAborted();
    }

    // The program of the font: a subset or an instance of the used glyphs, or the whole face (FR-PDF-184, FR-PDF-185, FR-PDF-211).
    private EmbeddedProgram BuildProgram(PdfFont font, FontFace face, ushort[] used)
    {
        bool instance = !font.Variation.IsDefault && face.Axes.Count > 0;
        try
        {
            if (font.Embedding == PdfFontEmbedding.Full)
            {
                return new EmbeddedProgram(instance ? TrueTypeInstanceBuilder.Build(face, font.Variation, AllGlyphs(face)) : face.GetFontProgram(), IsSubset: false);
            }

            if (instance)
            {
                // The instance flattens composites, so the glyphs that it holds are the shown ones and glyph 0.
                return new EmbeddedProgram(TrueTypeInstanceBuilder.Build(face, font.Variation, used), IsSubset: true, [.. new SortedSet<ushort>(used) { 0 }]);
            }

            // The glyph IDs are the content: no code points, and no closure over the layout tables, because the glyphs are already the result of shaping.
            SubsetRequest request = new(new HashSet<int>(), new HashSet<ushort>(used), LayoutClosure: false, RetainGlyphIds: true, KeepHinting: false, KeepLayoutTables: false, Names: SubsetNameTable.Minimal);
            FontSubset subset = _subsetter(face, request);
            return new EmbeddedProgram(subset.FontProgram, IsSubset: true, [.. subset.KeptGlyphs]);
        }
        catch (Exception e) when (IsSubsettingFailure(e) && (font.Embedding == PdfFontEmbedding.Subset || instance))
        {
            ReportOnce(DiagnosticDescriptors.SubsettingFailed, "PS2718|" + Convert.ToHexString(font.Identity.ContentHash) + "#" + font.Identity.FaceIndex.ToString(CultureInfo.InvariantCulture) + "|" + font.Embedding);
            return new EmbeddedProgram(face.GetFontProgram(), IsSubset: false);
        }
    }

    private static bool IsSubsettingFailure(Exception e)
    {
        return e is NotSupportedException or InvalidOperationException or ArgumentException or CorruptDocumentException or OverflowException or IndexOutOfRangeException;
    }

    private static ushort[] AllGlyphs(FontFace face)
    {
        ushort[] all = new ushort[face.GlyphCount];
        for (int glyph = 0; glyph < all.Length; glyph++)
        {
            all[glyph] = (ushort)glyph;
        }

        return all;
    }

    // The PostScript name of the face without characters that a name must not contain; the family and style when the face has none.
    private static string BaseName(FontFace face)
    {
        string source = face.PostScriptName ?? (face.SubfamilyName is "Regular" ? face.FamilyName : face.FamilyName + "-" + face.SubfamilyName);
        StringBuilder name = new(source.Length);
        foreach (char c in source)
        {
            if (c is > ' ' and < (char)0x7F && "[](){}<>/%".IndexOf(c, StringComparison.Ordinal) < 0)
            {
                _ = name.Append(c);
            }

            if (name.Length == MaxPostScriptNameLength)
            {
                break;
            }
        }

        return name.Length == 0 ? "Font" : name.ToString();
    }

    private static void WriteType0(PdfObjectWriter objects, int objectNumber, string baseFont, int cidFont, int toUnicode)
    {
        PdfValueWriter values = objects.BeginObject(objectNumber);
        values.BeginDictionary();
        values.WriteName("Type"u8);
        values.WriteName("Font"u8);
        values.WriteName("Subtype"u8);
        values.WriteName("Type0"u8);
        values.WriteName("BaseFont"u8);
        values.WriteName(baseFont);
        values.WriteName("Encoding"u8);
        values.WriteName("Identity-H"u8);
        values.WriteName("DescendantFonts"u8);
        values.BeginArray();
        values.WriteReference(cidFont);
        values.EndArray();
        if (toUnicode != 0)
        {
            values.WriteName("ToUnicode"u8);
            values.WriteReference(toUnicode);
        }

        values.EndDictionary();
        objects.EndObject();
    }

    private static void WriteCidFont(PdfObjectWriter objects, int objectNumber, string baseFont, int descriptor, FontFace face, PdfFont font, ushort[] used)
    {
        WidthArray widths = WidthArrayBuilder.Build(used, WidthArrayBuilder.MeasureAdvances(face, used, font.Variation));

        PdfValueWriter values = objects.BeginObject(objectNumber);
        values.BeginDictionary();
        values.WriteName("Type"u8);
        values.WriteName("Font"u8);
        values.WriteName("Subtype"u8);
        values.WriteName("CIDFontType2"u8);
        values.WriteName("BaseFont"u8);
        values.WriteName(baseFont);
        values.WriteName("CIDSystemInfo"u8);
        values.BeginDictionary();
        values.WriteName("Registry"u8);
        values.WriteLiteralString(s_registry);
        values.WriteName("Ordering"u8);
        values.WriteLiteralString(s_ordering);
        values.WriteName("Supplement"u8);
        values.WriteInteger(0);
        values.EndDictionary();
        values.WriteName("FontDescriptor"u8);
        values.WriteReference(descriptor);
        values.WriteName("CIDToGIDMap"u8);
        values.WriteName("Identity"u8);
        WidthArrayBuilder.Write(values, widths);
        values.EndDictionary();
        objects.EndObject();
    }

    private static void WriteDescriptor(PdfObjectWriter objects, int objectNumber, string baseFont, int fontFile, int cidSet, FontFace face, PdfFont font)
    {
        FontDescriptorValues descriptor = FontDescriptorBuilder.Describe(face, font.Variation);
        PdfValueWriter values = objects.BeginObject(objectNumber);
        values.BeginDictionary();
        FontDescriptorBuilder.WriteEntries(values, baseFont, descriptor, "FontFile2"u8, fontFile);
        if (cidSet != 0)
        {
            CidSetWriter.WriteEntry(values, cidSet);
        }

        values.EndDictionary();
        objects.EndObject();
    }

    // KeptGlyphs: the glyph IDs that a subset holds (the CIDs of its /CIDSet), ascending; empty for a full program.
    private readonly record struct EmbeddedProgram(ReadOnlyMemory<byte> Bytes, bool IsSubset, ushort[]? Kept = null)
    {
        public ushort[] KeptGlyphs => Kept ?? [];
    }
}
