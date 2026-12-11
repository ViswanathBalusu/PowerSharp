// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.IO.Compression;
using System.Text;

namespace PowerSharp.Fuzz.Mutators;

/// <summary>
/// The structure-aware mutator for <see cref="FuzzInputFormat.Zip"/> inputs (FR-TST-212): it parses an archive into a field-by-field model
/// (local headers, payloads, data descriptors, central directory, Zip64 records, end record) and changes header fields, sizes, CRCs,
/// offsets, names, order, duplicates, overlaps, extra fields, Zip64 records and compression ratios, then writes the model back.
/// </summary>
/// <remarks>
/// <para>
/// Each call applies one operation, sometimes two. With the probability of <c>parseablePercent</c> the operations are the ones that keep a
/// conforming archive readable by a conforming reader (reordering, adding, removing, renaming and duplicating entries, changing content
/// with consistent sizes and CRC, recompressing, comments, harmless extra fields, descriptors); otherwise they are the hostile ones that
/// plant a lie (a size, an offset, a name, a length, a record) for the reader to catch. Input that does not parse is mutated at a field
/// of any header signature it contains, or, when it holds none, replaced by a small OPC-like archive that an operation then changes.
/// </para>
/// <para>
/// The mutator is stateless; the output is a function of the input and of the generator. A payload that looks like XML is mutated by an
/// <see cref="XmlMutator"/>, any other by a generic byte mutator.
/// </para>
/// </remarks>
public sealed class ZipMutator : IMutator
{
    /// <summary>The probability, in percent, that a call applies only operations that keep the archive readable.</summary>
    public const int DefaultParseablePercent = 40;

    private const int MaxInflated = 1 << 18;
    private const int MaxBombMatches = 2048;

    private static readonly XmlMutator s_xml = new();

    private static readonly ZipOperation[] s_parseable =
    [
        Operations.ReorderCentralDirectory,
        Operations.ReorderRecords,
        Operations.DuplicateEntry,
        Operations.RenameEntry,
        Operations.RemoveEntry,
        Operations.AddEntry,
        Operations.ChangeContent,
        Operations.ChangeContent,
        Operations.Recompress,
        Operations.ChangeComments,
        Operations.ChangeExtraFields,
        Operations.ChangeAttributes,
        Operations.ToggleDescriptor,
    ];

    private static readonly ZipOperation[] s_hostile =
    [
        Operations.HeaderField,
        Operations.SizeField,
        Operations.CrcField,
        Operations.OffsetField,
        Operations.NameField,
        Operations.NameField,
        Operations.LengthLie,
        Operations.OverlapEntries,
        Operations.DuplicateCentralRecord,
        Operations.HostileExtraField,
        Operations.Zip64Records,
        Operations.RatioBomb,
        Operations.CorruptPayload,
        Operations.ArchiveLayout,
        Operations.BadDescriptor,
    ];

    private readonly int _parseablePercent;

    /// <summary>Initializes a mutator with <see cref="DefaultParseablePercent"/>.</summary>
    public ZipMutator()
        : this(DefaultParseablePercent)
    {
    }

    /// <summary>Initializes a mutator.</summary>
    /// <param name="parseablePercent">The probability, from 0 to 100, that a call keeps the archive readable. 100 gives only mutations that keep a conforming archive conforming; 0 gives only hostile ones.</param>
    public ZipMutator(int parseablePercent)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(parseablePercent);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(parseablePercent, 100);
        _parseablePercent = parseablePercent;
    }

    private delegate void ZipOperation(ZipModel model, MutationContext context);

    /// <inheritdoc/>
    public string Name => "zip-structure";

    /// <inheritdoc/>
    public MutatorKind Kind => MutatorKind.Structure;

    /// <inheritdoc/>
    public bool AppliesTo(FuzzInputFormat format)
    {
        return format == FuzzInputFormat.Zip;
    }

    /// <inheritdoc/>
    public byte[] Mutate(ReadOnlySpan<byte> input, MutationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        FuzzRandom random = context.Random;
        ReadOnlySpan<byte> bounded = input[..Math.Min(input.Length, context.MaxLength)];
        var model = ZipModel.TryParse(bounded);
        bool parseable = random.Next(100) < _parseablePercent;
        if (model is null)
        {
            if (!ContainsSignature(bounded))
            {
                model = ZipModel.CreateMinimal(random);
                if (!parseable && random.OneIn(2))
                {
                    // Keep the plausible archive as it is half of the time: the next call has something to mutate.
                    s_hostile[random.Next(s_hostile.Length)](model, context);
                }
            }
            else
            {
                return MutateFields(bounded, context);
            }
        }
        else
        {
            ZipOperation[] set = parseable ? s_parseable : s_hostile;
            int count = random.OneIn(4) ? 2 : 1;
            for (int i = 0; i < count; i++)
            {
                set[random.Next(set.Length)](model, context);
            }
        }

        byte[] output = model.Write();
        if (output.Length > context.MaxLength)
        {
            return parseable ? ByteMutators.Copy(bounded, context.MaxLength) : output[..context.MaxLength];
        }

        return output;
    }

    private static bool ContainsSignature(ReadOnlySpan<byte> data)
    {
        return data.IndexOf("PK"u8) >= 0;
    }

    /// <summary>Mutates one field of one header whose signature is in the input, for input that does not parse as an archive.</summary>
    private static byte[] MutateFields(ReadOnlySpan<byte> input, MutationContext context)
    {
        FuzzRandom random = context.Random;
        List<(int Position, (int Offset, int Width)[] Fields)> headers = [];
        for (int i = 0; i + 4 <= input.Length; i++)
        {
            if (input[i] != (byte)'P' || input[i + 1] != (byte)'K')
            {
                continue;
            }

            (int Offset, int Width)[]? fields = (input[i + 2], input[i + 3]) switch
            {
                (3, 4) => s_localFields,
                (1, 2) => s_centralFields,
                (5, 6) => s_endFields,
                (6, 6) => s_zip64EndFields,
                (6, 7) => s_zip64LocatorFields,
                (7, 8) => s_descriptorFields,
                _ => null,
            };
            if (fields is not null)
            {
                headers.Add((i, fields));
            }
        }

        if (headers.Count == 0)
        {
            return ByteMutators.All[random.Next(ByteMutators.All.Count)].Mutate(input, context);
        }

        (int position, (int Offset, int Width)[] table) = headers[random.Next(headers.Count)];
        (int offset, int width) = table[random.Next(table.Length)];
        byte[] output = ByteMutators.Copy(input, context.MaxLength);
        if (position + offset + width > output.Length)
        {
            return output;
        }

        ulong value = random.OneIn(5)
            ? random.NextUInt64()
            : unchecked((ulong)ByteMutators.InterestingValues[random.Next(ByteMutators.InterestingValues.Length)]);
        ByteMutators.WriteInteger(output.AsSpan(position + offset), width, value, bigEndian: false);
        return output;
    }

    private static readonly (int Offset, int Width)[] s_localFields = [(4, 2), (6, 2), (8, 2), (10, 2), (12, 2), (14, 4), (18, 4), (22, 4), (26, 2), (28, 2)];

    private static readonly (int Offset, int Width)[] s_centralFields = [(4, 2), (6, 2), (8, 2), (10, 2), (12, 2), (14, 2), (16, 4), (20, 4), (24, 4), (28, 2), (30, 2), (32, 2), (34, 2), (36, 2), (38, 4), (42, 4)];

    private static readonly (int Offset, int Width)[] s_endFields = [(4, 2), (6, 2), (8, 2), (10, 2), (12, 4), (16, 4), (20, 2)];

    private static readonly (int Offset, int Width)[] s_zip64EndFields = [(4, 8), (12, 2), (14, 2), (16, 4), (20, 4), (24, 8), (32, 8), (40, 8), (48, 8)];

    private static readonly (int Offset, int Width)[] s_zip64LocatorFields = [(4, 4), (8, 8), (16, 4)];

    private static readonly (int Offset, int Width)[] s_descriptorFields = [(4, 4), (8, 4), (12, 4)];

    /// <summary>The operations on the model.</summary>
    private static class Operations
    {
        private static readonly string[] s_newNames =
        [
            "docProps/app.xml", "docProps/core.xml", "customXml/item1.xml", "ppt/slides/slide2.xml", "ppt/media/image1.png", "ppt/embeddings/oleObject1.bin",
            "ppt/slides/_rels/slide1.xml.rels", "ppt/notesSlides/notesSlide1.xml", "[Content_Types].xml", "mimetype", "META-INF/manifest.xml", "content.xml",
        ];

        private static readonly byte[][] s_hostileNames =
        [
            .. new[]
            {
                "../../evil.xml", "/ppt/presentation.xml", "C:\\Windows\\x.xml", "ppt\\slides\\slide1.xml", "ppt//slides/slide1.xml", "./ppt/slides/slide1.xml",
                "ppt/./slides/../slides/slide1.xml", "ppt/slides/slide1.xml.", "ppt/slides/slide1.xml ", "PPT/SLIDES/SLIDE1.XML", "[content_types].xml", "[Content_Types].xml ",
                "%2e%2e/evil", "ppt/slides/slide1.xml:stream", "CON", "NUL.xml", "a", "a/b", "ppt/", "/", "\\", "..", ".", "ppt/\u00E9.xml", "ppt/e\u0301.xml",
                "ppt/slides/slide1.xml\0.png", "~$temp.xml", "ppt/slides/slide%201.xml",
            }.Select(static name => Encoding.UTF8.GetBytes(name)),
            [],
            [0xC0, 0x80],
            [0xFF, 0xFE, 0xFD],
            [(byte)'a', 0xED, 0xA0, 0x80],
            [0x5C],
            [0x2F],
        ];

        public static void ReorderCentralDirectory(ZipModel model, MutationContext context)
        {
            if (model.Entries.Count < 2)
            {
                return;
            }

            (int first, int second) = TwoDistinct(model.Entries.Count, context.Random);
            (model.Entries[first], model.Entries[second]) = (model.Entries[second], model.Entries[first]);
        }

        public static void ReorderRecords(ZipModel model, MutationContext context)
        {
            List<ZipEntryModel> candidates = [.. model.Entries.Where(static entry => entry.HasLocal)];
            if (candidates.Count < 2)
            {
                return;
            }

            (int first, int second) = TwoDistinct(candidates.Count, context.Random);
            (candidates[first].LocalSlot, candidates[second].LocalSlot) = (candidates[second].LocalSlot, candidates[first].LocalSlot);
        }

        public static void DuplicateEntry(ZipModel model, MutationContext context)
        {
            ZipEntryModel? entry = PickReadable(model, context.Random);
            if (entry is null)
            {
                return;
            }

            ZipEntryModel copy = entry.Clone();
            if (!context.Random.OneIn(4))
            {
                byte[] name = ReadableName(entry.CentralName, context.Random);
                copy.LocalName = copy.CentralName = name;
            }

            InsertEntry(model, copy, context.Random);
        }

        public static void RenameEntry(ZipModel model, MutationContext context)
        {
            ZipEntryModel? entry = PickReadable(model, context.Random);
            if (entry is not null)
            {
                entry.LocalName = entry.CentralName = ReadableName(entry.CentralName, context.Random);
            }
        }

        public static void RemoveEntry(ZipModel model, MutationContext context)
        {
            if (model.Entries.Count < 2)
            {
                return;
            }

            int index = context.Random.Next(model.Entries.Count);
            ZipEntryModel removed = model.Entries[index];
            model.Entries.RemoveAt(index);
            foreach (ZipEntryModel other in model.Entries.Where(entry => entry.OffsetFrom == removed))
            {
                other.OffsetFrom = null;
                other.HasLocal = true;
                other.LocalSlot = removed.LocalSlot;
            }
        }

        public static void AddEntry(ZipModel model, MutationContext context)
        {
            FuzzRandom random = context.Random;
            string name = s_newNames[random.Next(s_newNames.Length)];
            byte[] data = random.Next(4) switch
            {
                0 => [],
                1 => Encoding.UTF8.GetBytes("<?xml version=\"1.0\" encoding=\"UTF-8\"?><root xmlns=\"urn:x\"><item id=\"1\">text</item></root>"),
                2 => Encoding.UTF8.GetBytes("PowerSharp"),
                _ => RandomBytes(random, 1 + random.Next(64)),
            };
            if (random.OneIn(6))
            {
                name = "dir" + random.Next(10).ToString(System.Globalization.CultureInfo.InvariantCulture) + "/";
                data = [];
            }

            var entry = ZipEntryModel.CreateStored(Encoding.UTF8.GetBytes(name), data);
            if (name.EndsWith('/'))
            {
                entry.ExternalAttributes = 0x10;
            }

            InsertEntry(model, entry, random);
        }

        public static void ChangeContent(ZipModel model, MutationContext context)
        {
            FuzzRandom random = context.Random;
            ZipEntryModel? entry = PickReadable(model, random);
            if (entry is null)
            {
                return;
            }

            byte[]? content = ContentOf(entry);
            if (content is null)
            {
                return;
            }

            byte[] changed = LooksLikeXml(entry, content)
                ? s_xml.Mutate(content, context)
                : ByteMutators.All[random.Next(ByteMutators.All.Count)].Mutate(content, context);
            entry.SetContent(changed, 0, changed, ZipModel.Crc32(changed));
        }

        public static void Recompress(ZipModel model, MutationContext context)
        {
            ZipEntryModel? entry = PickReadable(model, context.Random);
            if (entry is null)
            {
                return;
            }

            byte[]? content = ContentOf(entry);
            if (content is null)
            {
                return;
            }

            uint crc = ZipModel.Crc32(content);
            if (entry.LocalMethod == 0)
            {
                entry.SetContent(DeflateWriter.StoredBlocks(content), 8, content, crc);
            }
            else
            {
                entry.SetContent(content, 0, content, crc);
            }
        }

        public static void ChangeComments(ZipModel model, MutationContext context)
        {
            FuzzRandom random = context.Random;
            byte[] comment = AsciiBytes(random, random.Next(48));
            if (random.OneIn(2) || model.Entries.Count == 0)
            {
                model.Comment = comment;
            }
            else
            {
                model.Entries[random.Next(model.Entries.Count)].Comment = comment;
            }
        }

        public static void ChangeExtraFields(ZipModel model, MutationContext context)
        {
            FuzzRandom random = context.Random;
            ZipEntryModel? entry = PickReadable(model, random);
            if (entry is null)
            {
                return;
            }

            byte[] field;
            if (random.OneIn(2))
            {
                // The extended timestamp field (0x5455): a flag byte and a modification time.
                field = [0x55, 0x54, 5, 0, 1, .. RandomBytes(random, 4)];
            }
            else
            {
                int length = random.Next(16);
                field = [0xFE, 0xCA, (byte)length, 0, .. RandomBytes(random, length)];
            }

            entry.LocalExtra = [.. entry.LocalExtra, .. field];
            entry.CentralExtra = [.. entry.CentralExtra, .. field];
        }

        public static void ChangeAttributes(ZipModel model, MutationContext context)
        {
            FuzzRandom random = context.Random;
            ZipEntryModel? entry = PickReadable(model, random);
            if (entry is null)
            {
                return;
            }

            ushort date = (ushort)(((random.Next(100) + 20) << 9) | ((1 + random.Next(12)) << 5) | (1 + random.Next(28)));
            ushort time = (ushort)((random.Next(24) << 11) | (random.Next(60) << 5) | random.Next(30));
            entry.LocalDate = entry.CentralDate = date;
            entry.LocalTime = entry.CentralTime = time;
            entry.VersionMadeBy = random.Next(3) switch
            {
                0 => 0x0314,
                1 => 0x002D,
                _ => 0x0014,
            };
            entry.ExternalAttributes = random.Next(3) switch
            {
                0 => 0x81A40000,
                1 => 0,
                _ => 0x20,
            };
            entry.InternalAttributes = (ushort)random.Next(2);
        }

        public static void ToggleDescriptor(ZipModel model, MutationContext context)
        {
            ZipEntryModel? entry = PickReadable(model, context.Random);
            if (entry is null || entry.CentralCompressedSize == uint.MaxValue || entry.CentralUncompressedSize == uint.MaxValue)
            {
                return;
            }

            if (entry.Descriptor is null)
            {
                Span<byte> descriptor = stackalloc byte[16];
                BinaryPrimitives.WriteUInt32LittleEndian(descriptor, ZipModel.DescriptorSignature);
                BinaryPrimitives.WriteUInt32LittleEndian(descriptor[4..], entry.CentralCrc);
                BinaryPrimitives.WriteUInt32LittleEndian(descriptor[8..], entry.CentralCompressedSize);
                BinaryPrimitives.WriteUInt32LittleEndian(descriptor[12..], entry.CentralUncompressedSize);
                entry.Descriptor = descriptor.ToArray();
                entry.LocalFlags |= 0x0008;
                entry.CentralFlags |= 0x0008;
                entry.LocalCrc = entry.LocalCompressedSize = entry.LocalUncompressedSize = 0;
            }
            else
            {
                entry.Descriptor = null;
                entry.LocalFlags = (ushort)(entry.LocalFlags & ~0x0008);
                entry.CentralFlags = (ushort)(entry.CentralFlags & ~0x0008);
                entry.LocalCrc = entry.CentralCrc;
                entry.LocalCompressedSize = entry.CentralCompressedSize;
                entry.LocalUncompressedSize = entry.CentralUncompressedSize;
            }
        }

        public static void HeaderField(ZipModel model, MutationContext context)
        {
            FuzzRandom random = context.Random;
            ZipEntryModel? entry = PickAny(model, random);
            if (entry is null)
            {
                return;
            }

            Side side = PickSide(random);
            switch (random.Next(7))
            {
                case 0:
                    ushort version = Interesting16(random);
                    Set(side, () => entry.LocalVersionNeeded = version, () => entry.CentralVersionNeeded = version);
                    break;
                case 1:
                    ushort flags = random.Next(3) switch
                    {
                        0 => (ushort)(1 << random.Next(16)),
                        1 => (ushort)(random.Next(2) == 0 ? 0xFFFF : 0x2041),
                        _ => Interesting16(random),
                    };
                    Set(side, () => entry.LocalFlags = flags, () => entry.CentralFlags = flags);
                    break;
                case 2:
                    ushort method = random.OneIn(3) ? Interesting16(random) : s_methods[random.Next(s_methods.Length)];
                    Set(side, () => entry.LocalMethod = method, () => entry.CentralMethod = method);
                    break;
                case 3:
                    ushort time = Interesting16(random);
                    Set(side, () => entry.LocalTime = time, () => entry.CentralTime = time);
                    break;
                case 4:
                    ushort date = random.OneIn(2) ? (ushort)0 : Interesting16(random);
                    Set(side, () => entry.LocalDate = date, () => entry.CentralDate = date);
                    break;
                case 5:
                    entry.VersionMadeBy = Interesting16(random);
                    entry.InternalAttributes = Interesting16(random);
                    entry.ExternalAttributes = (uint)random.NextUInt64();
                    break;
                default:
                    entry.DiskNumber = random.OneIn(2) ? (ushort)1 : Interesting16(random);
                    break;
            }
        }

        public static void SizeField(ZipModel model, MutationContext context)
        {
            FuzzRandom random = context.Random;
            ZipEntryModel? entry = PickAny(model, random);
            if (entry is null)
            {
                return;
            }

            Side side = PickSide(random);
            bool compressed = random.OneIn(2);
            uint actual = compressed ? entry.CentralCompressedSize : entry.CentralUncompressedSize;
            uint value = random.Next(10) switch
            {
                0 => 0,
                1 => 1,
                2 => actual + 1,
                3 => actual - 1,
                4 => actual * 2,
                5 => 0x7FFFFFFF,
                6 => 0x80000000,
                7 => 0xFFFFFFFF,
                8 => 0xFFFFFFFE,
                _ => (uint)ByteMutators.InterestingValues[random.Next(ByteMutators.InterestingValues.Length)],
            };
            if (compressed)
            {
                Set(side, () => entry.LocalCompressedSize = value, () => entry.CentralCompressedSize = value);
            }
            else
            {
                Set(side, () => entry.LocalUncompressedSize = value, () => entry.CentralUncompressedSize = value);
            }
        }

        public static void CrcField(ZipModel model, MutationContext context)
        {
            FuzzRandom random = context.Random;
            ZipEntryModel? entry = PickAny(model, random);
            if (entry is null)
            {
                return;
            }

            uint value = random.Next(5) switch
            {
                0 => 0,
                1 => 0xFFFFFFFF,
                2 => entry.CentralCrc ^ (1u << random.Next(32)),
                3 => model.Entries[random.Next(model.Entries.Count)].CentralCrc,
                _ => (uint)random.NextUInt64(),
            };
            Side side = PickSide(random);
            Set(side, () => entry.LocalCrc = value, () => entry.CentralCrc = value);
        }

        public static void OffsetField(ZipModel model, MutationContext context)
        {
            FuzzRandom random = context.Random;
            byte[] layout = model.Write();
            ZipEntryModel? entry = PickAny(model, random);
            if (entry is null)
            {
                return;
            }

            switch (random.Next(8))
            {
                case 0:
                case 1:
                case 2:
                    long actual = (entry.OffsetFrom ?? entry).WrittenOffset;
                    entry.OffsetOverride = (uint)(random.Next(8) switch
                    {
                        0 => 0,
                        1 => actual + 1,
                        2 => actual - 1,
                        3 => layout.Length,
                        4 => layout.Length - 1,
                        5 => 0xFFFFFFFF,
                        6 => 0x7FFFFFFF,
                        _ => (long)random.Next(layout.Length + 1),
                    });
                    break;
                case 3:
                    model.EndTotalEntries = random.Next(4) switch
                    {
                        0 => 0,
                        1 => 0xFFFF,
                        2 => (ushort)(model.Entries.Count + 1 + random.Next(8)),
                        _ => (ushort)Math.Max(0, model.Entries.Count - 1),
                    };
                    break;
                case 4:
                    model.EndEntriesOnDisk = Interesting16(random);
                    break;
                case 5:
                    model.EndCentralOffset = random.Next(5) switch
                    {
                        0 => 0,
                        1 => 0xFFFFFFFF,
                        2 => (uint)layout.Length,
                        3 => (uint)Math.Max(0, layout.Length - 1 - random.Next(64)),
                        _ => (uint)random.Next(layout.Length + 1),
                    };
                    break;
                case 6:
                    model.EndCentralSize = random.Next(4) switch
                    {
                        0 => 0,
                        1 => 0xFFFFFFFF,
                        2 => (uint)layout.Length,
                        _ => (uint)random.Next(layout.Length + 1),
                    };
                    break;
                default:
                    model.EndDisk = random.OneIn(2) ? (ushort)1 : Interesting16(random);
                    model.EndCentralDisk = random.OneIn(2) ? (ushort)1 : Interesting16(random);
                    break;
            }
        }

        public static void NameField(ZipModel model, MutationContext context)
        {
            FuzzRandom random = context.Random;
            ZipEntryModel? entry = PickAny(model, random);
            if (entry is null)
            {
                return;
            }

            byte[] name;
            switch (random.Next(5))
            {
                case 0:
                    name = model.Entries[random.Next(model.Entries.Count)].CentralName;
                    break;
                case 1:
                    int length = 1 + random.Next(Math.Max(1, Math.Min(2000, context.MaxLength / 8)));
                    name = new byte[length];
                    for (int i = 0; i < length; i++)
                    {
                        name[i] = (byte)(i % 16 == 15 ? '/' : 'a' + (i % 26));
                    }

                    break;
                default:
                    name = s_hostileNames[random.Next(s_hostileNames.Length)];
                    break;
            }

            Side side = PickSide(random);
            Set(side, () => entry.LocalName = name, () => entry.CentralName = name);
            if (random.OneIn(6))
            {
                entry.LocalFlags ^= 0x0800;
            }
        }

        public static void LengthLie(ZipModel model, MutationContext context)
        {
            FuzzRandom random = context.Random;
            ZipEntryModel? entry = PickAny(model, random);
            if (entry is null)
            {
                return;
            }

            switch (random.Next(5))
            {
                case 0:
                    entry.LocalNameLength = LieAbout(entry.LocalName.Length, random);
                    break;
                case 1:
                    entry.LocalExtraLength = LieAbout(entry.LocalExtra.Length, random);
                    break;
                case 2:
                    entry.CentralNameLength = LieAbout(entry.CentralName.Length, random);
                    break;
                case 3:
                    entry.CentralExtraLength = LieAbout(entry.CentralExtra.Length, random);
                    break;
                default:
                    entry.CommentLength = LieAbout(entry.Comment.Length, random);
                    break;
            }

            if (random.OneIn(8))
            {
                model.EndCommentLength = LieAbout(model.Comment.Length, random);
            }
        }

        public static void OverlapEntries(ZipModel model, MutationContext context)
        {
            FuzzRandom random = context.Random;
            if (model.Entries.Count < 2)
            {
                return;
            }

            (int first, int second) = TwoDistinct(model.Entries.Count, random);
            ZipEntryModel entry = model.Entries[first];
            ZipEntryModel target = model.Entries[second];
            if (random.OneIn(2) && target.HasLocal)
            {
                // The central record of one entry points to the local record of another.
                entry.OffsetFrom = target;
                entry.HasLocal = false;
                entry.OffsetOverride = null;
            }
            else
            {
                // The sizes of one entry reach over the records that follow it.
                long reach = model.Entries.Where(other => other.HasLocal && other.LocalSlot > entry.LocalSlot).Sum(static other => (long)other.Payload.Length + other.LocalName.Length + 30);
                uint size = (uint)(entry.Payload.Length + 1 + random.Next((int)Math.Min(int.MaxValue, reach + 1)));
                entry.LocalCompressedSize = entry.CentralCompressedSize = size;
                if (random.OneIn(2))
                {
                    entry.LocalUncompressedSize = entry.CentralUncompressedSize = size;
                }
            }
        }

        public static void DuplicateCentralRecord(ZipModel model, MutationContext context)
        {
            FuzzRandom random = context.Random;
            ZipEntryModel? entry = PickAny(model, random);
            if (entry is null)
            {
                return;
            }

            ZipEntryModel owner = entry.OffsetFrom ?? entry;
            ZipEntryModel copy = entry.Clone();
            copy.HasLocal = false;
            copy.OffsetFrom = owner;
            if (random.OneIn(2))
            {
                copy.CentralName = random.OneIn(2) ? entry.CentralName : s_hostileNames[random.Next(s_hostileNames.Length)];
            }

            model.Entries.Insert(random.Next(model.Entries.Count + 1), copy);
        }

        public static void HostileExtraField(ZipModel model, MutationContext context)
        {
            FuzzRandom random = context.Random;
            ZipEntryModel? entry = PickAny(model, random);
            if (entry is null)
            {
                return;
            }

            byte[] field = random.Next(9) switch
            {
                0 => [1, 0, 4, 0, .. RandomBytes(random, 4)],
                1 => [1, 0, 28, 0, .. RandomBytes(random, 28)],
                2 => [1, 0, 0, 0],
                3 => [0xFE, 0xCA, 0xFF, 0xFF, 1, 2, 3],
                4 => [0xFE, 0xCA, 0, 0, 0xAA],
                5 => [0x75, 0x70, 5, 0, 1, .. RandomBytes(random, 4)],
                6 => [0x01, 0x99, 7, 0, 2, 0, (byte)'A', (byte)'E', 3, 8, 0],
                7 => [.. Enumerable.Repeat<byte>(0, 4 * (1 + random.Next(64)))],
                _ => RandomBytes(random, 1 + random.Next(40)),
            };
            switch (PickSide(random))
            {
                case Side.Local:
                    entry.LocalExtra = random.OneIn(2) ? field : [.. entry.LocalExtra, .. field];
                    break;
                case Side.Central:
                    entry.CentralExtra = random.OneIn(2) ? field : [.. entry.CentralExtra, .. field];
                    break;
                default:
                    entry.LocalExtra = [.. entry.LocalExtra, .. field];
                    entry.CentralExtra = [.. entry.CentralExtra, .. field];
                    break;
            }
        }

        public static void Zip64Records(ZipModel model, MutationContext context)
        {
            FuzzRandom random = context.Random;
            switch (random.Next(7))
            {
                case 0:
                    model.Zip64End = !model.Zip64End;
                    break;
                case 1:
                    model.Zip64End = true;
                    model.Zip64RecordSize = random.Next(4) switch
                    {
                        0 => 0,
                        1 => 43,
                        2 => ulong.MaxValue,
                        _ => random.NextUInt64() >> random.Next(64),
                    };
                    break;
                case 2:
                    model.Zip64End = true;
                    model.Zip64Entries = random.OneIn(2) ? ulong.MaxValue : (ulong)random.Next(70000);
                    model.Zip64CentralSize = random.OneIn(2) ? ulong.MaxValue : random.NextUInt64() >> random.Next(64);
                    break;
                case 3:
                    model.Zip64End = true;
                    model.Zip64CentralOffset = random.Next(3) switch
                    {
                        0 => 0,
                        1 => ulong.MaxValue,
                        _ => random.NextUInt64() >> random.Next(64),
                    };
                    break;
                case 4:
                    model.Zip64End = true;
                    model.Zip64LocatorOffset = random.Next(3) switch
                    {
                        0 => 0,
                        1 => ulong.MaxValue,
                        _ => (ulong)random.Next(4096),
                    };
                    model.Zip64VersionNeeded = Interesting16(random);
                    model.Zip64Extensible = RandomBytes(random, random.Next(32));
                    break;
                case 5:
                    // A conforming Zip64 archive: sentinels in the end record, the values in the Zip64 records.
                    model.Zip64End = true;
                    model.EndTotalEntries = 0xFFFF;
                    model.EndEntriesOnDisk = 0xFFFF;
                    model.EndCentralSize = 0xFFFFFFFF;
                    model.EndCentralOffset = 0xFFFFFFFF;
                    break;
                default:
                    ZipEntryModel? entry = PickAny(model, random);
                    if (entry is not null)
                    {
                        // The sizes of one entry in a Zip64 extra field, as 64-bit values that do not fit the entry.
                        ulong uncompressed = random.OneIn(2) ? (ulong)entry.Payload.Length : random.NextUInt64() >> (1 + random.Next(63));
                        ulong compressed = random.OneIn(2) ? (ulong)entry.Payload.Length : random.NextUInt64() >> (1 + random.Next(63));
                        byte[] extra = new byte[20];
                        extra[0] = 1;
                        extra[2] = 16;
                        BinaryPrimitives.WriteUInt64LittleEndian(extra.AsSpan(4), uncompressed);
                        BinaryPrimitives.WriteUInt64LittleEndian(extra.AsSpan(12), compressed);
                        entry.CentralExtra = [.. ZipModel.RemoveExtra(entry.CentralExtra, 1), .. extra];
                        entry.CentralUncompressedSize = entry.CentralCompressedSize = uint.MaxValue;
                        if (random.OneIn(2))
                        {
                            entry.LocalExtra = [.. ZipModel.RemoveExtra(entry.LocalExtra, 1), .. extra];
                            entry.LocalUncompressedSize = entry.LocalCompressedSize = uint.MaxValue;
                        }

                        entry.CentralVersionNeeded = 45;
                    }

                    break;
            }
        }

        public static void RatioBomb(ZipModel model, MutationContext context)
        {
            FuzzRandom random = context.Random;
            ZipEntryModel? entry = PickAny(model, random);
            if (entry is null)
            {
                return;
            }

            int budget = Math.Max(16, context.MaxLength / 2);
            int maxMatches = Math.Min(MaxBombMatches, Math.Max(1, (budget * 8 - 16) / 13));
            int matches = random.OneIn(2) ? maxMatches : 1 + random.Next(maxMatches);
            byte[] payload = DeflateWriter.ZeroBomb(matches);
            ulong inflated = 1UL + (ulong)matches * DeflateWriter.MatchLength;
            uint crc = ZipModel.CrcOfZeros(inflated);
            if (random.Next(3) == 0)
            {
                // The ratio the headers claim is not the ratio of the data.
                inflated = random.OneIn(2) ? 0xFFFFFFFF : (ulong)(1 + random.Next((1 << 20) - 1));
            }

            entry.Payload = payload;
            entry.Descriptor = null;
            entry.LocalMethod = entry.CentralMethod = 8;
            entry.LocalCompressedSize = entry.CentralCompressedSize = (uint)payload.Length;
            entry.LocalUncompressedSize = entry.CentralUncompressedSize = (uint)inflated;
            entry.LocalCrc = entry.CentralCrc = crc;
            entry.LocalExtra = ZipModel.RemoveExtra(entry.LocalExtra, 1);
            entry.CentralExtra = ZipModel.RemoveExtra(entry.CentralExtra, 1);
            entry.LocalFlags = entry.CentralFlags = (ushort)(entry.CentralFlags & ~0x0009);
        }

        public static void CorruptPayload(ZipModel model, MutationContext context)
        {
            FuzzRandom random = context.Random;
            List<ZipEntryModel> candidates = [.. model.Entries.Where(static entry => entry.HasLocal && entry.Payload.Length > 0)];
            if (candidates.Count == 0)
            {
                return;
            }

            ZipEntryModel entry = candidates[random.Next(candidates.Count)];
            entry.Payload = ByteMutators.All[random.Next(ByteMutators.All.Count)].Mutate(entry.Payload, context);
            if (random.OneIn(2))
            {
                entry.LocalCompressedSize = entry.CentralCompressedSize = (uint)entry.Payload.Length;
            }
        }

        public static void ArchiveLayout(ZipModel model, MutationContext context)
        {
            FuzzRandom random = context.Random;
            switch (random.Next(9))
            {
                case 0:
                    model.TruncateTo = random.Next(model.Write().Length + 1);
                    break;
                case 1:
                    model.Prefix = random.OneIn(2) ? [(byte)'M', (byte)'Z', .. RandomBytes(random, random.Next(64))] : RandomBytes(random, 1 + random.Next(64));
                    break;
                case 2:
                    model.Suffix = RandomBytes(random, 1 + random.Next(64));
                    break;
                case 3:
                    // An end record inside the comment: a reader that scans from the end finds the real one, one that scans from the start the fake one.
                    model.Comment = [.. model.Comment, 0x50, 0x4B, 5, 6, .. RandomBytes(random, 18)];
                    break;
                case 4:
                    // A second end record after the first.
                    model.Suffix = [0x50, 0x4B, 5, 6, .. new byte[8], .. Le32((uint)random.Next(1 << 16)), .. Le32((uint)random.Next(1 << 16)), 0, 0];
                    break;
                case 5:
                    model.OmitCentralDirectory = true;
                    break;
                case 6:
                    model.OmitEnd = true;
                    break;
                case 7:
                    model.GapBeforeCentral = RandomBytes(random, 1 + random.Next(32));
                    break;
                default:
                    ZipEntryModel? entry = PickAny(model, random);
                    if (entry is not null)
                    {
                        entry.GapBefore = RandomBytes(random, 1 + random.Next(32));
                    }

                    break;
            }
        }

        public static void BadDescriptor(ZipModel model, MutationContext context)
        {
            FuzzRandom random = context.Random;
            ZipEntryModel? entry = PickAny(model, random);
            if (entry is null || !entry.HasLocal)
            {
                return;
            }

            switch (random.Next(5))
            {
                case 0:
                    // The flag without a descriptor.
                    entry.LocalFlags |= 0x0008;
                    entry.CentralFlags |= 0x0008;
                    entry.Descriptor = null;
                    break;
                case 1:
                    // A descriptor without the flag.
                    entry.Descriptor = [0x50, 0x4B, 7, 8, .. RandomBytes(random, 12)];
                    entry.LocalFlags = (ushort)(entry.LocalFlags & ~0x0008);
                    break;
                case 2:
                    // A descriptor with the sizes of a Zip64 archive in a 32-bit entry.
                    entry.Descriptor = [0x50, 0x4B, 7, 8, .. RandomBytes(random, 20)];
                    entry.LocalFlags |= 0x0008;
                    entry.CentralFlags |= 0x0008;
                    break;
                case 3:
                    // A descriptor without a signature.
                    entry.Descriptor = RandomBytes(random, 12);
                    entry.LocalFlags |= 0x0008;
                    entry.CentralFlags |= 0x0008;
                    break;
                default:
                    // A descriptor that disagrees with the central directory.
                    entry.Descriptor = [0x50, 0x4B, 7, 8, .. Le32(entry.CentralCrc ^ 1), .. Le32((uint)random.Next(1 << 20)), .. Le32((uint)random.Next(1 << 20))];
                    entry.LocalFlags |= 0x0008;
                    entry.CentralFlags |= 0x0008;
                    entry.LocalCrc = entry.LocalCompressedSize = entry.LocalUncompressedSize = 0;
                    break;
            }
        }

        private static readonly ushort[] s_methods = [0, 1, 6, 8, 9, 12, 14, 18, 19, 93, 95, 96, 97, 98, 99, 0xFFFF];

        private static byte[] Le32(uint value)
        {
            byte[] bytes = new byte[4];
            BinaryPrimitives.WriteUInt32LittleEndian(bytes, value);
            return bytes;
        }

        private static ushort Interesting16(FuzzRandom random)
        {
            return random.OneIn(3) ? (ushort)random.Next(65536) : (ushort)ByteMutators.InterestingValues[random.Next(ByteMutators.InterestingValues.Length)];
        }

        private static ushort LieAbout(int actual, FuzzRandom random)
        {
            return random.Next(6) switch
            {
                0 => 0,
                1 => 0xFFFF,
                2 => (ushort)(actual + 1 + random.Next(8)),
                3 => (ushort)Math.Max(0, actual - 1 - random.Next(8)),
                4 => (ushort)(actual * 2),
                _ => (ushort)random.Next(65536),
            };
        }

        private static (int First, int Second) TwoDistinct(int count, FuzzRandom random)
        {
            int first = random.Next(count);
            int second = random.Next(count - 1);
            return (first, second >= first ? second + 1 : second);
        }

        private static Side PickSide(FuzzRandom random)
        {
            return random.Next(4) switch
            {
                0 => Side.Local,
                1 => Side.Central,
                _ => Side.Both,
            };
        }

        private static void Set(Side side, Action local, Action central)
        {
            if (side != Side.Central)
            {
                local();
            }

            if (side != Side.Local)
            {
                central();
            }
        }

        private static ZipEntryModel? PickAny(ZipModel model, FuzzRandom random)
        {
            return model.Entries.Count == 0 ? null : model.Entries[random.Next(model.Entries.Count)];
        }

        /// <summary>An entry that has its own local record and no deliberate inconsistency that a rewrite would hide.</summary>
        private static ZipEntryModel? PickReadable(ZipModel model, FuzzRandom random)
        {
            List<ZipEntryModel> candidates = [.. model.Entries.Where(static entry => entry.HasLocal && entry.OffsetOverride is null)];
            return candidates.Count == 0 ? null : candidates[random.Next(candidates.Count)];
        }

        private static void InsertEntry(ZipModel model, ZipEntryModel entry, FuzzRandom random)
        {
            int slot = random.Next(model.Entries.Count + 1);
            foreach (ZipEntryModel other in model.Entries.Where(other => other.LocalSlot >= slot))
            {
                other.LocalSlot++;
            }

            entry.LocalSlot = slot;
            model.Entries.Insert(random.Next(model.Entries.Count + 1), entry);
        }

        /// <summary>A name that differs from <paramref name="name"/>, is ASCII and a legal path of a package.</summary>
        private static byte[] ReadableName(byte[] name, FuzzRandom random)
        {
            string text = Encoding.Latin1.GetString(name);
            int dot = text.LastIndexOf('.');
            string stem = dot > 0 ? text[..dot] : text;
            string extension = dot > 0 ? text[dot..] : string.Empty;
            string changed = random.Next(5) switch
            {
                0 => "copy/" + text,
                1 => stem + "2" + extension,
                2 => stem + "_x" + extension,
                3 => text.ToUpperInvariant(),
                _ => stem + (extension.Length == 0 ? ".bin" : ".xml"),
            };
            return changed.Length > 200 ? Encoding.Latin1.GetBytes(changed[..200]) : Encoding.Latin1.GetBytes(changed);
        }

        private static byte[]? ContentOf(ZipEntryModel entry)
        {
            if ((entry.LocalFlags & 0x0001) != 0)
            {
                return null;
            }

            if (entry.LocalMethod == 0)
            {
                return entry.Payload;
            }

            if (entry.LocalMethod != 8)
            {
                return null;
            }

            try
            {
                using var input = new MemoryStream(entry.Payload, writable: false);
                using var inflate = new DeflateStream(input, CompressionMode.Decompress);
                byte[] buffer = new byte[MaxInflated + 1];
                int total = 0;
                while (total < buffer.Length)
                {
                    int read = inflate.Read(buffer, total, buffer.Length - total);
                    if (read == 0)
                    {
                        break;
                    }

                    total += read;
                }

                return total > MaxInflated ? null : buffer[..total];
            }
            catch (InvalidDataException)
            {
                return null;
            }
            catch (IOException)
            {
                return null;
            }
        }

        private static bool LooksLikeXml(ZipEntryModel entry, byte[] content)
        {
            string name = Encoding.Latin1.GetString(entry.CentralName);
            if (name.EndsWith(".xml", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".rels", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            ReadOnlySpan<byte> trimmed = content.AsSpan().TrimStart((byte)' ');
            return !trimmed.IsEmpty && trimmed[0] == (byte)'<';
        }

        private static byte[] RandomBytes(FuzzRandom random, int length)
        {
            byte[] bytes = new byte[length];
            random.NextBytes(bytes);
            return bytes;
        }

        private static byte[] AsciiBytes(FuzzRandom random, int length)
        {
            byte[] bytes = new byte[length];
            for (int i = 0; i < length; i++)
            {
                bytes[i] = (byte)(0x20 + random.Next(0x5F));
            }

            return bytes;
        }

        private enum Side
        {
            Local,
            Central,
            Both,
        }
    }
}
