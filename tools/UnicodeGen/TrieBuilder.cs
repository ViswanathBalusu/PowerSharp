// Multi-stage code point tries of tools/UnicodeGen (T12.07.02, FR-LYT-100, NFR-LYT-011).
//
// A trie maps every code point 0..10FFFF to an unsigned value of 8, 16 or 32 bits. The code space is cut into data
// blocks of 2^DataShift code points and equal blocks are stored once:
//
//   two-stage    value = Data[(Index1[cp >> DataShift] << DataShift) | (cp & dataMask)]
//   three-stage  block = Index2[(Index1[cp >> IndexShift] << (IndexShift - DataShift)) | ((cp >> DataShift) & indexMask)]
//                value = Data[(block << DataShift) | (cp & dataMask)]
//
// The three-stage form also stores equal runs of index entries once, which removes the long default stretches of the
// unassigned planes 4 to 13 and of the private-use planes that a two-stage index spells out entry by entry.
//
// Everything here is pure and deterministic: block numbers follow the first occurrence in code point order, so equal
// input always gives equal arrays. CSharpTableWriter writes arrays as C# collection literals of ReadOnlySpan<T>
// properties, which the compiler stores in the data section of the assembly (no allocation, no resource lookup,
// NativeAOT and trimming safe). Like UcdParsers.cs, this file does no file or network access; the test project links it.
using System.Globalization;
using System.Text;

namespace PowerSharp.UnicodeGen;

/// <summary>The shape of a <see cref="CodePointTrie"/>.</summary>
/// <param name="IndexShift">Code point bits that select the first-stage entry; equal to <paramref name="DataShift"/> for a two-stage trie.</param>
/// <param name="DataShift">Code point bits inside one data block (log2 of the block size).</param>
internal readonly record struct TrieLayout(int IndexShift, int DataShift)
{
    /// <summary>The number of code points of the code space.</summary>
    public const int CodeSpaceSize = 0x110000;

    /// <summary>Gets the layout chapter 12 section 6.3 names: a two-stage trie with blocks of 128 code points.</summary>
    public static TrieLayout SpecDefault { get; } = new(7, 7);

    /// <summary>Gets the layouts <see cref="TrieBuilder.BuildSmallest"/> tries, in the order that breaks ties (the spec default first).</summary>
    public static IReadOnlyList<TrieLayout> Candidates { get; } = CreateCandidates();

    /// <summary>Gets a value indicating whether the trie has two stages.</summary>
    public bool IsTwoStage => IndexShift == DataShift;

    /// <summary>Gets the number of values in one data block.</summary>
    public int DataBlockSize => 1 << DataShift;

    /// <summary>Gets the number of entries in one second-stage index block (1 for a two-stage trie).</summary>
    public int IndexBlockSize => 1 << (IndexShift - DataShift);

    /// <summary>Gets the number of first-stage entries.</summary>
    public int Index1Length => CodeSpaceSize >> IndexShift;

    /// <summary>Checks that the shifts describe a usable trie.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A shift is out of range.</exception>
    public void Validate()
    {
        if (DataShift is < 2 or > 12 || IndexShift < DataShift || IndexShift > 16)
        {
            throw new ArgumentOutOfRangeException(nameof(IndexShift), string.Create(CultureInfo.InvariantCulture, $"Invalid trie layout {IndexShift}/{DataShift}."));
        }
    }

    /// <summary>Describes the layout for reports and generated comments.</summary>
    /// <returns>For example "two-stage, blocks of 128".</returns>
    public string Describe()
    {
        return IsTwoStage
            ? string.Create(CultureInfo.InvariantCulture, $"two-stage, index cp >> {DataShift}, data blocks of {DataBlockSize}")
            : string.Create(CultureInfo.InvariantCulture, $"three-stage, index cp >> {IndexShift} then {IndexBlockSize}-entry index blocks, data blocks of {DataBlockSize}");
    }

    private static List<TrieLayout> CreateCandidates()
    {
        List<TrieLayout> layouts = [SpecDefault];
        for (int dataShift = 4; dataShift <= 7; dataShift++)
        {
            if (dataShift != SpecDefault.DataShift)
            {
                layouts.Add(new TrieLayout(dataShift, dataShift));
            }

            for (int indexShift = dataShift + 2; indexShift <= 12; indexShift++)
            {
                layouts.Add(new TrieLayout(indexShift, dataShift));
            }
        }

        return layouts;
    }
}

/// <summary>A built trie: the arrays that the generated code holds, and a lookup that reads them the same way.</summary>
internal sealed class CodePointTrie
{
    private readonly int[] _index1;
    private readonly int[] _index2;
    private readonly uint[] _data;

    /// <summary>Initializes a new instance of the <see cref="CodePointTrie"/> class.</summary>
    /// <param name="layout">The layout.</param>
    /// <param name="valueBytes">Bytes per value: 1, 2 or 4.</param>
    /// <param name="index1">First-stage entries.</param>
    /// <param name="index2">Second-stage entries (empty for a two-stage trie).</param>
    /// <param name="data">Data blocks.</param>
    public CodePointTrie(TrieLayout layout, int valueBytes, int[] index1, int[] index2, uint[] data)
    {
        ArgumentNullException.ThrowIfNull(index1);
        ArgumentNullException.ThrowIfNull(index2);
        ArgumentNullException.ThrowIfNull(data);
        Layout = layout;
        ValueBytes = valueBytes;
        _index1 = index1;
        _index2 = index2;
        _data = data;
    }

    /// <summary>Gets the layout.</summary>
    public TrieLayout Layout { get; }

    /// <summary>Gets the bytes per value: 1, 2 or 4.</summary>
    public int ValueBytes { get; }

    /// <summary>Gets the first-stage entries: data block numbers (two-stage) or index block numbers (three-stage).</summary>
    public IReadOnlyList<int> Index1 => _index1;

    /// <summary>Gets the second-stage entries (data block numbers); empty for a two-stage trie.</summary>
    public IReadOnlyList<int> Index2 => _index2;

    /// <summary>Gets the data blocks one after the other.</summary>
    public IReadOnlyList<uint> Data => _data;

    /// <summary>Gets the bytes per first-stage entry.</summary>
    public int Index1ElementBytes => ElementBytes(_index1);

    /// <summary>Gets the bytes per second-stage entry.</summary>
    public int Index2ElementBytes => ElementBytes(_index2);

    /// <summary>Gets the number of distinct data blocks.</summary>
    public int DataBlockCount => _data.Length >> Layout.DataShift;

    /// <summary>Gets the size of the three arrays in bytes, as stored in the assembly.</summary>
    public int SizeInBytes => (_index1.Length * Index1ElementBytes) + (_index2.Length * Index2ElementBytes) + (_data.Length * ValueBytes);

    /// <summary>Gets the C# element type of a stored array element of the given size.</summary>
    /// <param name="bytes">1, 2 or 4.</param>
    /// <returns>"byte", "ushort" or "uint".</returns>
    public static string CSharpType(int bytes)
    {
        return bytes switch
        {
            1 => "byte",
            2 => "ushort",
            4 => "uint",
            _ => throw new ArgumentOutOfRangeException(nameof(bytes)),
        };
    }

    /// <summary>Looks up a code point exactly as the generated C# does.</summary>
    /// <param name="codePoint">A code point 0..10FFFF.</param>
    /// <returns>The value.</returns>
    /// <exception cref="IndexOutOfRangeException">The code point is outside the code space (the generated code fails the same way).</exception>
    public uint Get(int codePoint)
    {
        uint cp = (uint)codePoint;
        int dataMask = Layout.DataBlockSize - 1;
        int block;
        if (Layout.IsTwoStage)
        {
            block = _index1[(int)(cp >> Layout.DataShift)];
        }
        else
        {
            int indexMask = Layout.IndexBlockSize - 1;
            block = _index2[(_index1[(int)(cp >> Layout.IndexShift)] << (Layout.IndexShift - Layout.DataShift)) | (int)((cp >> Layout.DataShift) & (uint)indexMask)];
        }

        return _data[(block << Layout.DataShift) | (int)(cp & (uint)dataMask)];
    }

    private static int ElementBytes(int[] entries)
    {
        int max = entries.Length == 0 ? 0 : entries.Max();
        return max <= byte.MaxValue ? 1 : max <= ushort.MaxValue ? 2 : 4;
    }
}

/// <summary>Builds <see cref="CodePointTrie"/> instances from one value per code point.</summary>
internal static class TrieBuilder
{
    /// <summary>Builds a trie with the given layout.</summary>
    /// <param name="values">One value per code point (0x110000 values).</param>
    /// <param name="valueBytes">Bytes per stored value: 1, 2 or 4; every value must fit.</param>
    /// <param name="layout">The layout.</param>
    /// <returns>The trie.</returns>
    /// <exception cref="ArgumentException">The array does not have one value per code point or a value does not fit.</exception>
    public static CodePointTrie Build(uint[] values, int valueBytes, TrieLayout layout)
    {
        CheckValues(values, valueBytes);
        layout.Validate();
        List<uint> data = [];
        int[] dataBlockOf = Deduplicate(values, layout.DataBlockSize, data);
        return Finish(dataBlockOf, [.. data], valueBytes, layout);
    }

    /// <summary>Builds the trie of every candidate layout and returns the smallest; the first candidate wins a tie.</summary>
    /// <param name="values">One value per code point (0x110000 values).</param>
    /// <param name="valueBytes">Bytes per stored value: 1, 2 or 4.</param>
    /// <param name="layouts">The candidate layouts in order of preference.</param>
    /// <returns>The smallest trie.</returns>
    public static CodePointTrie BuildSmallest(uint[] values, int valueBytes, IReadOnlyList<TrieLayout> layouts)
    {
        CheckValues(values, valueBytes);
        ArgumentNullException.ThrowIfNull(layouts);
        if (layouts.Count == 0)
        {
            throw new ArgumentException("At least one layout is needed.", nameof(layouts));
        }

        // The data stage depends only on DataShift, so it is built once per block size.
        Dictionary<int, (int[] BlockOf, uint[] Data)> dataStages = [];
        CodePointTrie? best = null;
        foreach (TrieLayout layout in layouts)
        {
            layout.Validate();
            if (!dataStages.TryGetValue(layout.DataShift, out (int[] BlockOf, uint[] Data) stage))
            {
                List<uint> data = [];
                stage = (Deduplicate(values, layout.DataBlockSize, data), [.. data]);
                dataStages.Add(layout.DataShift, stage);
            }

            CodePointTrie trie = Finish(stage.BlockOf, stage.Data, valueBytes, layout);
            if (best is null || trie.SizeInBytes < best.SizeInBytes)
            {
                best = trie;
            }
        }

        return best!;
    }

    private static CodePointTrie Finish(int[] dataBlockOf, uint[] data, int valueBytes, TrieLayout layout)
    {
        if (layout.IsTwoStage)
        {
            return new CodePointTrie(layout, valueBytes, dataBlockOf, [], data);
        }

        List<int> index2 = [];
        int[] index1 = Deduplicate(dataBlockOf, layout.IndexBlockSize, index2);
        return new CodePointTrie(layout, valueBytes, index1, [.. index2], data);
    }

    private static void CheckValues(uint[] values, int valueBytes)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (values.Length != TrieLayout.CodeSpaceSize)
        {
            throw new ArgumentException("A trie needs one value per code point.", nameof(values));
        }

        if (valueBytes is not (1 or 2 or 4))
        {
            throw new ArgumentOutOfRangeException(nameof(valueBytes));
        }

        uint limit = valueBytes == 4 ? uint.MaxValue : (1u << (valueBytes * 8)) - 1;
        for (int i = 0; i < values.Length; i++)
        {
            if (values[i] > limit)
            {
                throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"The value {values[i]} of U+{i:X4} does not fit in {valueBytes} bytes."), nameof(values));
            }
        }
    }

    /// <summary>Cuts the source into blocks, stores each distinct block once in <paramref name="output"/> and returns the block number of each block.</summary>
    private static int[] Deduplicate<T>(T[] source, int blockSize, List<T> output)
        where T : struct, IEquatable<T>
    {
        int blockCount = source.Length / blockSize;
        int[] blockOf = new int[blockCount];
        Dictionary<int, int> known = new(new BlockComparer<T>(source, blockSize));
        for (int block = 0; block < blockCount; block++)
        {
            int start = block * blockSize;
            if (!known.TryGetValue(start, out int number))
            {
                number = known.Count;
                known.Add(start, number);
                output.AddRange(new ArraySegment<T>(source, start, blockSize));
            }

            blockOf[block] = number;
        }

        return blockOf;
    }

    /// <summary>Compares blocks of an array given by their start offsets.</summary>
    private sealed class BlockComparer<T>(T[] source, int blockSize) : IEqualityComparer<int>
        where T : struct, IEquatable<T>
    {
        public bool Equals(int x, int y)
        {
            return source.AsSpan(x, blockSize).SequenceEqual(source.AsSpan(y, blockSize));
        }

        public int GetHashCode(int obj)
        {
            HashCode hash = default;
            foreach (T value in source.AsSpan(obj, blockSize))
            {
                hash.Add(value);
            }

            return hash.ToHashCode();
        }
    }
}

/// <summary>Writes C# source text with LF line ends and four-space indentation, independent of the machine.</summary>
internal sealed class CSharpTableWriter
{
    private const int ValuesPerLine = 32;
    private readonly StringBuilder _text = new();
    private int _indent;

    /// <summary>Writes a line at the current indentation (an empty line without indentation).</summary>
    /// <param name="line">The line.</param>
    public void Line(string line = "")
    {
        if (line.Length > 0)
        {
            _text.Append(' ', _indent * 4);
            _text.Append(line);
        }

        _text.Append('\n');
    }

    /// <summary>Writes an opening brace and indents.</summary>
    public void Open()
    {
        Line("{");
        _indent++;
    }

    /// <summary>Unindents and writes a closing brace.</summary>
    /// <param name="suffix">Text after the brace, such as ";".</param>
    public void Close(string suffix = "")
    {
        _indent--;
        Line("}" + suffix);
    }

    /// <summary>Writes <c>private static ReadOnlySpan&lt;T&gt; Name =&gt; [ ... ];</c> with the values in decimal.</summary>
    /// <param name="modifiers">Modifiers such as "private static".</param>
    /// <param name="elementType">C# element type.</param>
    /// <param name="name">Property name.</param>
    /// <param name="values">The values.</param>
    public void SpanProperty<T>(string modifiers, string elementType, string name, IReadOnlyList<T> values)
        where T : IFormattable
    {
        ArgumentNullException.ThrowIfNull(values);
        Line($"{modifiers} ReadOnlySpan<{elementType}> {name} =>");
        Line("[");
        _indent++;
        StringBuilder line = new();
        for (int i = 0; i < values.Count; i++)
        {
            if (line.Length > 0)
            {
                line.Append(' ');
            }

            line.Append(values[i].ToString(null, CultureInfo.InvariantCulture)).Append(',');
            if ((i + 1) % ValuesPerLine == 0 || i == values.Count - 1)
            {
                Line(line.ToString());
                line.Clear();
            }
        }

        _indent--;
        Line("];");
    }

    /// <summary>Returns the text written so far.</summary>
    /// <returns>The text.</returns>
    public override string ToString()
    {
        return _text.ToString();
    }
}
