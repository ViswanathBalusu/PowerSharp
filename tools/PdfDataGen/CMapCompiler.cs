using System.Globalization;
using System.Text;

/// <summary>One mapping of a CMap: the codes of <paramref name="Length"/> bytes from <paramref name="Low"/> to <paramref name="High"/>.</summary>
/// <param name="Length">The number of bytes of the codes.</param>
/// <param name="Low">The first code.</param>
/// <param name="High">The last code.</param>
/// <param name="Value">The CID of the first code, or the code point it stands for; the following codes have the following values.</param>
/// <param name="Text">The code points of the only code when there is more than one, otherwise <see langword="null"/>.</param>
internal sealed record CMapEntry(int Length, uint Low, uint High, uint Value, uint[]? Text = null);

/// <summary>One CMap file, read.</summary>
internal sealed class CMapSource
{
    public required string Name { get; init; }

    public string? Parent { get; set; }

    public bool IsVertical { get; set; }

    public List<(int Length, uint Low, uint High)> Codespaces { get; } = [];

    public List<CMapEntry> Cids { get; private set; } = [];

    public List<CMapEntry> Notdefs { get; private set; } = [];

    public List<CMapEntry> Texts { get; private set; } = [];

    /// <summary>Sorts the mappings, joins those that continue each other, and rejects overlaps, which the files of Adobe do not have.</summary>
    public void Pack()
    {
        Cids = Pack(Cids, 1);
        Notdefs = Pack(Notdefs, 0);
        Texts = Pack(Texts, 1);
    }

    private List<CMapEntry> Pack(List<CMapEntry> entries, uint step)
    {
        List<CMapEntry> packed = [];
        foreach (CMapEntry entry in entries.OrderBy(e => e.Length).ThenBy(e => e.Low))
        {
            if (packed.Count > 0 && packed[^1] is { } last && last.Length == entry.Length)
            {
                if (entry.Low <= last.High)
                {
                    throw new InvalidDataException(string.Create(CultureInfo.InvariantCulture, $"{Name}: the ranges at {last.Low:x} and {entry.Low:x} overlap"));
                }

                if (last.High + 1 == entry.Low && last.Text is null && entry.Text is null && last.Value + ((last.High - last.Low + 1) * step) == entry.Value)
                {
                    packed[^1] = last with { High = entry.High };
                    continue;
                }
            }

            packed.Add(entry);
        }

        return packed;
    }
}

/// <summary>
/// Compiles the CMap files of Adobe (Technical Note #5014) into the compact archive that <c>Fonts/Cid/PredefinedCMaps.cs</c> reads (T31.12.03,
/// FR-IMP-194, FR-IMP-198). The reader here is independent of the CMap parser of the library, whose tests compare the two.
/// </summary>
/// <remarks>
/// <para>
/// All integers are base-128 varints, low group first; "signed" is zigzag. The archive: the bytes <c>PSCM</c>, the format version (1), the number of
/// CMaps, then per CMap in ordinal order its name (length, ASCII bytes), its flags (bit 0: vertical, bit 1: the values are text), the index of the CMap it is based on plus one (0
/// for none) and the length of its data; then the data of every CMap in the same order.
/// </para>
/// <para>
/// The data: the number of codespace ranges, each as its code length and the bytes of its first and last code; then the CID ranges, the notdef ranges and
/// the text ranges. A group of ranges is, for the code lengths 1 to 4, the number of ranges and per range the distance of its first code from the end of the
/// one before, its last code minus its first, and its value. A value of a CID or notdef range is the signed difference from the value that would continue the
/// range before; the value of a text range is that difference times two, or the number of code points times two plus one, followed by the code points.
/// </para>
/// </remarks>
internal static class CMapCompiler
{
    private const byte FormatVersion = 1;

    /// <summary>Reads one CMap file.</summary>
    /// <param name="name">The name of the CMap.</param>
    /// <param name="content">The content of the file.</param>
    /// <returns>The CMap.</returns>
    public static CMapSource Read(string name, string content)
    {
        var source = new CMapSource { Name = name };
        string[] words = [.. Words(content)];
        for (int i = 0; i < words.Length; i++)
        {
            switch (words[i])
            {
                case "usecmap":
                    source.Parent = words[i - 1][1..];
                    break;
                case "/CMapName" when words[i + 1][1..] != name:
                    throw new InvalidDataException(name + ": the file defines " + words[i + 1]);
                case "/WMode":
                    source.IsVertical = words[i + 1] == "1";
                    break;
                case "begincodespacerange":
                    for (i++; words[i] != "endcodespacerange"; i += 2)
                    {
                        source.Codespaces.Add((CodeLength(words[i]), Code(words[i]), Code(words[i + 1])));
                    }

                    break;
                case "begincidrange" or "beginnotdefrange":
                    List<CMapEntry> ranges = words[i] == "begincidrange" ? source.Cids : source.Notdefs;
                    for (i++; words[i][0] == '<'; i += 3)
                    {
                        ranges.Add(new CMapEntry(CodeLength(words[i]), Code(words[i]), Code(words[i + 1]), uint.Parse(words[i + 2], CultureInfo.InvariantCulture)));
                    }

                    break;
                case "begincidchar" or "beginnotdefchar":
                    List<CMapEntry> singles = words[i] == "begincidchar" ? source.Cids : source.Notdefs;
                    for (i++; words[i][0] == '<'; i += 2)
                    {
                        singles.Add(new CMapEntry(CodeLength(words[i]), Code(words[i]), Code(words[i]), uint.Parse(words[i + 1], CultureInfo.InvariantCulture)));
                    }

                    break;
                case "beginbfchar":
                    for (i++; words[i][0] == '<'; i += 2)
                    {
                        AddText(source, words[i], words[i], words[i + 1]);
                    }

                    break;
                case "beginbfrange":
                    for (i++; words[i][0] == '<'; i += 3)
                    {
                        AddText(source, words[i], words[i + 1], words[i + 2]);
                    }

                    break;
                default:
                    break;
            }
        }

        source.Pack();
        return source;
    }

    /// <summary>Writes the archive.</summary>
    /// <param name="sources">The CMaps; the parent of each must be one of them.</param>
    /// <returns>The bytes.</returns>
    public static byte[] Write(IEnumerable<CMapSource> sources)
    {
        CMapSource[] sorted = [.. sources.OrderBy(s => s.Name, StringComparer.Ordinal)];
        List<byte> output = [.. "PSCM"u8, FormatVersion];
        Varint(output, (uint)sorted.Length);
        List<byte[]> data = [];
        foreach (CMapSource source in sorted)
        {
            int parent = source.Parent is null ? -1 : Array.FindIndex(sorted, s => s.Name == source.Parent);
            if (source.Parent is not null && parent < 0)
            {
                throw new InvalidDataException(source.Name + " uses " + source.Parent + ", which is not in the archive");
            }

            byte[] body = WriteBody(source);
            data.Add(body);
            Varint(output, (uint)source.Name.Length);
            output.AddRange(Encoding.ASCII.GetBytes(source.Name));
            Varint(output, (source.IsVertical ? 1u : 0u) | (source.Texts.Count > 0 ? 2u : 0u));
            Varint(output, (uint)(parent + 1));
            Varint(output, (uint)body.Length);
        }

        foreach (byte[] body in data)
        {
            output.AddRange(body);
        }

        return [.. output];
    }

    private static byte[] WriteBody(CMapSource source)
    {
        List<byte> output = [];
        Varint(output, (uint)source.Codespaces.Count);
        foreach ((int length, uint low, uint high) in source.Codespaces)
        {
            output.Add((byte)length);
            foreach (uint code in new[] { low, high })
            {
                for (int shift = (length - 1) * 8; shift >= 0; shift -= 8)
                {
                    output.Add((byte)(code >> shift));
                }
            }
        }

        WriteRanges(output, source.Cids, 1, isText: false);
        WriteRanges(output, source.Notdefs, 0, isText: false);
        WriteRanges(output, source.Texts, 1, isText: true);
        return [.. output];
    }

    private static void WriteRanges(List<byte> output, List<CMapEntry> entries, uint step, bool isText)
    {
        for (int length = 1; length <= 4; length++)
        {
            CMapEntry[] group = [.. entries.Where(e => e.Length == length)];
            Varint(output, (uint)group.Length);
            uint next = 0;
            uint expected = 0;
            foreach (CMapEntry entry in group)
            {
                Varint(output, entry.Low - next);
                Varint(output, entry.High - entry.Low);
                next = entry.High + 1;
                if (entry.Text is { } text)
                {
                    Varint(output, ((uint)text.Length << 1) | 1);
                    foreach (uint codePoint in text)
                    {
                        Varint(output, codePoint);
                    }

                    continue;
                }

                long difference = (long)entry.Value - expected;
                uint zigzag = (uint)((difference << 1) ^ (difference >> 63));
                Varint(output, isText ? zigzag << 1 : zigzag);
                expected = entry.Value + ((entry.High - entry.Low + 1) * step);
            }
        }
    }

    private static void AddText(CMapSource source, string low, string high, string target)
    {
        string text = Encoding.BigEndianUnicode.GetString(Convert.FromHexString(target[1..^1]));
        uint[] codePoints = [.. text.EnumerateRunes().Select(r => (uint)r.Value)];
        if (codePoints.Length == 1)
        {
            source.Texts.Add(new CMapEntry(CodeLength(low), Code(low), Code(high), codePoints[0]));
        }
        else if (low == high)
        {
            source.Texts.Add(new CMapEntry(CodeLength(low), Code(low), Code(high), 0, codePoints));
        }
        else
        {
            throw new InvalidDataException(source.Name + ": a range of several characters at " + low);
        }
    }

    private static int CodeLength(string word)
    {
        return (word.Length - 2) / 2;
    }

    private static uint Code(string word)
    {
        return uint.Parse(word.AsSpan(1, word.Length - 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
    }

    private static void Varint(List<byte> output, uint value)
    {
        for (; value >= 0x80; value >>= 7)
        {
            output.Add((byte)(value | 0x80));
        }

        output.Add((byte)value);
    }

    // The files put every operand and operator between white space; a comment runs to the end of its line.
    private static IEnumerable<string> Words(string content)
    {
        foreach (string line in content.ReplaceLineEndings("\n").Split('\n'))
        {
            int comment = line.IndexOf('%', StringComparison.Ordinal);
            foreach (string word in (comment < 0 ? line : line[..comment]).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries))
            {
                yield return word;
            }
        }
    }
}
