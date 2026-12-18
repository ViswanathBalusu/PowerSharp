// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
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
/// default is embedded as the static instance at those coordinates (<see cref="TrueTypeInstanceBuilder"/>); at the default coordinates the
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
    // The glyph advances and the descriptor are in thousandths of an em.
    private const double GlyphSpaceUnits = 1000.0;

    // PostScript names of fonts are at most 63 characters; the tag and the plus sign come before the name.
    private const int MaxPostScriptNameLength = 63;

    private const int SymbolicFlag = 4;
    private const int FixedPitchFlag = 1;
    private const int SerifFlag = 2;
    private const int ItalicFlag = 64;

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
        string baseFont = (program.IsSubset ? SubsetTag(font.Identity, font.Variation, used) + "+" : string.Empty) + BaseName(face);

        int cidFont = objects.AllocateObjectNumber();
        int descriptor = objects.AllocateObjectNumber();
        int fontFile = objects.AllocateObjectNumber();
        ReadOnlyMemory<byte> toUnicode = ToUnicodeSource?.Invoke(font) ?? default;
        int toUnicodeObject = toUnicode.IsEmpty ? 0 : objects.AllocateObjectNumber();

        WriteType0(objects, font.ObjectNumber, baseFont, cidFont, toUnicodeObject);
        WriteCidFont(objects, cidFont, baseFont, descriptor, face, font, used);
        WriteDescriptor(objects, descriptor, baseFont, fontFile, face, font);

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
    }

    /// <summary>
    /// Computes the six-letter subset tag of a font (spec 27 section 6.9): the first six bytes of SHA-256 of the font identity and the sorted
    /// glyph IDs, each byte modulo 26 added to <c>A</c>. The identity is the content hash of the program, the face index and the variation
    /// coordinates; each number is four bytes in big-endian order and each glyph ID two.
    /// </summary>
    /// <param name="identity">The identity of the face.</param>
    /// <param name="variation">The variation coordinates of the instance; the default for a static face.</param>
    /// <param name="glyphs">The glyph IDs that the document shows, ascending.</param>
    /// <returns>The tag, six upper-case letters.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="identity"/> is <see langword="null"/>.</exception>
    public static string SubsetTag(FontFaceIdentity identity, in VariationCoordinates variation, ReadOnlySpan<ushort> glyphs)
    {
        ArgumentNullException.ThrowIfNull(identity);
        ReadOnlySpan<byte> hash = identity.ContentHash;
        ReadOnlySpan<int> coordinates = variation.Normalized;
        byte[] input = new byte[hash.Length + 4 + (4 * coordinates.Length) + (2 * glyphs.Length)];
        hash.CopyTo(input);
        int position = hash.Length;
        BinaryPrimitives.WriteInt32BigEndian(input.AsSpan(position), identity.FaceIndex);
        position += 4;
        foreach (int coordinate in coordinates)
        {
            BinaryPrimitives.WriteInt32BigEndian(input.AsSpan(position), coordinate);
            position += 4;
        }

        foreach (ushort glyph in glyphs)
        {
            BinaryPrimitives.WriteUInt16BigEndian(input.AsSpan(position), glyph);
            position += 2;
        }

        Span<byte> digest = stackalloc byte[SHA256.HashSizeInBytes];
        _ = SHA256.HashData(input, digest);
        Span<char> tag = stackalloc char[6];
        for (int i = 0; i < tag.Length; i++)
        {
            tag[i] = (char)('A' + (digest[i] % 26));
        }

        return new string(tag);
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
                return new EmbeddedProgram(TrueTypeInstanceBuilder.Build(face, font.Variation, used), IsSubset: true);
            }

            // The glyph IDs are the content: no code points, and no closure over the layout tables, because the glyphs are already the result of shaping.
            SubsetRequest request = new(new HashSet<int>(), new HashSet<ushort>(used), LayoutClosure: false, RetainGlyphIds: true, KeepHinting: false, KeepLayoutTables: false, Names: SubsetNameTable.Minimal);
            FontSubset subset = _subsetter(face, request);
            return new EmbeddedProgram(subset.FontProgram, IsSubset: true);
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
        int[] widths = new int[used.Length];
        double scale = GlyphSpaceUnits / face.UnitsPerEm;
        for (int i = 0; i < used.Length; i++)
        {
            widths[i] = (int)Math.Round(face.GetGlyphMetrics(used[i], font.Variation).Advance * scale, MidpointRounding.AwayFromZero);
        }

        int defaultWidth = MostFrequent(widths);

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
        values.WriteName("DW"u8);
        values.WriteInteger(defaultWidth);
        WriteWidths(values, used, widths, defaultWidth);
        values.EndDictionary();
        objects.EndObject();
    }

    // The most frequent width, the smallest among equally frequent ones; 1000, the default of the format, when there is none.
    private static int MostFrequent(int[] widths)
    {
        if (widths.Length == 0)
        {
            return (int)GlyphSpaceUnits;
        }

        Dictionary<int, int> counts = [];
        foreach (int width in widths)
        {
            counts[width] = counts.GetValueOrDefault(width) + 1;
        }

        int best = 0;
        int bestCount = 0;
        foreach (KeyValuePair<int, int> entry in counts)
        {
            if (entry.Value > bestCount || (entry.Value == bestCount && entry.Key < best))
            {
                best = entry.Key;
                bestCount = entry.Value;
            }
        }

        return best;
    }

    // /W: the glyphs whose width is not the default, as "c [w1 w2 ...]" for consecutive CIDs and "c1 c2 w" for runs of three or more equal widths.
    private static void WriteWidths(PdfValueWriter values, ushort[] glyphs, int[] widths, int defaultWidth)
    {
        bool any = false;
        foreach (int width in widths)
        {
            any |= width != defaultWidth;
        }

        if (!any)
        {
            return;
        }

        values.WriteName("W"u8);
        values.BeginArray();
        int i = 0;
        while (i < glyphs.Length)
        {
            if (widths[i] == defaultWidth)
            {
                i++;
                continue;
            }

            // A group of consecutive CIDs that all differ from the default width.
            int groupEnd = i + 1;
            while (groupEnd < glyphs.Length && glyphs[groupEnd] == glyphs[groupEnd - 1] + 1 && widths[groupEnd] != defaultWidth)
            {
                groupEnd++;
            }

            int pending = i;
            int position = i;
            while (position < groupEnd)
            {
                int runEnd = position + 1;
                while (runEnd < groupEnd && widths[runEnd] == widths[position])
                {
                    runEnd++;
                }

                if (runEnd - position >= 3)
                {
                    WriteArrayForm(values, glyphs, widths, pending, position);
                    values.WriteInteger(glyphs[position]);
                    values.WriteInteger(glyphs[runEnd - 1]);
                    values.WriteInteger(widths[position]);
                    pending = runEnd;
                }

                position = runEnd;
            }

            WriteArrayForm(values, glyphs, widths, pending, groupEnd);
            i = groupEnd;
        }

        values.EndArray();
    }

    private static void WriteArrayForm(PdfValueWriter values, ushort[] glyphs, int[] widths, int start, int end)
    {
        if (start >= end)
        {
            return;
        }

        values.WriteInteger(glyphs[start]);
        values.BeginArray();
        for (int i = start; i < end; i++)
        {
            values.WriteInteger(widths[i]);
        }

        values.EndArray();
    }

    private static void WriteDescriptor(PdfObjectWriter objects, int objectNumber, string baseFont, int fontFile, FontFace face, PdfFont font)
    {
        FontMetrics metrics = face.GetMetrics(font.Variation);
        double scale = GlyphSpaceUnits / face.UnitsPerEm;
        ReadOnlySpan<byte> os2 = face.GetTable(OpenTypeTag.Create("OS/2")).Span;
        ReadOnlySpan<byte> head = face.GetTable(OpenTypeTag.Create("head")).Span;

        int ascent = Scaled(metrics.Ascender, scale);
        int descent = Scaled(metrics.Descender, scale);
        bool hasCapHeight = os2.Length >= 90 && BinaryPrimitives.ReadUInt16BigEndian(os2) >= 2 && BinaryPrimitives.ReadInt16BigEndian(os2[88..]) > 0;
        int capHeight = hasCapHeight ? Scaled(metrics.CapHeight, scale) : (int)Math.Round(ascent * 0.7, MidpointRounding.AwayFromZero);
        double italicAngle = metrics.ItalicAngle.Degrees;

        int flags = SymbolicFlag;
        if (metrics.IsFixedPitch)
        {
            flags |= FixedPitchFlag;
        }

        // sFamilyClass classes 1 to 5 and 7 are the serif designs.
        if (os2.Length >= 32 && os2[30] is (>= 1 and <= 5) or 7)
        {
            flags |= SerifFlag;
        }

        if (face.IsItalic || italicAngle != 0)
        {
            flags |= ItalicFlag;
        }

        int[] box = head.Length >= 44
            ?
            [
                Scaled(BinaryPrimitives.ReadInt16BigEndian(head[36..]), scale),
                Scaled(BinaryPrimitives.ReadInt16BigEndian(head[38..]), scale),
                Scaled(BinaryPrimitives.ReadInt16BigEndian(head[40..]), scale),
                Scaled(BinaryPrimitives.ReadInt16BigEndian(head[42..]), scale),
            ]
            : [0, descent, (int)GlyphSpaceUnits, ascent];

        PdfValueWriter values = objects.BeginObject(objectNumber);
        values.BeginDictionary();
        values.WriteName("Type"u8);
        values.WriteName("FontDescriptor"u8);
        values.WriteName("FontName"u8);
        values.WriteName(baseFont);
        values.WriteName("Flags"u8);
        values.WriteInteger(flags);
        values.WriteName("FontBBox"u8);
        values.BeginArray();
        foreach (int coordinate in box)
        {
            values.WriteInteger(coordinate);
        }

        values.EndArray();
        values.WriteName("ItalicAngle"u8);
        values.WriteReal(italicAngle);
        values.WriteName("Ascent"u8);
        values.WriteInteger(ascent);
        values.WriteName("Descent"u8);
        values.WriteInteger(descent);
        values.WriteName("CapHeight"u8);
        values.WriteInteger(capHeight);
        values.WriteName("StemV"u8);
        values.WriteInteger(StemV(face.Weight));
        values.WriteName("FontFile2"u8);
        values.WriteReference(fontFile);
        values.EndDictionary();
        objects.EndObject();
    }

    private static int Scaled(int value, double scale)
    {
        return (int)Math.Round(value * scale, MidpointRounding.AwayFromZero);
    }

    // The fixed table of StemV by usWeightClass (FR-PDF-188): the nearest class of 100 to 900 gives 50, 60, 70, 80, 90, 105, 120, 140, 160.
    private static int StemV(int weightClass)
    {
        ReadOnlySpan<int> table = [50, 60, 70, 80, 90, 105, 120, 140, 160];
        int index = Math.Clamp((int)Math.Round(weightClass / 100.0, MidpointRounding.AwayFromZero), 1, table.Length) - 1;
        return table[index];
    }

    private readonly record struct EmbeddedProgram(ReadOnlyMemory<byte> Bytes, bool IsSubset);
}
