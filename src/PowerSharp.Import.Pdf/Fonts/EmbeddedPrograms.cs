// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf.Diagnostics;
using PowerSharp.Import.Pdf.Filters;
using PowerSharp.Import.Pdf.Fonts.Type1;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Text.Fonts;
using PowerSharp.Text.Fonts.OpenType;
using PowerSharp.Text.Fonts.OpenType.Cff;
using PowerSharp.Text.Fonts.OpenType.Tables;

namespace PowerSharp.Import.Pdf.Fonts;

/// <summary>A font program of a PDF file, loaded by the font engine.</summary>
/// <param name="face">The face.</param>
/// <param name="builtInEncoding">The encoding of a Type 1 program; that of a CFF program is read from the face.</param>
internal sealed class EmbeddedProgram(FontFace face, SimpleEncoding? builtInEncoding)
{
    private readonly SimpleEncoding? _builtInEncoding = builtInEncoding;
    private CffTable? _cff;
    private IReadOnlyList<CmapEncodingRecord>? _cmapRecords;
    private Dictionary<int, string>? _texts;

    /// <summary>Gets the face.</summary>
    public FontFace Face { get; } = face;

    /// <summary>Gets a value that tells whether the glyphs are Type 1 or CFF outlines, which simple fonts choose by name.</summary>
    public bool HasNamedOutlines => Face.OutlineFormat == FontOutlineFormat.Cff && !Cff.IsCidKeyed;

    /// <summary>Gets the records of the <c>cmap</c> table; none when the program has no usable one.</summary>
    public IReadOnlyList<CmapEncodingRecord> CmapRecords => _cmapRecords ??= ReadCmapRecords();

    private CffTable Cff => _cff ??= CffTable.Parse(Face.GetTable(new OpenTypeTag(SfntTag.Cff)), Quiet(SfntTag.Cff));

    /// <summary>Makes diagnostics for reading a table a second time; the font engine has reported its faults the first time.</summary>
    /// <param name="tag">The tag of the table.</param>
    /// <returns>The diagnostics, which go nowhere.</returns>
    public static TableDiagnostics Quiet(uint tag)
    {
        return new TableDiagnostics(new DiagnosticsReporter(DiagnosticsSinks.Null), null, 0, tag, 0);
    }

    /// <summary>Gets the encoding that the program itself has (section 9.6.5.1), for Type 1 and CFF programs.</summary>
    /// <returns>The encoding, or <see langword="null"/>.</returns>
    public SimpleEncoding? ReadBuiltInEncoding()
    {
        if (_builtInEncoding is not null || !HasNamedOutlines)
        {
            return _builtInEncoding;
        }

        string?[] names = new string?[256];
        for (int code = 0; code < names.Length; code++)
        {
            names[code] = Cff.TryGetGlyphByCode((byte)code, out int glyph) && glyph != 0 ? Cff.GetGlyphName(glyph) : null;
        }

        return new SimpleEncoding(names);
    }

    /// <summary>
    /// Finds the text of a glyph in the program (FR-IMP-198): the lowest character that its <c>cmap</c> maps to the glyph, private characters aside, or the
    /// meaning of its name.
    /// </summary>
    /// <param name="glyphId">The glyph.</param>
    /// <returns>The text, or <see langword="null"/>.</returns>
    public string? FindText(uint glyphId)
    {
        _texts ??= ReadTexts();
        return glyphId != 0 && _texts.TryGetValue((int)glyphId, out string? text) ? text : null;
    }

    /// <summary>Reads a subtable of <c>cmap</c>.</summary>
    /// <param name="record">Its record.</param>
    /// <returns>The subtable, or <see langword="null"/> when it cannot be read.</returns>
    public CmapSubtable? ReadCmapSubtable(in CmapEncodingRecord record)
    {
        ReadOnlyMemory<byte> table = Face.GetTable(new OpenTypeTag(SfntTag.Cmap));
        return CmapSubtable.Parse(table[(int)record.Offset..], (int)record.Offset, Face.GlyphCount, Quiet(SfntTag.Cmap));
    }

    private IReadOnlyList<CmapEncodingRecord> ReadCmapRecords()
    {
        try
        {
            return CmapTable.Parse(Face.GetTable(new OpenTypeTag(SfntTag.Cmap)), Face.GlyphCount, Quiet(SfntTag.Cmap)).Records;
        }
        catch (CorruptDocumentException)
        {
            return [];
        }
    }

    private Dictionary<int, string> ReadTexts()
    {
        var texts = new Dictionary<int, string>();
        var coverage = CoverageIndex.Create(Face);
        for (int i = 0; i < coverage.RangeCount; i++)
        {
            (int first, int last) = coverage.GetRange(i);
            for (int codePoint = first; codePoint <= last; codePoint++)
            {
                // A cmap may map all of Unicode to one glyph; once every glyph has its text the rest cannot add any.
                if (texts.Count >= Face.GlyphCount)
                {
                    return texts;
                }

                bool isPrivate = codePoint is >= 0xE000 and <= 0xF8FF or >= 0xF0000;
                if (codePoint >= 32 && !isPrivate && codePoint is < 0xD800 or > 0xDFFF && Face.TryGetGlyph(codePoint, out ushort glyph) && glyph != 0)
                {
                    texts.TryAdd(glyph, char.ConvertFromUtf32(codePoint));
                }
            }
        }

        var post = PostTable.Parse(Face.GetTable(new OpenTypeTag(SfntTag.Post)), Quiet(SfntTag.Post));
        for (int glyph = 1; glyph < Face.GlyphCount; glyph++)
        {
            string? name = post is { HasGlyphNames: true } && post.TryGetGlyphName(glyph, out string? found) ? found : HasNamedOutlines ? Cff.GetGlyphName(glyph) : null;
            if (!texts.ContainsKey(glyph) && GlyphNames.ToUnicode(name) is { } text)
            {
                texts.Add(glyph, text);
            }
        }

        return texts;
    }
}

/// <summary>
/// Loads the font programs of font descriptors with the parsers of the font engine (T31.12.05, FR-IMP-187, FR-IMP-189, FR-IMP-190): Type 1, bare CFF, and TrueType
/// and OpenType with the tables that subsets leave out. The first bytes decide about the format, because many files use the wrong key.
/// </summary>
/// <param name="store">The objects of the file.</param>
/// <param name="decoder">Decodes the streams.</param>
internal sealed class EmbeddedPrograms(PdfObjectStore store, PdfStreamDecoder decoder)
{
    private static readonly FontLoadOptions s_options = new() { Tolerance = FontTolerance.Embedded };

    private readonly Dictionary<PdfStream, EmbeddedProgram?> _programs = new(ReferenceEqualityComparer.Instance);

    /// <summary>Loads the program of a font.</summary>
    /// <param name="descriptor">The font descriptor.</param>
    /// <returns>The program, or <see langword="null"/> when there is none or it cannot be used (PS3104).</returns>
    public EmbeddedProgram? Load(FontDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        if (descriptor.Dictionary is not { } dictionary
            || (Find(dictionary, "FontFile3"u8) ?? Find(dictionary, "FontFile2"u8) ?? Find(dictionary, "FontFile"u8)) is not { } stream)
        {
            return null;
        }

        if (!_programs.TryGetValue(stream, out EmbeddedProgram? program))
        {
            program = Parse(decoder.Decode(stream).Data, store.Guard);
            if (program is null)
            {
                store.Guard.Aggregator?.Report(DiagnosticDescriptors.PdfSyntaxRecovered);
            }

            _programs.Add(stream, program);
        }

        return program;
    }

    /// <summary>Parses a font program.</summary>
    /// <param name="data">The bytes.</param>
    /// <param name="guard">Cancellation and reports of the import.</param>
    /// <returns>The program, or <see langword="null"/>.</returns>
    public static EmbeddedProgram? Parse(ReadOnlyMemory<byte> data, LimitGuard guard)
    {
        ArgumentNullException.ThrowIfNull(guard);
        if (data.Length < 4)
        {
            return null;
        }

        uint signature = BinaryPrimitives.ReadUInt32BigEndian(data.Span);
        if (signature is SfntDirectory.TrueTypeVersion or SfntDirectory.AppleTrueTypeVersion or SfntDirectory.OpenTypeCffVersion or SfntTag.TrueTypeCollection)
        {
            IReadOnlyList<FontFace> faces = FontFace.Load(data, s_options);
            return faces.Count > 0 ? new EmbeddedProgram(faces[0], null) : null;
        }

        // A CFF header: major version 1, and a header size that no text has in this place.
        if (data.Span[0] == 1 && data.Span[2] is >= 4 and < 32)
        {
            return LoadCff(data, null);
        }

        return Type1Parser.Parse(data, guard) is { } program ? LoadCff(Type1Converter.ToCff(program, guard), program.Encoding) : null;
    }

    private static EmbeddedProgram? LoadCff(ReadOnlyMemory<byte> data, SimpleEncoding? encoding)
    {
        try
        {
            return new EmbeddedProgram(FontFace.LoadCff(data, s_options), encoding);
        }
        catch (CorruptDocumentException)
        {
            return null;
        }
    }

    private PdfStream? Find(PdfDictionary dictionary, ReadOnlySpan<byte> key)
    {
        return store.Resolve(dictionary.Get(key)).AsStream();
    }
}
