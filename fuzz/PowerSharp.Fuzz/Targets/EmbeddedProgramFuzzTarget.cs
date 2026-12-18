// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Text.Embedding;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The loaders of embedded font programs (T12.28.03, FR-LYT-435, TR-LYT-002): <see cref="FontFace.LoadCff"/> for the bare CFF program of a
/// PDF <c>FontFile3</c> stream (T12.28.01, FR-LYT-030), and <see cref="FontFace.Load(ReadOnlyMemory{byte}, FontLoadOptions?)"/> with
/// <see cref="FontTolerance.Embedded"/> for the subset and damaged sfnt programs of <c>FontFile2</c> and <c>FontFile3</c> (T12.28.02,
/// FR-LYT-031), both with the caller-supplied metric overrides of FR-LYT-032.
/// </summary>
/// <remarks>
/// <para>
/// A run offers the input to both loaders, whatever it starts with, because a stream in a damaged document does not say which of them
/// it is: a bare CFF program fails fast in the sfnt loader and an sfnt font fails fast in the CFF loader, and a mutation that breaks
/// the header of one kind lands in the other. The CFF table of an sfnt that loaded is then loaded as a bare program too, so that the
/// charstrings, INDEXes and DICTs that the structure-aware font mutator resizes and cuts reach the bare CFF loader. A refusal (a
/// <see cref="PowerSharpException"/>, PS1201) is an outcome, not a finding, and the library reports every repair (PS1202) to a sink that
/// passes it to the behaviour signature of the engine.
/// </para>
/// <para>
/// The metric overrides of the run come from the SHA-256 of the input, so that they are deterministic and change with every mutation:
/// no override at all for a quarter of the inputs, otherwise up to four advances by glyph ID (zero, the 16-bit and 32-bit extremes, glyph
/// IDs beyond the glyph count), an ascent and a descent (including <see cref="int.MinValue"/> and <see cref="int.MaxValue"/>) and a family
/// name (a lone surrogate, a NUL character, 300 characters). What the overrides promise is checked on every face (a finding when it does
/// not hold): the advance of a glyph that the face has, the ascender and descender, the Win ascent and descent, and the family name.
/// </para>
/// <para>
/// The seeds are what a document holds: subsets of the seed fonts that <see cref="FontSubsetter"/> writes (TrueType with retained glyph IDs, and
/// CFF, name-keyed and CID-keyed), the bare CFF programs of those subsets (<c>Type1C</c> and <c>CIDFontType0C</c>), the subsets as a PDF
/// writer leaves them without <c>cmap</c>, <c>name</c>, <c>OS/2</c> and <c>post</c>, and subsets that miss <c>head</c>, or <c>hhea</c> and
/// <c>hmtx</c>, or whose <c>glyf</c> is shorter than <c>loca</c> says.
/// </para>
/// </remarks>
internal sealed class EmbeddedProgramTarget : IFuzzTarget
{
    private static readonly Lazy<IReadOnlyList<ReadOnlyMemory<byte>>> s_seeds = new(EmbeddedProgramSeeds.Create);

    public string Name => "embedded-programs";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Font;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => s_seeds.Value;

    public IReadOnlyList<string> Dictionary { get; } =
    [
        .. FontGrammar.Dictionary,
        "\u0001\0\u0004\u0004", "\u0001\0\u0004\u0001", "\u0002\0\u0005\0", "\u001d\0\0\0\0", "\u000c\u001e", "\u000c\u0024", "\u000c\u0025", "\u000f", "\u0010", "\u0011", "\u0012", "\u0013",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        byte[] program = input.ToArray();
        var metrics = EmbeddedMetrics.FromProgram(program);
        FontLoadOptions options = new()
        {
            Tolerance = FontTolerance.Embedded,
            Metrics = metrics.Overrides,
            SourceName = "embedded-program",
            Diagnostics = new FontDiagnostics(scope.Diagnostics),
        };
        StringBuilder log = new();
        log.Append(CultureInfo.InvariantCulture, $"o{metrics.Label};");

        List<FontFace> faces = [];
        try
        {
            faces.AddRange(FontFace.Load(program, options).Take(FontProbe.MaxFaces));
        }
        catch (PowerSharpException)
        {
            log.Append("sfnt-refused;");
        }

        foreach (FontFace face in faces)
        {
            log.Append('E');
            Use(face, metrics, bare: false, log);
        }

        // The CFF table of a loaded sfnt as the bare program that a PDF would carry, then the input itself.
        List<ReadOnlyMemory<byte>> programs = [];
        if (faces.Count > 0 && faces[0].GetTable(Tag.Cff) is { IsEmpty: false } table)
        {
            programs.Add(table);
        }

        programs.Add(program);
        foreach (ReadOnlyMemory<byte> bareProgram in programs)
        {
            try
            {
                var bare = FontFace.LoadCff(bareProgram, options);
                faces.Add(bare);
                log.Append('C');
                Use(bare, metrics, bare: true, log);
            }
            catch (PowerSharpException)
            {
                log.Append("cff-refused;");
            }
        }

        return FontProbe.Result(faces, log, FontProbe.GlyphCount(faces));
    }

    // Everything that a PDF or PPTX importer does with an embedded face, and what the library promises about it.
    private static void Use(FontFace face, EmbeddedMetrics metrics, bool bare, StringBuilder log)
    {
        FontProbe.Read(face, log);
        FontProbe.Subset(face, log);
        metrics.Check(face);
        if (bare)
        {
            CheckBareLookups(face);
        }

        CheckProgramReloads(face);
    }

    // FR-LYT-030: a bare CFF face has no cmap subtable, so no code point finds a glyph; the lookups find glyphs the face has.
    private static void CheckBareLookups(FontFace face)
    {
        foreach (int codePoint in new[] { 0x20, 0x41, 0x61, 0xFFFD })
        {
            if (face.TryGetGlyph(codePoint, out _))
            {
                throw new InvalidOperationException("A bare CFF face mapped a code point although it has no cmap.");
            }
        }
    }

    // GetFontProgram is documented as the font that the face reads (FR-LYT-031), so loading it again must give the same face.
    private static void CheckProgramReloads(FontFace face)
    {
        IReadOnlyList<FontFace> again = FontFace.Load(face.GetFontProgram());
        if (again.Count == 0)
        {
            throw new InvalidOperationException("The font program of a face does not load again.");
        }

        if (again[0].GlyphCount != face.GlyphCount || again[0].UnitsPerEm != face.UnitsPerEm)
        {
            throw new InvalidOperationException("The font program of a face loads again as a face with other glyphs or units.");
        }
    }

    private static class Tag
    {
        public static readonly OpenTypeTag Cff = OpenTypeTag.Create("CFF ");
    }
}

/// <summary>
/// The caller-supplied metrics of one run (FR-LYT-032), made from the SHA-256 of the program, and the check of what a face promises about
/// them.
/// </summary>
internal sealed class EmbeddedMetrics
{
    private static readonly int[] s_advances = [0, 1, 250, 600, 1000, ushort.MaxValue, 1 << 20, int.MaxValue];

    private static readonly string?[] s_families = [null, "Embedded", "A", "\uD800", new string('x', 300), " padded ", "\u00FF\0", "\u03A3"];

    private readonly Dictionary<ushort, int> _advancesByGlyph;
    private readonly int? _ascent;
    private readonly int? _descent;
    private readonly string? _family;

    private EmbeddedMetrics(FontMetricOverrides? overrides, Dictionary<ushort, int> advances, int? ascent, int? descent, string? family, string label)
    {
        Overrides = overrides;
        _advancesByGlyph = advances;
        _ascent = ascent;
        _descent = descent;
        _family = family;
        Label = label;
    }

    /// <summary>Gets the overrides to load with, or <see langword="null"/> for none.</summary>
    public FontMetricOverrides? Overrides { get; }

    /// <summary>Gets a short text of the overrides, for the determinism digest.</summary>
    public string Label { get; }

    /// <summary>Makes the metrics of a run from its program.</summary>
    /// <param name="program">The program.</param>
    /// <returns>The metrics.</returns>
    public static EmbeddedMetrics FromProgram(ReadOnlySpan<byte> program)
    {
        Span<byte> h = stackalloc byte[SHA256.HashSizeInBytes];
        _ = SHA256.HashData(program, h);
        Dictionary<ushort, int> advances = [];
        if ((h[0] & 3) == 0)
        {
            return new EmbeddedMetrics(null, advances, null, null, null, "none");
        }

        int count = h[1] % 5;
        for (int i = 0; i < count; i++)
        {
            ushort glyph = (h[3 + (2 * i)] & 0xF0) == 0xF0 ? ushort.MaxValue : (ushort)(h[2 + (2 * i)] & 31);
            advances[glyph] = s_advances[h[3 + (2 * i)] & 7];
        }

        int? ascent = (h[12] & 7) switch
        {
            0 => null,
            1 => 800,
            2 => 0,
            3 => -100,
            4 => int.MaxValue,
            5 => int.MinValue,
            6 => BinaryPrimitives.ReadInt32BigEndian(h[13..]),
            _ => 1000,
        };
        int? descent = (h[17] & 7) switch
        {
            0 => null,
            1 => -200,
            2 => 0,
            3 => 100,
            4 => int.MinValue,
            5 => int.MaxValue,
            6 => BinaryPrimitives.ReadInt32BigEndian(h[18..]),
            _ => -1000,
        };
        string? family = s_families[h[22] & 7];
        var overrides = new FontMetricOverrides { Advances = advances.Count == 0 ? null : advances, Ascent = ascent, Descent = descent, FamilyName = family };
        string label = string.Create(CultureInfo.InvariantCulture, $"{advances.Count}/{string.Join(',', advances.Select(static p => $"{p.Key}={p.Value}"))}/{ascent}/{descent}/{family?.Length}");
        return new EmbeddedMetrics(overrides, advances, ascent, descent, family, label);
    }

    /// <summary>Checks what the overrides promise about a face that was loaded with them.</summary>
    /// <param name="face">The face.</param>
    /// <exception cref="InvalidOperationException">The face does not hold what the overrides say.</exception>
    public void Check(FontFace face)
    {
        foreach ((ushort glyph, int advance) in _advancesByGlyph)
        {
            if (glyph < face.GlyphCount && face.GetGlyphMetrics(glyph).Advance != advance)
            {
                throw new InvalidOperationException("The advance of a glyph is not the overriding advance.");
            }
        }

        FontMetrics metrics = face.Metrics;
        if (_ascent is int ascent && (metrics.Ascender != ascent || metrics.TypoAscender != ascent || metrics.WinAscent != Math.Max(ascent, 0)))
        {
            throw new InvalidOperationException("The ascent of a face is not the overriding ascent.");
        }

        // The Win descent is the distance below the baseline; the negation of int.MinValue has no 32-bit value, so that one is not judged.
        if (_descent is int descent && (metrics.Descender != descent || metrics.TypoDescender != descent || (descent != int.MinValue && metrics.WinDescent != Math.Max(-descent, 0))))
        {
            throw new InvalidOperationException("The descent of a face is not the overriding descent.");
        }

        if (_family is not null && (face.FamilyName != _family || !face.FullName.StartsWith(_family, StringComparison.Ordinal)))
        {
            throw new InvalidOperationException("The family name of a face is not the overriding family name.");
        }
    }
}

/// <summary>The seeds of the <c>embedded-programs</c> target: subsets of the seed fonts, as documents embed them, and damaged ones.</summary>
internal static class EmbeddedProgramSeeds
{
    // The tables that a seed is rebuilt from; the others of a subset (gasp aside) do not exist.
    private static readonly string[] s_tables = ["head", "hhea", "hmtx", "maxp", "cmap", "name", "OS/2", "post", "glyf", "loca", "CFF ", "cvt ", "fpgm", "prep", "gasp", "vhea", "vmtx", "VORG"];

    private static readonly FontLoadOptions s_embedded = new() { Tolerance = FontTolerance.Embedded };

    private static readonly HashSet<string> s_unwrittenByPdf = ["cmap", "name", "OS/2", "post", "VORG"];

    /// <summary>Makes the seeds.</summary>
    /// <returns>The seeds, each below the input length of the engine.</returns>
    public static IReadOnlyList<ReadOnlyMemory<byte>> Create()
    {
        // The three subsets of a PDF writer: TrueType by character code (FontFile2), CFF name-keyed (Type1C) and CFF CID-keyed (CIDFontType0C).
        var latin = new SubsetRequest(new HashSet<int> { 0x41, 0x42, 0x43 }, new HashSet<ushort> { 6 }, RetainGlyphIds: true, KeepLayoutTables: false, Names: SubsetNameTable.Minimal) { KeepGlyphNames = true };
        byte[] trueType = Subset(FontFuzzFonts.Full, latin);
        byte[] cff = Subset(FontFuzzFonts.Cff, latin);
        byte[] cidKeyed = SubsetBare(CffSeeds.CidKeyed(), new SubsetRequest(new HashSet<int>(), new HashSet<ushort> { 1, 3, 4 }, RetainGlyphIds: false, KeepLayoutTables: false));

        byte[] strippedTrueType = Rebuild(trueType, static tag => !s_unwrittenByPdf.Contains(tag));
        byte[] strippedCff = Rebuild(cff, static tag => !s_unwrittenByPdf.Contains(tag));
        return
        [
            trueType,
            strippedTrueType,
            cff,
            strippedCff,

            // Bare programs: Type1C, CIDFontType0C, a subset's CFF table, and one with a code-to-glyph supplement.
            Table(cff, "CFF "),
            Table(cidKeyed, "CFF "),
            CffSeeds.NameKeyed(),
            CffSeeds.NameKeyedWithSupplement(),

            // Damage: no head, no hhea and hmtx, a glyf shorter than loca says, and a checksum that does not match.
            Rebuild(strippedTrueType, static tag => tag != "head"),
            Rebuild(strippedTrueType, static tag => tag is not ("hhea" or "hmtx")),
            ChangeRecord(strippedTrueType, "glyf", static (_, length) => (0, length - 6)),
            ChangeRecord(strippedTrueType, "hmtx", static (checksum, length) => (checksum ^ 0x00010000u, length)),
        ];
    }

    private static byte[] Subset(byte[] font, SubsetRequest request)
    {
        return FontSubsetter.Subset(FontFace.Load(font)[0], request).FontProgram.ToArray();
    }

    private static byte[] SubsetBare(byte[] cff, SubsetRequest request)
    {
        return FontSubsetter.Subset(FontFace.LoadCff(cff), request).FontProgram.ToArray();
    }

    private static byte[] Table(byte[] font, string tag)
    {
        return FontFace.Load(font, s_embedded)[0].GetTable(OpenTypeTag.Create(tag)).ToArray();
    }

    // Writes the font again from the tables that the filter keeps, with fresh checksums.
    private static byte[] Rebuild(byte[] font, Func<string, bool> keep)
    {
        FontFace face = FontFace.Load(font, s_embedded)[0];
        List<(string Tag, byte[] Data)> tables = [];
        foreach (string tag in s_tables)
        {
            ReadOnlyMemory<byte> data = face.GetTable(OpenTypeTag.Create(tag));
            if (!data.IsEmpty && keep(tag))
            {
                tables.Add((tag, data.ToArray()));
            }
        }

        return FontFuzzFonts.Assemble(BinaryPrimitives.ReadUInt32BigEndian(font), tables);
    }

    // Changes the checksum (by xor) and the length of one table record of the directory, as damage that no table writer produces.
    private static byte[] ChangeRecord(byte[] font, string tag, Func<uint, int, (uint Xor, int Length)> change)
    {
        byte[] copy = (byte[])font.Clone();
        int count = BinaryPrimitives.ReadUInt16BigEndian(copy.AsSpan(4));
        for (int i = 0; i < count; i++)
        {
            int record = 12 + (16 * i);
            if (Encoding.ASCII.GetString(copy, record, 4) != tag)
            {
                continue;
            }

            uint checksum = BinaryPrimitives.ReadUInt32BigEndian(copy.AsSpan(record + 4));
            int length = (int)BinaryPrimitives.ReadUInt32BigEndian(copy.AsSpan(record + 12));
            (uint xor, int newLength) = change(checksum, length);
            BinaryPrimitives.WriteUInt32BigEndian(copy.AsSpan(record + 4), checksum ^ xor);
            BinaryPrimitives.WriteUInt32BigEndian(copy.AsSpan(record + 12), (uint)newLength);
        }

        return copy;
    }
}
