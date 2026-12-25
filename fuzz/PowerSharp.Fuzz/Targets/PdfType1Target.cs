// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Text;
using PowerSharp.Formats;
using PowerSharp.Import.Pdf;
using PowerSharp.Import.Pdf.Fonts;
using PowerSharp.Import.Pdf.Fonts.Type1;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The Type 1 font programs of PDF files (<see cref="Type1Parser"/>, <see cref="Type1Charstrings"/> and <see cref="Type1Converter"/>; T31.11.05, T31.11.06, spec
/// 31 FR-IMP-187 and FR-IMP-188, TR-IMP-010).
/// </summary>
/// <remarks>
/// The input is read as it is, and once more with everything after <c>eexec</c> encrypted: a change of an encrypted byte would garble all that follows it, so
/// the seeds are plain text, with charstrings that are not encrypted either (a <c>lenIV</c> of -1). A run fails when a program cannot be loaded by the font
/// engine after its conversion, or when that loses glyphs.
/// </remarks>
internal sealed class PdfType1Target : IFuzzTarget
{
    private const string Start = "%!PS-AdobeFont-1.0: A\n/FontName /A def /Encoding 256 array 0 1 255 {1 index exch /.notdef put} for dup 65 /A put readonly def /FontMatrix [0.001 0 0 0.001 0 0] def\n";

    public string Name => "pdf-type1";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Bytes;

    // hsbw, lines, a flex through the subroutines, seac, div and a curve.
    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds { get; } =
    [
        Seed(
            "/Encoding StandardEncoding def currentfile eexec dup /Private 8 dict dup begin /lenIV -1 def /Subrs 1 array dup 0 1 RD \u000B NP ND 2 index /CharStrings 3 dict dup begin "
                + "/.notdef 3 RD \u008B\u008B\u000D ND /A 11 RD \u008B\u00F8\u0088\u000D\u00EF\u0006\u00EF\u0007\u008B\u000A\u0009 ND /B 10 RD \u008B\u008B\u000D\u008C\u008D\u008E\u008F\u0090\u0091\u0008 ND end"),
        Seed(
            "currentfile eexec /lenIV -1 def /Subrs 3 array dup 0 8 RD \u008E\u008B\u000C\u0010\u000C\u0011\u000C\u0011 NP dup 1 5 RD \u008B\u008C\u000C\u0010\u000B NP dup 2 5 RD \u008B\u008D\u000C\u0010\u000B NP ND "
                + "/CharStrings 2 dict dup begin /A 9 RD \u008B\u008B\u000D\u008C\u000A\u0095\u0095\u0015\u000E ND /Aacute 10 RD \u008B\u008B\u000D\u008B\u008B\u008B\u00CC\u00CC\u000C\u0006 ND end"),
        Seed("currentfile eexec 0123456789abcdef"),
    ];

    public IReadOnlyList<string> Dictionary { get; } =
    [
        "eexec", "/Subrs", "/CharStrings", "/lenIV", "/Encoding", "/FontMatrix", "/WeightVector", "StandardEncoding", " RD ", " ND", "dup ", "array", "def", "\u0080\u0001", "\u0080\u0002",
        "\u000C\u0006", "\u000C\u0007", "\u000C\u000C", "\u000C\u0010", "\u000C\u0011", "\u000C\u0021", "\u000A", "\u000B", "\u000D", "\u000E", "\u0015", "\u00FF\u007F\u00FF\u00FF\u00FF",
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        var guard = new LimitGuard(scope) { Aggregator = new ImportDiagnosticAggregator(scope.Diagnostics, Name) };
        string raw = Load(input.ToArray(), guard);
        string encrypted = TryEncrypt(input, out byte[]? font) ? Load(font, guard) : string.Empty;

        return new FuzzRunResult(1, $"{TextInput.Ok}{(raw.Length > 0 ? "-raw" : string.Empty)}{(encrypted.Length > 0 ? "-encrypted" : string.Empty)}", $"{raw}/{encrypted}");
    }

    /// <summary>Encrypts what follows the operator <c>eexec</c>, as a font program has it; a change of plain text keeps its meaning then.</summary>
    /// <param name="program">The font program with a plain private part.</param>
    /// <param name="font">The font program.</param>
    /// <returns><see langword="false"/> when the input has no such operator.</returns>
    internal static bool TryEncrypt(ReadOnlySpan<byte> program, [NotNullWhen(true)] out byte[]? font)
    {
        int start = program.IndexOf("eexec"u8) + 6;
        font = start >= 6 && start <= program.Length ? [.. program[..start], .. Encrypt(program[start..])] : null;
        return font is not null;
    }

    private static string Load(byte[] data, LimitGuard guard)
    {
        Type1Program? program = Type1Parser.Parse(data, guard);
        if (program is null)
        {
            return string.Empty;
        }

        EmbeddedProgram font = EmbeddedPrograms.Parse(Type1Converter.ToCff(program, guard), guard)
            ?? throw new InvalidOperationException("The converted font program cannot be loaded.");
        int glyphs = program.GlyphNames.Count + (program.Charstrings.ContainsKey(".notdef") ? 0 : 1);
        if (font.Face.GlyphCount != glyphs)
        {
            throw new InvalidOperationException("The converted font program has another number of glyphs.");
        }

        int verbs = 0;
        for (int glyph = 0; glyph < glyphs; glyph++)
        {
            verbs += ((PowerSharp.Graphics.Text.IFontFaceRef)font.Face).GetOutline((uint)glyph).Verbs.Length;
        }

        return string.Create(CultureInfo.InvariantCulture, $"{program.FontName} {glyphs} {verbs}");
    }

    private static byte[] Seed(string text)
    {
        return Encoding.Latin1.GetBytes(Start + text);
    }

    // Adobe Type 1 Font Format, section 7.1, with zeros as the four random bytes.
    private static byte[] Encrypt(ReadOnlySpan<byte> plain)
    {
        byte[] cipher = new byte[plain.Length + 4];
        ushort key = Eexec.FileKey;
        for (int i = 0; i < cipher.Length; i++)
        {
            cipher[i] = (byte)((i < 4 ? 0 : plain[i - 4]) ^ (key >> 8));
            key = unchecked((ushort)(((cipher[i] + key) * 52845) + 22719));
        }

        return cipher;
    }
}
