// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using PowerSharp.Export.Pdf.Diagnostics;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Graphics.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Geometry;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Export.Pdf.Fonts;

/// <summary>The form of the font program of a <c>CIDFontType0</c> font (spec 27 FR-PDF-182; ISO 32000-2 section 9.9, Table 124).</summary>
internal enum CffFontFileForm
{
    /// <summary><c>/FontFile3</c> with <c>/Subtype /CIDFontType0C</c>: a bare CID-keyed CFF font program. Every profile accepts it.</summary>
    CidFontType0C = 0,

    /// <summary><c>/FontFile3</c> with <c>/Subtype /OpenType</c>: the OpenType font around the CID-keyed CFF table; PDF 1.6 and later, never PDF/A-1.</summary>
    OpenType = 1,
}

/// <summary>What <see cref="CffEmbedder"/> writes: the profile that decides the form of the program, and the filter of the program stream.</summary>
internal sealed record CffEmbedderSettings
{
    /// <summary>Gets the major version of the PDF output, 1 or 2.</summary>
    public int MajorVersion { get; init; } = 1;

    /// <summary>Gets the minor version of the PDF output.</summary>
    public int MinorVersion { get; init; } = 7;

    /// <summary>Gets the PDF/A part of the profile, 1 to 4, or 0 for none.</summary>
    public int PdfAPart { get; init; }

    /// <summary>
    /// Gets a value indicating whether the profile policy asks for the <c>/OpenType</c> form; it is used only where it is allowed
    /// (<see cref="CffEmbedder.ChooseForm"/>). The default is <see langword="false"/>: the CID-keyed CFF program that every profile accepts.
    /// </summary>
    public bool PreferOpenType { get; init; }

    /// <summary>Gets a value indicating whether the program stream is compressed with Flate. The default is <see langword="true"/>.</summary>
    public bool Compress { get; init; } = true;

    /// <summary>Gets the compression level of the program stream.</summary>
    public CompressionLevel CompressionLevel { get; init; } = CompressionLevel.Optimal;
}

/// <summary>The font program of a Type 0 font with CFF outlines, made by <see cref="CffEmbedder.Build"/>.</summary>
/// <param name="Form">The form of the program.</param>
/// <param name="Data">The bytes of the program: a bare CID-keyed CFF font for <see cref="CffFontFileForm.CidFontType0C"/>, an OpenType font for <see cref="CffFontFileForm.OpenType"/>.</param>
/// <param name="Face">The program read back as a face: glyph IDs are those of the source face, and the charset gives every glyph the CID equal to its glyph ID.</param>
/// <param name="IsSubset">Whether the program holds only the glyphs that the document shows (with glyph 0); <see langword="false"/> for full embedding, asked for or after a subsetting failure.</param>
/// <param name="SubsetFailed">Whether a subset was asked for and failed, so that the font was embedded in full with <c>PS2718</c>.</param>
internal sealed record CffFontProgram(CffFontFileForm Form, ReadOnlyMemory<byte> Data, FontFace Face, bool IsSubset, bool SubsetFailed);

/// <summary>
/// Embeds fonts with CFF outlines as <c>CIDFontType0</c> descendants of Type 0 fonts (spec 27 FR-PDF-182, FR-PDF-183; ISO 32000-2 sections
/// 9.7.4 and 9.9): it implements <see cref="IPdfFontBodyWriter"/> for the faces that <see cref="CanEmbed"/> accepts.
/// </summary>
/// <remarks>
/// <para>
/// <b>Program.</b> The CFF table goes through the subsetter of chapter 12 (<see cref="FontSubsetter"/>) with the glyph IDs kept and
/// <see cref="SubsetRequest.IdentityCidKeyed"/>: the output is a CID-keyed CFF font with the <c>ROS</c> Adobe-Identity-0, an FDArray and an
/// FDSelect, and a charset that gives every glyph the CID equal to its glyph ID, so the Identity-H codes of the content streams, which are
/// glyph IDs, select the glyphs directly. A name-keyed font is converted on the way (its accented characters become plain outlines); a
/// CID-keyed font keeps its Font DICTs and is re-keyed. Every other charstring is kept byte for byte, so the glyphs draw as before. The bare
/// CFF table is written as <c>/FontFile3 /Subtype /CIDFontType0C</c>; the OpenType font around it as <c>/Subtype /OpenType</c> only when
/// <see cref="CffEmbedderSettings.PreferOpenType"/> asks for it and the profile allows it (PDF 1.6 or later, not PDF/A-1).
/// </para>
/// <para>
/// <b>Modes and failures.</b> <see cref="PdfFontEmbedding.Subset"/> keeps the glyphs that the pages show plus glyph 0;
/// <see cref="PdfFontEmbedding.Full"/> keeps every glyph. A subset that cannot be made is replaced by the full font with <c>PS2718</c>
/// (FR-PDF-208). A program that cannot be converted even in full has no CIDFontType0 form; the decision to draw its text as outlines
/// (<c>PS2719</c>) belongs to the run writer, before the pages name the font, so here it is an <see cref="InvalidOperationException"/>.
/// </para>
/// <para>
/// <b>Objects.</b> <see cref="WriteFont"/> writes the Type 0 font (<c>/Encoding /Identity-H</c>), the <c>CIDFontType0</c> font with the
/// <c>/CIDSystemInfo</c> Adobe-Identity-0 of FR-PDF-183 (and no <c>/CIDToGIDMap</c>, which only <c>CIDFontType2</c> has), its descriptor and
/// the program stream. The widths, the descriptor values and the subset tag here are the plain forms that T27.09.04 and T27.09.05
/// refine: <c>/W</c> lists runs of consecutive CIDs with <c>/DW</c> the most frequent width, the descriptor takes its values from the face,
/// and the tag is six letters of the SHA-256 hash of the font identity and the glyph set (section 6.9). No <c>/ToUnicode</c> and no
/// <c>/CIDSet</c> are written yet.
/// </para>
/// <para>An instance is not thread-safe.</para>
/// </remarks>
internal sealed class CffEmbedder : IPdfFontBodyWriter
{
    private const int TextSpaceUnits = 1000;
    private const int MaxBaseFontLength = 63;

    private readonly CffEmbedderSettings _settings;
    private readonly DiagnosticsReporter? _diagnostics;

    /// <summary>Creates an embedder.</summary>
    /// <param name="settings">The profile and the stream filter; <see langword="null"/> for the defaults (PDF 1.7, no PDF/A, the CFF form, Flate).</param>
    /// <param name="diagnostics">Receives <c>PS2718</c>; <see langword="null"/> to report nothing.</param>
    public CffEmbedder(CffEmbedderSettings? settings = null, DiagnosticsReporter? diagnostics = null)
    {
        _settings = settings ?? new CffEmbedderSettings();
        _diagnostics = diagnostics;
        Form = ChooseForm(_settings.MajorVersion, _settings.MinorVersion, _settings.PdfAPart, _settings.PreferOpenType);
    }

    /// <summary>Gets the form in which this embedder writes programs.</summary>
    public CffFontFileForm Form { get; }

    /// <summary>
    /// Decides the form of the program (FR-PDF-182): <see cref="CffFontFileForm.OpenType"/> only when it is requested, the version is PDF
    /// 1.6 or later and the profile is not PDF/A-1; <see cref="CffFontFileForm.CidFontType0C"/> otherwise.
    /// </summary>
    /// <param name="majorVersion">The major version of the output.</param>
    /// <param name="minorVersion">The minor version of the output.</param>
    /// <param name="pdfAPart">The PDF/A part, or 0 for none.</param>
    /// <param name="openTypeRequested">Whether the profile policy asks for the OpenType form.</param>
    /// <returns>The form.</returns>
    public static CffFontFileForm ChooseForm(int majorVersion, int minorVersion, int pdfAPart, bool openTypeRequested)
    {
        bool allowed = (majorVersion > 1 || (majorVersion == 1 && minorVersion >= 6)) && pdfAPart != 1;
        return openTypeRequested && allowed ? CffFontFileForm.OpenType : CffFontFileForm.CidFontType0C;
    }

    /// <summary>Tells whether a face has CFF outlines that this embedder writes; CFF2 and TrueType faces are not.</summary>
    /// <param name="face">The face of a font.</param>
    /// <returns><see langword="true"/> for a face with a <c>CFF </c> table.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="face"/> is <see langword="null"/>.</exception>
    public static bool CanEmbed(IFontFaceRef face)
    {
        ArgumentNullException.ThrowIfNull(face);
        return face is FontFace fontFace ? fontFace.OutlineFormat == FontOutlineFormat.Cff : face.Program.Format == FontProgramFormat.Cff;
    }

    /// <summary>Makes the font program of a font: the subset or the whole font, converted to a CID-keyed CFF font with CID equal to glyph ID.</summary>
    /// <param name="font">The font, with every glyph that the document shows.</param>
    /// <returns>The program.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="font"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The face has no usable CFF outlines, or its program cannot be converted even in full.</exception>
    public CffFontProgram Build(PdfFont font)
    {
        ArgumentNullException.ThrowIfNull(font);
        FontFace face = ResolveFace(font.Face);
        if (face.OutlineFormat != FontOutlineFormat.Cff)
        {
            throw new InvalidOperationException("The face has " + face.OutlineFormat.ToString() + " outlines; only faces with a CFF table embed as CIDFontType0.");
        }

        bool subsetFailed = false;
        if (font.Embedding == PdfFontEmbedding.Subset)
        {
            var glyphs = new HashSet<ushort>(font.GetUsedGlyphs()) { 0 };
            try
            {
                return Package(FontSubsetter.Subset(face, Request(glyphs)), isSubset: true, subsetFailed: false);
            }
            catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException or CorruptDocumentException)
            {
                // FR-PDF-208: the whole font instead, with PS2718.
                subsetFailed = true;
                ReportSubsetFailure(font, exception);
            }
        }

        var all = new HashSet<ushort>();
        for (int glyph = 0; glyph < face.GlyphCount; glyph++)
        {
            all.Add((ushort)glyph);
        }

        try
        {
            return Package(FontSubsetter.Subset(face, Request(all)), isSubset: false, subsetFailed);
        }
        catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException or CorruptDocumentException)
        {
            throw new InvalidOperationException("The CFF program of font " + font.Index.ToString(CultureInfo.InvariantCulture) + " cannot be written as a CID-keyed font; its runs needed the outline fallback (PS2719).", exception);
        }
    }

    /// <summary>Writes the program stream of a font: <c>/FontFile3</c> with the <c>/Subtype</c> of its form.</summary>
    /// <param name="program">The program from <see cref="Build"/>.</param>
    /// <param name="objects">The object layer; no object is open.</param>
    /// <returns>The object number of the stream.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    public int WriteFontFile(CffFontProgram program, PdfObjectWriter objects)
    {
        ArgumentNullException.ThrowIfNull(program);
        ArgumentNullException.ThrowIfNull(objects);
        int number = objects.AllocateObjectNumber();
        WriteFontFile(program, objects, number);
        return number;
    }

    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The face has no usable CFF outlines, or its program cannot be converted even in full.</exception>
    public void WriteFont(PdfFont font, PdfObjectWriter objects)
    {
        ArgumentNullException.ThrowIfNull(font);
        ArgumentNullException.ThrowIfNull(objects);
        WriteFontObjects(font, objects);
    }

    private void WriteFontFile(CffFontProgram program, PdfObjectWriter objects, int number)
    {
        using var streams = new PdfStreamWriter(objects, _settings.CompressionLevel);
        streams.Write(
            number,
            program.Data.Span,
            _settings.Compress ? PdfStreamFilter.Flate : PdfStreamFilter.None,
            program.Form,
            static (values, form) =>
            {
                values.WriteName("Subtype"u8);
                values.WriteName(form == CffFontFileForm.OpenType ? "OpenType"u8 : "CIDFontType0C"u8);
            });
    }

    private void WriteFontObjects(PdfFont font, PdfObjectWriter objects)
    {
        CffFontProgram program = Build(font);
        FontFace face = program.Face;
        ushort[] glyphs = ShownGlyphs(font, program);
        string baseFont = BaseFontName(font, face, glyphs, program.IsSubset);

        int descendant = objects.AllocateObjectNumber();
        int descriptor = objects.AllocateObjectNumber();
        objects.WriteObject(font.ObjectNumber, (baseFont, descendant), static (values, state) =>
        {
            values.BeginDictionary();
            values.WriteName("Type"u8);
            values.WriteName("Font"u8);
            values.WriteName("Subtype"u8);
            values.WriteName("Type0"u8);
            values.WriteName("BaseFont"u8);
            values.WriteName(state.baseFont);
            values.WriteName("Encoding"u8);
            values.WriteName("Identity-H"u8);
            values.WriteName("DescendantFonts"u8);
            values.BeginArray();
            values.WriteReference(state.descendant);
            values.EndArray();
            values.EndDictionary();
        });

        (int defaultWidth, List<(int First, List<int> Widths)> runs) = Widths(face, glyphs);
        objects.WriteObject(descendant, (baseFont, descriptor, defaultWidth, runs), static (values, state) =>
        {
            values.BeginDictionary();
            values.WriteName("Type"u8);
            values.WriteName("Font"u8);
            values.WriteName("Subtype"u8);
            values.WriteName("CIDFontType0"u8);
            values.WriteName("BaseFont"u8);
            values.WriteName(state.baseFont);
            values.WriteName("CIDSystemInfo"u8);
            values.BeginDictionary();
            values.WriteName("Registry"u8);
            values.WriteLiteralString("Adobe"u8);
            values.WriteName("Ordering"u8);
            values.WriteLiteralString("Identity"u8);
            values.WriteName("Supplement"u8);
            values.WriteInteger(0);
            values.EndDictionary();
            values.WriteName("FontDescriptor"u8);
            values.WriteReference(state.descriptor);
            values.WriteName("DW"u8);
            values.WriteInteger(state.defaultWidth);
            if (state.runs.Count > 0)
            {
                values.WriteName("W"u8);
                values.BeginArray();
                foreach ((int first, List<int> widths) in state.runs)
                {
                    values.WriteInteger(first);
                    values.BeginArray();
                    foreach (int width in widths)
                    {
                        values.WriteInteger(width);
                    }

                    values.EndArray();
                }

                values.EndArray();
            }

            values.EndDictionary();
        });

        DescriptorValues metrics = Describe(face, glyphs);
        int fontFile = objects.AllocateObjectNumber();
        objects.WriteObject(descriptor, (baseFont, metrics, fontFile), static (values, state) =>
        {
            DescriptorValues m = state.metrics;
            values.BeginDictionary();
            values.WriteName("Type"u8);
            values.WriteName("FontDescriptor"u8);
            values.WriteName("FontName"u8);
            values.WriteName(state.baseFont);
            values.WriteName("Flags"u8);
            values.WriteInteger(m.Flags);
            values.WriteName("FontBBox"u8);
            values.BeginArray();
            values.WriteInteger(m.XMin);
            values.WriteInteger(m.YMin);
            values.WriteInteger(m.XMax);
            values.WriteInteger(m.YMax);
            values.EndArray();
            values.WriteName("ItalicAngle"u8);
            values.WriteReal(m.ItalicAngle);
            values.WriteName("Ascent"u8);
            values.WriteInteger(m.Ascent);
            values.WriteName("Descent"u8);
            values.WriteInteger(m.Descent);
            values.WriteName("CapHeight"u8);
            values.WriteInteger(m.CapHeight);
            values.WriteName("StemV"u8);
            values.WriteInteger(m.StemV);
            values.WriteName("FontFile3"u8);
            values.WriteReference(state.fontFile);
            values.EndDictionary();
        });

        WriteFontFile(program, objects, fontFile);
    }

    // The glyph IDs are kept (CID equal to glyph ID) and only the outlines are needed: no layout closure, no layout tables, the naming records only.
    private static SubsetRequest Request(HashSet<ushort> glyphs)
    {
        return new SubsetRequest(new HashSet<int>(), glyphs, LayoutClosure: false, RetainGlyphIds: true, KeepHinting: false, KeepLayoutTables: false, Names: SubsetNameTable.Minimal)
        {
            IdentityCidKeyed = true,
        };
    }

    private CffFontProgram Package(FontSubset subset, bool isSubset, bool subsetFailed)
    {
        ReadOnlyMemory<byte> data = Form == CffFontFileForm.OpenType ? subset.FontProgram : subset.Face.GetTable(OpenTypeTag.Create("CFF "));
        if (data.IsEmpty)
        {
            throw new InvalidOperationException("The converted font has no CFF table.");
        }

        return new CffFontProgram(Form, data, subset.Face, isSubset, subsetFailed);
    }

    private static FontFace ResolveFace(IFontFaceRef face)
    {
        if (face is FontFace fontFace)
        {
            return fontFace;
        }

        IReadOnlyList<FontFace> faces = FontFace.Load(face.Program.Bytes, new FontLoadOptions { FaceIndex = face.Identity.FaceIndex });
        return faces.Count > 0
            ? faces[0]
            : throw new InvalidOperationException("The font program of the face cannot be read, so it cannot be embedded (PS2719 belongs to the run writer).");
    }

    private void ReportSubsetFailure(PdfFont font, Exception exception)
    {
        DiagnosticsReporter? reporter = _diagnostics;
        if (reporter is null)
        {
            return;
        }

        DiagnosticDescriptor descriptor = DiagnosticDescriptors.SubsettingFailed;
        if (reporter.IsEnabled(descriptor))
        {
            ReadOnlySpan<KeyValuePair<string, string>> arguments =
            [
                new KeyValuePair<string, string>("font", font.Index.ToString(CultureInfo.InvariantCulture)),
                new KeyValuePair<string, string>("reason", exception.GetType().Name),
            ];
            reporter.Report(descriptor, null, arguments, "PS2718|" + font.ObjectNumber.ToString(CultureInfo.InvariantCulture));
        }

        reporter.ThrowIfAborted();
    }

    // The CIDs that /W describes: the glyphs the pages show and glyph 0, which every subset holds; every glyph of a full program.
    private static ushort[] ShownGlyphs(PdfFont font, CffFontProgram program)
    {
        if (!program.IsSubset)
        {
            ushort[] all = new ushort[program.Face.GlyphCount];
            for (int glyph = 0; glyph < all.Length; glyph++)
            {
                all[glyph] = (ushort)glyph;
            }

            return all;
        }

        var glyphs = new SortedSet<ushort>(font.GetUsedGlyphs()) { 0 };
        return [.. glyphs];
    }

    // Section 6.9: the first six bytes of SHA-256(content hash, face index, sorted glyph IDs), each modulo 26 added to 'A'.
    private static string BaseFontName(PdfFont font, FontFace face, ushort[] glyphs, bool isSubset)
    {
        string name = PostScriptName(face);
        if (!isSubset)
        {
            return name;
        }

        FontFaceIdentity identity = font.Identity;
        byte[] input = new byte[identity.ContentHash.Length + 4 + (2 * glyphs.Length)];
        identity.ContentHash.CopyTo(input);
        int position = identity.ContentHash.Length;
        input[position++] = (byte)(identity.FaceIndex >> 24);
        input[position++] = (byte)(identity.FaceIndex >> 16);
        input[position++] = (byte)(identity.FaceIndex >> 8);
        input[position++] = (byte)identity.FaceIndex;
        foreach (ushort glyph in glyphs)
        {
            input[position++] = (byte)(glyph >> 8);
            input[position++] = (byte)glyph;
        }

        byte[] hash = SHA256.HashData(input);
        Span<char> tag = stackalloc char[7];
        for (int i = 0; i < 6; i++)
        {
            tag[i] = (char)('A' + (hash[i] % 26));
        }

        tag[6] = '+';
        return string.Concat(tag, name);
    }

    // The PostScript name without spaces and delimiters, at most 63 characters; the full name when the face has none.
    private static string PostScriptName(FontFace face)
    {
        string source = face.PostScriptName ?? face.FullName;
        var name = new System.Text.StringBuilder(Math.Min(source.Length, MaxBaseFontLength));
        foreach (char c in source)
        {
            if (c is > ' ' and < (char)0x7F and not ('(' or ')' or '<' or '>' or '[' or ']' or '{' or '}' or '/' or '%'))
            {
                name.Append(c);
                if (name.Length == MaxBaseFontLength)
                {
                    break;
                }
            }
        }

        return name.Length > 0 ? name.ToString() : "Unnamed";
    }

    private static int Scale(double fontUnits, int unitsPerEm)
    {
        return (int)Math.Round(fontUnits * TextSpaceUnits / unitsPerEm, MidpointRounding.AwayFromZero);
    }

    // /DW is the most frequent width (the smallest on a tie); /W lists the other glyphs in runs of consecutive CIDs.
    private static (int DefaultWidth, List<(int First, List<int> Widths)> Runs) Widths(FontFace face, ushort[] glyphs)
    {
        int[] widths = new int[glyphs.Length];
        var counts = new SortedDictionary<int, int>();
        for (int i = 0; i < glyphs.Length; i++)
        {
            widths[i] = Scale(face.GetGlyphMetrics(glyphs[i]).Advance, face.UnitsPerEm);
            counts[widths[i]] = counts.TryGetValue(widths[i], out int count) ? count + 1 : 1;
        }

        int defaultWidth = TextSpaceUnits;
        int best = 0;
        foreach ((int width, int count) in counts)
        {
            if (count > best)
            {
                best = count;
                defaultWidth = width;
            }
        }

        var runs = new List<(int First, List<int> Widths)>();
        int previous = -2;
        for (int i = 0; i < glyphs.Length; i++)
        {
            if (widths[i] == defaultWidth)
            {
                continue;
            }

            if (glyphs[i] != previous + 1 || runs.Count == 0)
            {
                runs.Add((glyphs[i], []));
            }

            runs[^1].Widths.Add(widths[i]);
            previous = glyphs[i];
        }

        return (defaultWidth, runs);
    }

    private static DescriptorValues Describe(FontFace face, ushort[] glyphs)
    {
        int unitsPerEm = face.UnitsPerEm;
        FontMetrics metrics = face.Metrics;
        float xMin = float.MaxValue;
        float yMin = float.MaxValue;
        float xMax = float.MinValue;
        float yMax = float.MinValue;
        foreach (ushort glyph in glyphs)
        {
            RectangleF bounds = face.GetGlyphMetrics(glyph).Bounds;
            if (bounds.IsEmpty)
            {
                continue;
            }

            xMin = Math.Min(xMin, Math.Min(bounds.Left, bounds.Right));
            xMax = Math.Max(xMax, Math.Max(bounds.Left, bounds.Right));
            yMin = Math.Min(yMin, Math.Min(bounds.Top, bounds.Bottom));
            yMax = Math.Max(yMax, Math.Max(bounds.Top, bounds.Bottom));
        }

        if (xMin > xMax)
        {
            xMin = yMin = xMax = yMax = 0;
        }

        int ascent = Scale(metrics.Ascender, unitsPerEm);
        int capHeight = metrics.CapHeight > 0 ? Scale(metrics.CapHeight, unitsPerEm) : (int)Math.Round(ascent * 0.7, MidpointRounding.AwayFromZero);

        // Flags: Symbolic (4) for every CIDFont, FixedPitch (1) and Italic (64) from the face.
        int flags = 4 | (metrics.IsFixedPitch ? 1 : 0) | (face.IsItalic ? 64 : 0);
        double italicAngle = Math.Round(metrics.ItalicAngle.Degrees, 3, MidpointRounding.AwayFromZero);
        int weight = Math.Clamp(face.Weight, 1, 1000);
        int stemV = weight <= 400 ? 80 : weight >= 700 ? 140 : 80 + ((weight - 400) / 5);
        return new DescriptorValues(
            flags,
            (int)Math.Floor(xMin * TextSpaceUnits / unitsPerEm),
            (int)Math.Floor(yMin * TextSpaceUnits / unitsPerEm),
            (int)Math.Ceiling(xMax * TextSpaceUnits / unitsPerEm),
            (int)Math.Ceiling(yMax * TextSpaceUnits / unitsPerEm),
            italicAngle,
            ascent,
            Scale(metrics.Descender, unitsPerEm),
            capHeight,
            stemV);
    }

    private readonly record struct DescriptorValues(int Flags, int XMin, int YMin, int XMax, int YMax, double ItalicAngle, int Ascent, int Descent, int CapHeight, int StemV);
}
