// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Primitives.Operations;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Fuzz.Targets;

/// <summary>The tokens of the font targets: table tags, sfnt versions and the small numbers that fonts are full of.</summary>
internal static class FontGrammar
{
    public static IReadOnlyList<string> Dictionary { get; } =
    [
        "\0\u0001\0\0", "OTTO", "ttcf", "true", "typ1", "wOFF", "wOF2", "\u0001\0\0\0", "\0\0\0\0", "ÿÿÿÿ", "\0\u0001", "\0\u0002", "\0\u0003", "ÿÿ", "\u0080\0",
        "cmap", "head", "hhea", "hmtx", "maxp", "name", "OS/2", "post", "glyf", "loca", "CFF ", "CFF2", "GDEF", "GSUB", "GPOS", "kern",
        "vhea", "vmtx", "VORG", "BASE", "MATH", "COLR", "CPAL", "SVG ", "CBDT", "CBLC", "sbix", "fvar", "gvar", "DFLT", "latn", "arab",
        "liga", "ccmp", "calt", "init", "medi", "fina", "mark", "mkmk", "curs", "vert", "locl", "TRK ",
    ];
}

/// <summary>
/// The sfnt font reader (T12.21.03, FR-LYT-435, TR-LYT-002): <see cref="FontFace.Load(ReadOnlyMemory{byte}, FontLoadOptions?)"/> over the
/// table directory of a font or collection and, through the public members of the faces, every table that the faces read: <c>head</c>,
/// <c>maxp</c>, <c>hhea</c>, <c>OS/2</c>, <c>post</c>, <c>name</c> and <c>cmap</c> (formats 0 to 14) when a face opens, <c>hmtx</c>,
/// <c>glyf</c> and <c>loca</c> with composite glyphs, the CFF charstrings, <c>vhea</c>, <c>vmtx</c> and <c>VORG</c> when a probe asks for
/// metrics and outlines, the raw table bytes, the font program, and the subsetter, which reads <c>GDEF</c>, <c>GSUB</c>, <c>GPOS</c> and
/// <c>kern</c> and writes a new font. The font is loaded again with the tolerance for embedded programs (FR-LYT-031), which defaults
/// missing tables.
/// </summary>
/// <remarks>
/// <para>
/// The seeds are small fonts written by <see cref="FontFuzzFonts"/>: a TrueType font with every table, one with the legacy
/// <c>kern</c> table, one with <c>COLR</c> version 1 and a cyclic paint graph, a CFF font, a CFF2 font, a bitmap-only font and a
/// collection. The structure-aware mutator for fonts (<see cref="FuzzInputFormat.Font"/>) mutates the table directory and the fields
/// of the small tables; the shaping targets mutate the layout tables themselves.
/// </para>
/// <para>
/// A run ends in an outcome, not a finding, when the font is refused (PS1201: no face, or a <c>PowerSharpException</c>), and the library
/// reports every repair of a damaged table (PS1202) to a sink that discards it. The <c>COLR</c> and <c>CPAL</c> tables, <c>CFF2</c>
/// charstrings, <c>BASE</c> and <c>MATH</c> have no reader yet (the colour paint graphs are FR-LYT-431, M3), so they take part only as
/// table bytes and in the directory; the seeds already hold them so that a campaign starts from valid ones when the readers arrive.
/// </para>
/// </remarks>
internal sealed class SfntTarget : IFuzzTarget
{
    private static readonly Lazy<IReadOnlyList<ReadOnlyMemory<byte>>> s_seeds = new(CreateSeeds);

    public string Name => "sfnt";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Font;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => s_seeds.Value;

    public IReadOnlyList<string> Dictionary => FontGrammar.Dictionary;

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        StringBuilder log = new();
        FontDiagnostics faults = new(scope.Diagnostics);
        IReadOnlyList<FontFace> faces = FontProbe.Load(input, faults);
        foreach (FontFace face in faces)
        {
            FontProbe.Read(face, log);
            FontProbe.Subset(face, log);
        }

        // The tolerance for embedded programs defaults what is missing; one face is enough to reach that path.
        foreach (FontFace face in FontProbe.Load(input, faults, FontTolerance.Embedded).Take(1))
        {
            log.Append('E');
            FontProbe.Read(face, log);
        }

        return FontProbe.Result(faces, log, FontProbe.GlyphCount(faces));
    }

    private static IReadOnlyList<ReadOnlyMemory<byte>> CreateSeeds()
    {
        return
        [
            FontFuzzFonts.Full,
            FontFuzzFonts.LegacyKern,
            FontFuzzFonts.Color,
            FontFuzzFonts.Cff,
            FontFuzzFonts.Cff2,
            FontFuzzFonts.BitmapOnly,
            FontFuzzFonts.Collection,
            FontFuzzFonts.Minimal,
        ];
    }
}
