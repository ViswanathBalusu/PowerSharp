// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Text;
using PowerSharp.Primitives.Operations;
using PowerSharp.Text.Fonts;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The bare CFF font reader (T12.21.03, FR-LYT-435, TR-LYT-002): <see cref="FontFace.LoadCff"/> over a CFF font program as a PDF embeds it,
/// and the use of the face that reaches what the loader leaves to first use: the header, the INDEXes, the DICTs, the charset, the encoding,
/// FDSelect and the Font DICTs of a CID-keyed font, the subroutines, and the Type 2 charstring of every glyph that a probe asks for
/// (outline, width and the bounds), with the limits of <c>Font.MaxCharstringOperations</c> and of the subroutine depth.
/// </summary>
/// <remarks>
/// The seeds are name-keyed fonts with local and global subroutines, charsets of formats 0, 1 and 2, encodings of formats 0 and 1 with a
/// supplement, a CID-keyed font with an FDSelect of formats 0 and 3 and two Font DICTs, and a font whose last glyph is a plain square. The accented-character form of <c>endchar</c> (which the library reports as PS1202)
/// is a seed of the <c>cff-charstrings</c> target only. The <c>cff-charstrings</c> target mutates the charstrings alone.
/// </remarks>
internal sealed class CffTarget : IFuzzTarget
{
    private static readonly Lazy<IReadOnlyList<ReadOnlyMemory<byte>>> s_seeds = new(CreateSeeds);

    public string Name => "cff";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => s_seeds.Value;

    public IReadOnlyList<string> Dictionary { get; } =
    [
        "\u0001\0\u0004\u0004", "\u0001\0\u0004\u0001", "\u0001\0\u0004\u0002", "\u0002\0\u0005\0", "\u001d\0\0\0\0", "\u001c\0\0", "\u000c\u001e", "\u000c\u0024", "\u000c\u0025",
        "\u000f", "\u0010", "\u0011", "\u0012", "\u0013", "\0\0", "\0\u0001", "\u0001\0", "\0\0\0\u0001", "\u0003", "\u0080",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        FontDiagnostics faults = new(scope.Diagnostics);
        var face = FontFace.LoadCff(input.ToArray(), new FontLoadOptions { Diagnostics = faults });
        StringBuilder log = new();
        FontProbe.Read(face, log);
        FontProbe.Subset(face, log);
        return FontProbe.Result([face], log, face.GlyphCount);
    }

    private static IReadOnlyList<ReadOnlyMemory<byte>> CreateSeeds()
    {
        return
        [
            CffSeeds.NameKeyed(),
            CffSeeds.NameKeyedWithRanges(),
            CffSeeds.CidKeyed(),
            CffSeeds.NameKeyedWithSupplement(),
        ];
    }
}

/// <summary>
/// The Type 2 charstrings of CFF (T12.21.03): the operators, the hints and masks, the subroutines, flex, arithmetic and storage, and the
/// recursion of subroutines. A fuzz input is split into glyph charstrings, local subroutines and global subroutines (see
/// <see cref="CffCharstringsLayout"/>) that the target puts into a valid CFF font, so that every mutation changes a charstring and none
/// breaks the INDEX structure around it.
/// </summary>
internal sealed class CffCharstringsTarget : IFuzzTarget
{
    private static readonly Lazy<IReadOnlyList<ReadOnlyMemory<byte>>> s_seeds = new(CreateSeeds);

    public string Name => "cff-charstrings";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => s_seeds.Value;

    public IReadOnlyList<string> Dictionary { get; } =
    [
        "\u0001", "\u0003", "\u0004", "\u0005", "\u0006", "\u0007", "\u0008", "\u000a", "\u000b", "\u000e", "\u0012", "\u0013", "\u0014", "\u0015", "\u0016", "\u0017", "\u0018",
        "\u0019", "\u001a", "\u001b", "\u001c", "\u001d", "\u001e", "\u001f", "\u000c\u0003", "\u000c\u000a", "\u000c\u0012", "\u000c\u0014", "\u000c\u0015", "\u000c\u0016",
        "\u000c\u001e", "\u000c\u0022", "\u000c\u0023", "\u000c\u0024", "\u000c\u0025", "\u00ff", "\u008b\u00fb",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        FontDiagnostics faults = new(scope.Diagnostics);
        var face = FontFace.LoadCff(CffCharstringsLayout.Build(input), new FontLoadOptions { Diagnostics = faults });
        StringBuilder log = new();
        FontProbe.Read(face, log);
        return FontProbe.Result([face], log, face.GlyphCount);
    }

    private static IReadOnlyList<ReadOnlyMemory<byte>> CreateSeeds()
    {
        return
        [
            // Outlines: lines and every curve operator, with a width in front of the first operator.
            CffCharstringsLayout.Pack(
                ["50 100 0 rmoveto 200 700 rlineto 200 -700 rlineto endchar", "100 0 rmoveto 100 200 100 100 100 -100 rrcurveto -300 hlineto endchar", "0 0 rmoveto 10 20 1 2 3 4 5 6 rlinecurve 10 20 30 40 hvcurveto endchar", "0 0 rmoveto 50 100 100 100 hhcurveto 50 100 100 100 vvcurveto 10 20 30 40 vhcurveto endchar"],
                [],
                []),

            // Hints: stem hints, a hint mask and a counter mask.
            CffCharstringsLayout.Pack(
                ["0 20 hstemhm 10 20 vstemhm hintmask 0xC0 100 0 rmoveto 300 hlineto 600 vlineto -300 hlineto endchar", "10 20 hstem 30 40 vstem 50 60 hstemhm cntrmask 0x80 0 0 rmoveto 10 hlineto 10 vlineto endchar"],
                [],
                []),

            // Subroutines: a local and a global one, called through their biased numbers.
            CffCharstringsLayout.Pack(
                ["-107 callsubr 100 hlineto endchar", "-107 callgsubr endchar", "-107 callsubr -106 callsubr endchar"],
                ["50 0 rmoveto 400 vlineto return", "10 20 rlineto return"],
                ["30 0 rmoveto 100 hlineto 100 vlineto -100 hlineto return"]),

            // Flex, with every flex operator.
            CffCharstringsLayout.Pack(
                ["0 0 rmoveto 50 0 50 50 50 0 50 0 50 -50 50 0 50 flex endchar", "0 0 rmoveto 50 50 50 0 50 50 50 -50 50 hflex endchar", "0 0 rmoveto 50 0 50 50 50 -50 50 50 50 -50 50 hflex1 endchar", "0 0 rmoveto 50 0 50 50 50 0 50 0 50 -50 50 0 50 flex1 endchar"],
                [],
                []),

            // Arithmetic and storage: the operators of the stack machine.
            CffCharstringsLayout.Pack(
                ["300 500 rmoveto 10 20 add 30 10 sub mul 100 div 40 hlineto 60 vlineto -40 hlineto endchar", "1 2 and 3 or not 4 abs neg 5 sqrt dup exch drop 0 put 0 get 2 1 eq 7 8 1 2 ifelse random drop 1 2 3 3 1 roll 0 index drop drop drop drop endchar"],
                [],
                []),

            // Recursion: a subroutine that calls itself, and one that calls itself twice (exponential work up to the depth limit).
            CffCharstringsLayout.Pack(
                ["-107 callsubr endchar", "-106 callsubr endchar", "-107 callgsubr endchar"],
                ["-107 callsubr return", "-106 callsubr -106 callsubr return"],
                ["-107 callgsubr -107 callgsubr return"]),

            // The deprecated accented-character form of endchar, and widths that need more than the default.
            CffCharstringsLayout.Pack(["300 500 65 194 endchar", "-100 endchar", "1000 100 100 rmoveto 100 hlineto endchar", "0 0 0 0 0 endchar"], [], []),
        ];
    }
}

/// <summary>
/// The input of the <c>cff-charstrings</c> target: three bytes that give the number of glyphs (1 to 8 beside <c>.notdef</c>), of local
/// subroutines (0 to 7) and of global subroutines (0 to 7) in their low three bits, one length byte for each charstring in that order,
/// then the bytes of the charstrings one after the other. A length that goes beyond the input is cut; entries that the input has no
/// bytes for are empty. <see cref="Build"/> puts them into a name-keyed CFF font.
/// </summary>
internal static class CffCharstringsLayout
{
    private const int HeaderLength = 3;

    /// <summary>Makes a CFF font from an input in this layout.</summary>
    /// <param name="input">The input.</param>
    /// <returns>The CFF font program.</returns>
    public static byte[] Build(ReadOnlySpan<byte> input)
    {
        int glyphs = 1 + (Byte(input, 0) & 7);
        int locals = Byte(input, 1) & 7;
        int globals = Byte(input, 2) & 7;
        int entries = glyphs + locals + globals;
        int position = HeaderLength + entries;

        CffSeedBuilder builder = new();
        builder.Glyphs.Add(Type2.Compile("endchar"));
        for (int i = 0; i < entries; i++)
        {
            int length = Math.Min(Byte(input, HeaderLength + i), Math.Max(0, input.Length - position));
            byte[] charstring = length > 0 ? input.Slice(position, length).ToArray() : [];
            position += length;
            List<byte[]> target = i < glyphs ? builder.Glyphs : i < glyphs + locals ? builder.LocalSubrs : builder.GlobalSubrs;
            target.Add(charstring);
        }

        return builder.Build();
    }

    /// <summary>Makes an input in this layout from programs.</summary>
    /// <param name="glyphs">The programs of the glyphs (1 to 8).</param>
    /// <param name="locals">The programs of the local subroutines (0 to 7).</param>
    /// <param name="globals">The programs of the global subroutines (0 to 7).</param>
    /// <returns>The input.</returns>
    public static byte[] Pack(string[] glyphs, string[] locals, string[] globals)
    {
        byte[][] charstrings = [.. glyphs.Concat(locals).Concat(globals).Select(Type2.Compile)];
        FontBytes input = new();
        input.U8(glyphs.Length - 1, locals.Length, globals.Length);
        foreach (byte[] charstring in charstrings)
        {
            input.U8(charstring.Length);
        }

        foreach (byte[] charstring in charstrings)
        {
            input.Bytes(charstring);
        }

        return input.ToArray();
    }

    private static int Byte(ReadOnlySpan<byte> input, int index)
    {
        return index < input.Length ? input[index] : 0;
    }
}

/// <summary>The bare CFF fonts that seed the <c>cff</c> target.</summary>
internal static class CffSeeds
{
    private static readonly string[] s_programs =
    [
        "endchar",
        "50 100 0 rmoveto 200 700 rlineto 200 -700 rlineto endchar",
        "0 20 hstemhm 10 20 vstemhm hintmask 0xC0 100 0 rmoveto 300 hlineto 600 vlineto -300 hlineto endchar",
        "100 0 rmoveto 100 200 100 100 100 -100 rrcurveto -300 hlineto endchar",
        "-107 callsubr 100 hlineto endchar",
        "-107 callgsubr endchar",
        "0 0 rmoveto 100 hlineto 100 vlineto -100 hlineto endchar",
    ];

    /// <summary>Gets a name-keyed font with local and global subroutines, charset format 0 and encoding format 0.</summary>
    /// <returns>The font.</returns>
    public static byte[] NameKeyed()
    {
        CffSeedBuilder builder = Programs();
        builder.Charset = CffSeedBuilder.Charset0(34, 35, 36, 71, 74, 1);
        builder.Encoding = CffSeedBuilder.Encoding0(65, 66, 67, 102, 105, 32);
        return builder.Build();
    }

    /// <summary>Gets a name-keyed font whose custom strings name glyphs, with charset format 1 and the predefined encoding.</summary>
    /// <returns>The font.</returns>
    public static byte[] NameKeyedWithRanges()
    {
        CffSeedBuilder builder = Programs();
        builder.Strings.AddRange(["alpha", "beta"]);
        builder.Charset = CffSeedBuilder.Charset1((34, 2), (391, 1), (1, 0));
        return builder.Build();
    }

    /// <summary>Gets a name-keyed font with an encoding of format 0 that has a supplement for a glyph that is already encoded.</summary>
    /// <returns>The font.</returns>
    public static byte[] NameKeyedWithSupplement()
    {
        CffSeedBuilder builder = Programs();
        builder.Strings.Add("alpha");
        builder.Charset = CffSeedBuilder.Charset0(34, 35, 36, 391, 1, 2);

        // Format 0 with the supplement bit: three codes, then one supplement of code 97 for the glyph with SID 391.
        builder.Encoding = [0x80, 3, 65, 66, 67, 1, 97, 0x01, 0x87];
        return builder.Build();
    }

    /// <summary>Gets a CID-keyed font with two Font DICTs and an FDSelect of format 3.</summary>
    /// <returns>The font.</returns>
    public static byte[] CidKeyed()
    {
        CffSeedBuilder builder = Programs();
        builder.Strings.AddRange(["Adobe", "Identity"]);
        builder.Charset = CffSeedBuilder.Charset1((1, 5));
        builder.FontDicts =
        [
            (500, 600, [Type2.Compile("50 0 rmoveto 400 vlineto return")]),
            (400, 500, [Type2.Compile("50 0 rmoveto 400 vlineto return")]),
        ];
        builder.FdSelect = CffSeedBuilder.FdSelect3(builder.Glyphs.Count, (0, 0), (3, 1));
        return builder.Build();
    }

    private static CffSeedBuilder Programs()
    {
        CffSeedBuilder builder = new();
        foreach (string program in s_programs)
        {
            builder.Glyphs.Add(Type2.Compile(program));
        }

        builder.LocalSubrs.Add(Type2.Compile("50 0 rmoveto 400 vlineto return"));
        builder.GlobalSubrs.Add(Type2.Compile("30 0 rmoveto 100 hlineto 100 vlineto -100 hlineto return"));
        return builder;
    }
}
