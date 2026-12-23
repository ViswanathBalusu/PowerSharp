// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.IO;
using System.Text;
using System.Threading;

namespace PowerSharp.Import.Pdf.Fonts.Cid;

/// <summary>
/// The predefined CMaps of ISO 32000-2 section 9.7.5.2 and the CMaps from the CIDs of the character collections of Adobe to Unicode (T31.12.03,
/// FR-IMP-194, FR-IMP-198). They are read on demand from the archive that <c>tools/PdfDataGen</c> compiles from the files that Adobe publishes; its format is
/// described in <c>tools/PdfDataGen/CMapCompiler.cs</c>.
/// </summary>
internal static class PredefinedCMaps
{
    /// <summary>The name of the embedded archive.</summary>
    internal const string ResourceName = "PowerSharp.Import.Pdf.Resources.CMaps.cmaps.bin";

    private const byte FormatVersion = 1;

    private static readonly Lazy<Dictionary<string, Entry>> s_index = new(ReadIndex, LazyThreadSafetyMode.ExecutionAndPublication);
    private static readonly ConcurrentDictionary<string, CMap> s_maps = new(StringComparer.Ordinal);

    /// <summary>Gets the names in the archive.</summary>
    public static IReadOnlyCollection<string> Names => s_index.Value.Keys;

    /// <summary>Finds a predefined CMap.</summary>
    /// <param name="name">Its name, for example <c>UniJIS-UTF16-H</c>.</param>
    /// <returns>The CMap, or <see langword="null"/> when the name is not predefined.</returns>
    public static CMap? Find(string? name)
    {
        return name switch
        {
            null => null,
            "Identity-H" => CMap.IdentityH,
            "Identity-V" => CMap.IdentityV,
            _ => s_maps.TryGetValue(name, out CMap? map) ? map : Load(name),
        };
    }

    /// <summary>Finds the CMap from the CIDs of a character collection to Unicode, whose codes are CIDs of two bytes.</summary>
    /// <param name="registry">The <c>/Registry</c> of the collection.</param>
    /// <param name="ordering">The <c>/Ordering</c>.</param>
    /// <returns>The CMap, or <see langword="null"/> for a collection that Adobe does not publish.</returns>
    public static CMap? FindUnicode(string? registry, string? ordering)
    {
        return registry == "Adobe" && !string.IsNullOrEmpty(ordering) ? Find("Adobe-" + ordering + "-UCS2") : null;
    }

    /// <summary>Finds the character collection of a predefined CMap whose CIDs are not those of <c>Identity</c>.</summary>
    /// <param name="name">The name of the CMap.</param>
    /// <param name="ordering">The <c>/Ordering</c> of the collection; its registry is <c>Adobe</c>.</param>
    /// <returns><see langword="false"/> for any other name.</returns>
    public static bool TryGetOrdering(string? name, [NotNullWhen(true)] out string? ordering)
    {
        ordering = null;
        if (name is null || !s_index.Value.TryGetValue(name, out Entry? entry) || entry.IsText)
        {
            return false;
        }

        // The names of the CMaps of the three other collections start with their encoding or have it after "Uni"; the Japanese ones are the rest.
        ordering = name.StartsWith("GB", StringComparison.Ordinal) || name.StartsWith("UniGB", StringComparison.Ordinal) ? "GB1"
            : name.StartsWith("KSC", StringComparison.Ordinal) || name.StartsWith("UniKS", StringComparison.Ordinal) ? "Korea1"
            : name.StartsWith("B5", StringComparison.Ordinal) || name.StartsWith("ET", StringComparison.Ordinal) || name.StartsWith("HK", StringComparison.Ordinal)
                || name.StartsWith("CNS", StringComparison.Ordinal) || name.StartsWith("UniCNS", StringComparison.Ordinal) ? "CNS1"
            : "Japan1";
        return true;
    }

    private static CMap? Load(string name)
    {
        if (!s_index.Value.TryGetValue(name, out Entry? entry))
        {
            return null;
        }

        CMap? parent = entry.Parent is null ? null : Find(entry.Parent);
        byte[] data = new byte[entry.Length];
        using (Stream stream = Open())
        {
            stream.Position = entry.Offset;
            stream.ReadExactly(data);
        }

        var reader = new Reader(data);
        var codespaces = new CodespaceRange[reader.ReadVarint()];
        for (int i = 0; i < codespaces.Length; i++)
        {
            int length = reader.ReadByte();
            codespaces[i] = new CodespaceRange(length, reader.ReadCode(length), reader.ReadCode(length));
        }

        RangeTable<uint> cids = ReadNumbers(ref reader, 1);
        RangeTable<uint> notdefs = ReadNumbers(ref reader, 0);
        RangeTable<CMapText> texts = ReadTexts(ref reader);
        return s_maps.GetOrAdd(name, new CMap(name, entry.IsVertical, parent, codespaces, cids, notdefs, texts));
    }

    private static RangeTable<uint> ReadNumbers(ref Reader reader, uint step)
    {
        var builder = new RangeTable<uint>.Builder();
        for (int length = 1; length <= 4; length++)
        {
            uint next = 0;
            uint expected = 0;
            for (uint count = reader.ReadVarint(); count > 0; count--)
            {
                uint low = next + reader.ReadVarint();
                uint high = low + reader.ReadVarint();
                uint value = expected + (uint)Reader.Unzigzag(reader.ReadVarint());
                builder.Add(CMap.Key(low, length), CMap.Key(high, length), value);
                next = high + 1;
                expected = value + ((high - low + 1) * step);
            }
        }

        return builder.Build();
    }

    private static RangeTable<CMapText> ReadTexts(ref Reader reader)
    {
        var builder = new RangeTable<CMapText>.Builder();
        for (int length = 1; length <= 4; length++)
        {
            uint next = 0;
            uint expected = 0;
            for (uint count = reader.ReadVarint(); count > 0; count--)
            {
                uint low = next + reader.ReadVarint();
                uint high = low + reader.ReadVarint();
                next = high + 1;
                uint value = reader.ReadVarint();
                CMapText text;
                if ((value & 1) == 0)
                {
                    expected += (uint)Reader.Unzigzag(value >> 1);
                    text = new CMapText((int)expected, null);
                    expected += high - low + 1;
                }
                else
                {
                    var characters = new StringBuilder();
                    for (value >>= 1; value > 0; value--)
                    {
                        characters.Append(char.ConvertFromUtf32((int)reader.ReadVarint()));
                    }

                    text = CMapText.Create(characters.ToString());
                }

                builder.Add(CMap.Key(low, length), CMap.Key(high, length), text);
            }
        }

        return builder.Build();
    }

    private static Dictionary<string, Entry> ReadIndex()
    {
        using Stream stream = Open();
        byte[] data = new byte[stream.Length];
        stream.ReadExactly(data);
        var reader = new Reader(data);
        if (!reader.ReadBytes(4).SequenceEqual("PSCM"u8) || reader.ReadByte() != FormatVersion)
        {
            throw new InvalidOperationException("The embedded archive " + ResourceName + " is not a CMap archive of this version.");
        }

        var entries = new (string Name, uint Flags, int Parent, int Length)[reader.ReadVarint()];
        for (int i = 0; i < entries.Length; i++)
        {
            string name = Encoding.ASCII.GetString(reader.ReadBytes((int)reader.ReadVarint()));
            entries[i] = (name, reader.ReadVarint(), (int)reader.ReadVarint() - 1, (int)reader.ReadVarint());
        }

        var index = new Dictionary<string, Entry>(entries.Length, StringComparer.Ordinal);
        int offset = reader.Position;
        foreach ((string name, uint flags, int parent, int length) in entries)
        {
            index.Add(name, new Entry(offset, length, parent < 0 ? null : entries[parent].Name, (flags & 1) != 0, (flags & 2) != 0));
            offset += length;
        }

        return index;
    }

    private static Stream Open()
    {
        return typeof(PredefinedCMaps).Assembly.GetManifestResourceStream(ResourceName)
            ?? throw new InvalidOperationException("The CMap archive " + ResourceName + " is not embedded in the assembly.");
    }

    private sealed record Entry(int Offset, int Length, string? Parent, bool IsVertical, bool IsText);

    private ref struct Reader(ReadOnlySpan<byte> data)
    {
        private readonly ReadOnlySpan<byte> _data = data;

        public int Position { get; private set; }

        public static int Unzigzag(uint value)
        {
            return (int)(value >> 1) ^ -(int)(value & 1);
        }

        public byte ReadByte()
        {
            return _data[Position++];
        }

        public ReadOnlySpan<byte> ReadBytes(int count)
        {
            ReadOnlySpan<byte> bytes = _data.Slice(Position, count);
            Position += count;
            return bytes;
        }

        public uint ReadCode(int length)
        {
            uint code = 0;
            foreach (byte part in ReadBytes(length))
            {
                code = (code << 8) | part;
            }

            return code;
        }

        public uint ReadVarint()
        {
            uint value = 0;
            for (int shift = 0; ; shift += 7)
            {
                byte part = ReadByte();
                value |= (uint)(part & 0x7F) << shift;
                if (part < 0x80)
                {
                    return value;
                }
            }
        }
    }
}
