// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Text;
using PowerSharp.Primitives.Operations;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The OpenType layout tables applied (T12.21.03, FR-LYT-435, TR-LYT-002): a font is loaded and a battery of texts is shaped with it
/// (<see cref="FontProbe.Shape"/>), which reads <c>GDEF</c>, <c>GSUB</c>, <c>GPOS</c> and <c>kern</c> and applies every lookup type: single,
/// multiple, alternate and ligature substitution, contexts and chained contexts, reverse chaining, extension lookups, single and pair
/// adjustment, cursive, mark-to-base, mark-to-ligature and mark-to-mark attachment, with the lookup flags, mark filtering sets and the
/// limits <c>Shaping.MaxNestingLevel</c>, <c>Shaping.MaxOperationsFactor</c> and <c>Shaping.MaxBufferFactor</c>. The texts cover Latin with
/// ligatures and kerning, combining marks, composites, Arabic joining, vertical text, variation selectors and default-ignorable characters;
/// each is shaped as an item of its own and as the middle of a longer context.
/// </summary>
/// <remarks>
/// The input is a whole font, mutated by the structure-aware font mutator. The <c>shaping-layout</c> target mutates the layout tables
/// themselves.
/// </remarks>
internal sealed class ShapingTarget : IFuzzTarget
{
    private static readonly Lazy<IReadOnlyList<ReadOnlyMemory<byte>>> s_seeds = new(static () => [FontFuzzFonts.Full, FontFuzzFonts.LegacyKern, FontFuzzFonts.Cff, FontFuzzFonts.Collection, FontFuzzFonts.Minimal]);

    public string Name => "shaping";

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
        int shaped = 0;
        foreach (FontFace face in faces)
        {
            shaped += FontProbe.Shape(face, log);
        }

        return FontProbe.Result(faces, log, shaped);
    }
}

/// <summary>
/// The layout tables of a font, without the font around them: the input is a <c>GSUB</c> table, a <c>GPOS</c> table and a <c>GDEF</c>
/// table (see <see cref="ShapingLayoutInput"/>) that the target puts into a valid font with outlines, <c>cmap</c> and metrics before it
/// shapes the battery of texts, so every mutation changes a lookup, a coverage, a class definition or an offset of the layout structures
/// and none breaks the table directory.
/// </summary>
internal sealed class ShapingLayoutTarget : IFuzzTarget
{
    private static readonly Lazy<IReadOnlyList<ReadOnlyMemory<byte>>> s_seeds = new(CreateSeeds);

    public string Name => "shaping-layout";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => s_seeds.Value;

    public IReadOnlyList<string> Dictionary { get; } =
    [
        "\0\u0001\0\0", "\0\u0001\0\u0001", "\0\u0001\0\u0002", "\0\u0001\0\u0003", "\0\u0001", "\0\u0002", "\0\u0003", "\0\u0004", "\0\u0005", "\0\u0006", "\0\u0007", "\0\u0008", "\0\u0009",
        "\0\0", "ÿÿ", "\u0080\0", "\0\u0010", "\0\u0008", "DFLT", "latn", "arab", "dflt", "TRK ", "liga", "kern", "mark", "mkmk", "calt", "ccmp", "init", "medi", "fina", "curs", "vert",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        StringBuilder log = new();
        FontDiagnostics faults = new(scope.Diagnostics);
        IReadOnlyList<FontFace> faces = FontProbe.Load(ShapingLayoutInput.Build(input), faults);
        int shaped = 0;
        foreach (FontFace face in faces)
        {
            shaped += FontProbe.Shape(face, log);
        }

        return FontProbe.Result(faces, log, shaped);
    }

    private static IReadOnlyList<ReadOnlyMemory<byte>> CreateSeeds()
    {
        return
        [
            ShapingLayoutInput.Pack(FontFuzzFonts.Gsub(), FontFuzzFonts.Gpos(), FontFuzzFonts.Gdef()),

            // GSUB alone, and GPOS with the GDEF that its mark lookups need.
            ShapingLayoutInput.Pack(FontFuzzFonts.Gsub(), [], []),
            ShapingLayoutInput.Pack([], FontFuzzFonts.Gpos(), FontFuzzFonts.Gdef()),

            // The legacy kern table has no GPOS to give way to.
            ShapingLayoutInput.Pack([], [], FontFuzzFonts.Gdef()),
        ];
    }
}

/// <summary>
/// The input of the <c>shaping-layout</c> target: a 16-bit big-endian length and that many bytes of a <c>GSUB</c> table, the same for
/// <c>GPOS</c>, then the bytes of a <c>GDEF</c> table. A length that goes beyond the input is cut; a table of no bytes is left out of the
/// font. <see cref="Build"/> adds them to the tables of <see cref="FontFuzzFonts.Base"/>, which has the glyphs, the <c>cmap</c> and the vertical
/// metrics of the battery.
/// </summary>
internal static class ShapingLayoutInput
{
    private static readonly Lazy<IReadOnlyList<(string Tag, byte[] Data)>> s_base = new(static () => [.. FontFuzzFonts.Base(), ("kern", FontFuzzFonts.Kern())]);

    /// <summary>Makes a font from an input in this layout.</summary>
    /// <param name="input">The input.</param>
    /// <returns>The font.</returns>
    public static byte[] Build(ReadOnlySpan<byte> input)
    {
        List<(string Tag, byte[] Data)> tables = [.. s_base.Value];
        ReadOnlySpan<byte> rest = input;
        AddTable(tables, "GSUB", Take(ref rest));
        AddTable(tables, "GPOS", Take(ref rest));
        AddTable(tables, "GDEF", rest);
        return FontFuzzFonts.Assemble(0x00010000, tables);
    }

    /// <summary>Makes an input in this layout from the three tables.</summary>
    /// <param name="gsub">The <c>GSUB</c> table, possibly empty.</param>
    /// <param name="gpos">The <c>GPOS</c> table, possibly empty.</param>
    /// <param name="gdef">The <c>GDEF</c> table, possibly empty.</param>
    /// <returns>The input.</returns>
    public static byte[] Pack(byte[] gsub, byte[] gpos, byte[] gdef)
    {
        return new FontBytes().U16(gsub.Length).Bytes(gsub).U16(gpos.Length).Bytes(gpos).Bytes(gdef).ToArray();
    }

    private static void AddTable(List<(string Tag, byte[] Data)> tables, string tag, ReadOnlySpan<byte> data)
    {
        if (!data.IsEmpty)
        {
            tables.Add((tag, data.ToArray()));
        }
    }

    private static ReadOnlySpan<byte> Take(ref ReadOnlySpan<byte> rest)
    {
        if (rest.Length < 2)
        {
            rest = default;
            return default;
        }

        int length = Math.Min(BinaryPrimitives.ReadUInt16BigEndian(rest), rest.Length - 2);
        ReadOnlySpan<byte> table = rest.Slice(2, length);
        rest = rest[(2 + length)..];
        return table;
    }
}
