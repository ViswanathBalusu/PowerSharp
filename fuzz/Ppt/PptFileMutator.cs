// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using PowerSharp.Fuzz.Mutators;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Ppt;

/// <summary>
/// The structure-aware mutator for PowerPoint 97-2003 files (T22.27.02, TR-PPT-007): it takes the streams out of the compound file, changes one of them and writes the file again. It changes
/// the headers and the lengths of the records of a persist object, the persist directories and the user edits, the ZLIB data of storages and metafiles, the blips and the property sets.
/// </summary>
/// <remarks>
/// A stream that grows or shrinks moves everything behind the change, and a reader that finds nothing at the old places ends at the first check. So the offsets of the user edits, of the
/// persist directories and of the blips follow a change most of the time. One in sixteen mutations is one of the compound file itself.
/// </remarks>
public sealed class PptFileMutator : IMutator
{
    private const int BombBytes = 4 * 1024 * 1024;

    private static readonly StructureOperation<PptFileModel>[] s_operations =
    [
        ObjectRecords, ObjectRecords, ObjectRecords, ObjectRecords, ObjectRecords, ObjectRecords,
        StreamRecords,
        PersistEntry, PersistEntry,
        PersistList,
        UserEditField, UserEditField,
        AppendUserEdit,
        CurrentUserField,
        ZlibBytes, ZlibBytes,
        ZlibSize,
        ZlibContent,
        PictureRecords, PictureRecords,
        PropertySetField, PropertySetField, PropertySetField,
        StreamShape,
    ];

    private readonly RecordMutator _records = new();
    private readonly CfbMutator _file = new();

    /// <inheritdoc/>
    public string Name => "ppt";

    /// <inheritdoc/>
    public MutatorKind Kind => MutatorKind.Structure;

    /// <inheritdoc/>
    public bool AppliesTo(FuzzInputFormat format)
    {
        return format == FuzzInputFormat.Ppt;
    }

    /// <inheritdoc/>
    public byte[] Mutate(ReadOnlySpan<byte> input, MutationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var model = PptFileModel.TryCreate(input);
        if (model is null || context.Random.OneIn(16))
        {
            return _file.Mutate(input, context);
        }

        model.Records = _records;
        if (!StructureBytes.Apply(model, s_operations, context))
        {
            return StructureBytes.Fallback(input, context, []);
        }

        // A file that no longer fits is no use when it is cut: the directory of a compound file can be at its end.
        byte[] output = model.Write();
        return output.Length <= context.MaxLength ? output : _file.Mutate(input, context);
    }

    /// <summary>The records of one persist object: a header, a length, the body of an atom, or a record that is removed, copied, swapped, inserted, resized or wrapped.</summary>
    private static bool ObjectRecords(PptFileModel m, MutationContext c)
    {
        List<int> places = m.PersistOffsets();
        if (places.Count == 0)
        {
            return false;
        }

        int start = StructureBytes.Pick(c.Random, places.ToArray());
        int length = PptFileModel.RecordLength(m.Data, start);
        byte[] mutated = m.Records.Mutate(m.Data.AsSpan(start, length), c);
        m.Replace(start, length, mutated, follow: !c.Random.OneIn(8));
        return true;
    }

    /// <summary>The records of the whole stream, the user edits and the directories included, without a change of the offsets.</summary>
    private static bool StreamRecords(PptFileModel m, MutationContext c)
    {
        m.Data = m.Records.Mutate(m.Data, c);
        return true;
    }

    /// <summary>An offset of a persist directory: another object, the middle of one, the directory itself, or a place outside the stream.</summary>
    private static bool PersistEntry(PptFileModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        List<int> entries = m.PersistSlots();
        if (entries.Count == 0)
        {
            return false;
        }

        int slot = entries[r.Next(entries.Count)];
        uint current = m.U32(slot);
        uint other = m.U32(entries[r.Next(entries.Count)]);
        uint[] edits = [.. m.UserEdits().Select(static offset => (uint)offset)];
        uint length = (uint)m.Data.Length;
        m.Put(slot, StructureBytes.Boundary(r, 32, [other, other, unchecked(current + 8), unchecked(current - 8), current + 1, edits[0], length, length - 8, unchecked(length - 1), 0]));
        return true;
    }

    /// <summary>The header of a run of a persist directory: its first number (20 bits) and its count (12 bits), or the length of the record.</summary>
    private static bool PersistList(PptFileModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        List<int> runs = m.PersistRuns();
        if (runs.Count == 0)
        {
            return false;
        }

        int run = runs[r.Next(runs.Count)];
        uint value = m.U32(run);
        uint id = r.OneIn(2) ? value & 0xFFFFF : StructureBytes.Boundary(r, 20, [0, 1, 2, 0xFFFFE, 0xFFFFF]);
        uint count = r.OneIn(2) ? value >> 20 : StructureBytes.Boundary(r, 12, [0, 1, (value >> 20) + 1, (value >> 20) - 1, 0xFFF]);
        m.Put(run, id | (count << 20));
        return true;
    }

    /// <summary>A field of a user edit: the edit before it, which can be itself, its directory, the document, the view or the key of the encryption.</summary>
    private static bool UserEditField(PptFileModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        List<int> edits = m.UserEdits();
        int edit = edits.Count == 0 ? -1 : edits[r.Next(edits.Count)];
        if (edit < 0 || edit + 8 + 0x1C > m.Data.Length)
        {
            return false;
        }

        uint directory = m.U32(edit + 8 + 12);
        int field = StructureBytes.Pick(r, [0, 4, 8, 8, 12, 12, 16, 20, 24]);
        m.Put(edit + 8 + field, StructureBytes.Boundary(r, 32, [(uint)edit, (uint)edits[r.Next(edits.Count)], directory, directory + 8, (uint)m.Data.Length, 0, 1, 2]));
        return true;
    }

    /// <summary>One more user edit, as an incremental save appends it: a directory that puts some objects at the place of others, and an edit that leads to the one before.</summary>
    private static bool AppendUserEdit(PptFileModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        List<int> edits = m.UserEdits();
        List<int> places = m.PersistOffsets();
        if (edits.Count == 0 || places.Count == 0 || edits[0] + 8 + 0x1C > m.Data.Length)
        {
            return false;
        }

        int count = 1 + r.Next(4);
        byte[] added = new byte[8 + (8 * count) + 8 + 0x1C];
        StructureBytes.Put(added, 2, 2, PptFileModel.PersistDirectoryType, bigEndian: false);
        StructureBytes.Put(added, 4, 4, (uint)(8 * count), bigEndian: false);
        for (int i = 0; i < count; i++)
        {
            StructureBytes.Put(added, 8 + (8 * i), 4, (uint)(1 + r.Next(places.Count + 2)) | (1u << 20), bigEndian: false);
            StructureBytes.Put(added, 12 + (8 * i), 4, (uint)places[r.Next(places.Count)], bigEndian: false);
        }

        int edit = m.Data.Length + 8 + (8 * count);
        m.Data.AsSpan(edits[0], 8 + 0x1C).CopyTo(added.AsSpan(8 + (8 * count)));
        StructureBytes.Put(added, edit - m.Data.Length + 4, 4, 0x1C, bigEndian: false);
        StructureBytes.Put(added, edit - m.Data.Length + 8 + 8, 4, (uint)edits[0], bigEndian: false);
        StructureBytes.Put(added, edit - m.Data.Length + 8 + 12, 4, (uint)m.Data.Length, bigEndian: false);
        m.Data = [.. m.Data, .. added];
        return m.TryPutCurrentEdit((uint)edit);
    }

    /// <summary>A field of the <c>Current User</c> stream: the header, the size, the token, the offset of the newest edit, the length of the name and the versions.</summary>
    private static bool CurrentUserField(PptFileModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        if (m.Find(PptFileModel.CurrentUserName) is not { Length: >= 28 } user)
        {
            return false;
        }

        (int offset, int size) = StructureBytes.Pick(r, [(0, 2), (2, 2), (4, 4), (8, 4), (12, 4), (16, 4), (16, 4), (20, 2), (22, 2), (24, 1), (25, 1)]);
        uint[] extras = [0xE391C05F, 0xF3D1C4DF, 0x14, (uint)user.Length, (uint)m.Data.Length, .. m.UserEdits().Select(static edit => (uint)edit)];
        StructureBytes.Put(user, offset, size, StructureBytes.Boundary(r, 8 * size, extras), bigEndian: false);
        return true;
    }

    /// <summary>The compressed bytes: some are changed, the data is cut, or something follows it.</summary>
    private static bool ZlibBytes(PptFileModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        if (m.PickZlib(r) is not { } data)
        {
            return false;
        }

        byte[] payload = m.Read(data);
        switch (r.Next(4))
        {
            case 0:
                // The header or the first block, where one bit changes how everything is read.
                payload[r.Next(Math.Min(payload.Length, 4))] ^= (byte)(1 << r.Next(8));
                break;
            case 1:
                payload[r.Next(payload.Length)] = (byte)StructureBytes.Boundary(r, 8);
                break;
            case 2:
                payload = payload[..r.Next(payload.Length)];
                break;
            default:
                payload = [.. payload, .. StructureBytes.RandomBytes(r, 1 + r.Next(16))];
                break;
        }

        m.ReplaceZlib(data, payload, size: null);
        return true;
    }

    /// <summary>The size that a record states for its data after it is inflated.</summary>
    private static bool ZlibSize(PptFileModel m, MutationContext c)
    {
        if (m.PickZlib(c.Random) is not { } data)
        {
            return false;
        }

        uint size = StructureBytes.U32(m.StreamOf(data), data.SizeOffset, bigEndian: false);
        m.ReplaceZlib(data, m.Read(data), StructureBytes.Boundary(c.Random, 32, [0, 1, size + 1, unchecked(size - 1), 0x40000000, 0x7FFFFFFF, 0x80000000, 0xFFFFFFFF]));
        return true;
    }

    /// <summary>The data itself, compressed again: a damaged storage or metafile, or one that inflates to far more than it is.</summary>
    private static bool ZlibContent(PptFileModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        if (m.PickZlib(r) is not { } data)
        {
            return false;
        }

        byte[] content = r.OneIn(8) ? new byte[BombBytes] : PptFileModel.Inflate(m.Read(data));
        if (content.Length == 0)
        {
            return false;
        }

        if (content.Length < BombBytes)
        {
            content = data.IsPicture || r.OneIn(4) ? m.Records.Mutate(content, c) : new CfbMutator().Mutate(content, c);
        }

        m.ReplaceZlib(data, PptFileModel.Deflate(content), r.OneIn(4) ? null : (uint)content.Length);
        return true;
    }

    /// <summary>The records of the <c>Pictures</c> stream.</summary>
    private static bool PictureRecords(PptFileModel m, MutationContext c)
    {
        if (m.Find(PptFileModel.PicturesName) is not { Length: >= 8 } pictures)
        {
            return false;
        }

        m.Set(PptFileModel.PicturesName, m.Records.Mutate(pictures, c));
        return true;
    }

    /// <summary>A field of a property set ([MS-OLEPS] 2.21): the byte order, the number and the places of the sections, the size and the count of one, or the id, the place, the type or the value of a property.</summary>
    private static bool PropertySetField(PptFileModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        byte[][] sets = [.. new[] { m.Find(PptFileModel.SummaryName), m.Find(PptFileModel.DocumentSummaryName) }.OfType<byte[]>().Where(static set => set.Length >= 48)];
        if (sets.Length == 0)
        {
            return false;
        }

        byte[] data = sets[r.Next(sets.Length)];
        int sections = (int)Math.Clamp(StructureBytes.U32(data, 24, bigEndian: false), 1, 2);
        long section = StructureBytes.U32(data, Math.Min(28 + (20 * r.Next(sections)) + 16, data.Length - 4), bigEndian: false);
        var fields = new List<(long Offset, int Size)> { (0, 2), (2, 2), (24, 4), (28 + r.Next(16), 1), (44, 4), (64, 4), (section, 4), (section + 4, 4), (section + 4, 4) };
        if (StructureBytes.Fits(data.Length, section, 16))
        {
            long count = Math.Clamp(StructureBytes.U32(data, (int)section + 4, bigEndian: false), 1, 64);
            for (int i = 0; i < 3; i++)
            {
                long entry = section + 8 + (8L * r.Next((int)count));
                fields.Add((entry, 4));
                fields.Add((entry + 4, 4));
                if (StructureBytes.Fits(data.Length, entry, 8))
                {
                    // The type, the length or the first element, and what follows it.
                    long property = section + StructureBytes.U32(data, (int)entry + 4, bigEndian: false);
                    fields.AddRange([(property, 2), (property, 4), (property + 4, 4), (property + 4, 4), (property + 8, 4), (property + 12, 4)]);
                }
            }
        }

        (long offset, int size) = fields[r.Next(fields.Count)];
        if (!StructureBytes.Fits(data.Length, offset, size))
        {
            return false;
        }

        // The types of [MS-OLEPS] 2.15 with and without the flag of a vector, and values around the length of the stream.
        uint[] extras = [0x02, 0x03, 0x05, 0x08, 0x0B, 0x0C, 0x1E, 0x1F, 0x40, 0x41, 0x47, 0x48, 0x100C, 0x101E, 0x101F, 0x2003, 1200, 1252, 65001, (uint)data.Length, (uint)data.Length - 4];
        StructureBytes.Put(data, (int)offset, size, StructureBytes.Boundary(r, 8 * size, extras), bigEndian: false);
        return true;
    }

    /// <summary>A stream that is missing, empty, cut, or that has the content of another.</summary>
    private static bool StreamShape(PptFileModel m, MutationContext c)
    {
        FuzzRandom r = c.Random;
        string name = StructureBytes.Pick(r, m.Names);
        byte[] content = m.Find(name)!;
        switch (r.Next(4))
        {
            case 0 when name != PptFileModel.DocumentName:
                m.Remove(name);
                break;
            case 1:
                m.Set(name, []);
                break;
            case 2:
                m.Set(name, m.Find(StructureBytes.Pick(r, m.Names))!);
                break;
            default:
                m.Set(name, content[..r.Next(content.Length + 1)]);
                break;
        }

        return true;
    }
}

/// <summary>The streams of a PowerPoint file, and where the offsets and the compressed data in them are.</summary>
internal sealed class PptFileModel : IStructureModel
{
    public const string DocumentName = "PowerPoint Document";
    public const string CurrentUserName = "Current User";
    public const string PicturesName = "Pictures";
    public const string SummaryName = "\u0005SummaryInformation";
    public const string DocumentSummaryName = "\u0005DocumentSummaryInformation";
    public const ushort PersistDirectoryType = 0x1772;

    private const ushort UserEditType = 0x0FF5;
    private const ushort StorageType = 0x1011;
    private const ushort BlipStoreEntryType = 0xF007;
    private const int MaxEdits = 16;

    // An entry with another name has been renamed by a mutation, to one that cannot be written perhaps.
    private static readonly string[] s_names = [DocumentName, CurrentUserName, PicturesName, SummaryName, DocumentSummaryName];

    private readonly SortedDictionary<string, byte[]> _streams = new(StringComparer.Ordinal);

    /// <summary>ZLIB data in the document stream (a storage) or in the pictures (a metafile): the record, the field with the inflated size, the start and the end of the data.</summary>
    internal readonly record struct ZlibData(bool IsPicture, int Record, int SizeOffset, int Start, int End);

    /// <summary>Gets or sets the document stream.</summary>
    public byte[] Data
    {
        get => _streams[DocumentName];
        set => _streams[DocumentName] = value;
    }

    /// <summary>Gets or sets the mutator of the records.</summary>
    public RecordMutator Records { get; set; } = new();

    /// <summary>Gets the names of the streams in ordinal order.</summary>
    public string[] Names => [.. _streams.Keys];

    /// <summary>Reads the streams of a file.</summary>
    /// <returns>The model, or <see langword="null"/> when the file cannot be opened or has no document stream.</returns>
    public static PptFileModel? TryCreate(ReadOnlySpan<byte> file)
    {
        var model = new PptFileModel();
        try
        {
            using OperationScope scope = NewScope();
            using var source = new MemoryStream(file.ToArray(), writable: false);
            using var compound = CompoundFile.Open(source, scope);
            foreach (CfbStreamEntry entry in compound.Root.Entries.OfType<CfbStreamEntry>().Where(static entry => s_names.Contains(entry.Name)))
            {
                using Stream stream = entry.OpenRead();
                byte[] content = new byte[stream.Length];
                stream.ReadExactly(content);
                model._streams[entry.Name] = content;
            }
        }
        catch (Exception exception) when (exception is PowerSharpException or IOException)
        {
            // A chain that a mutation has damaged: the mutator of the compound file goes on with it.
            return null;
        }

        return model._streams.TryGetValue(DocumentName, out byte[]? document) && document.Length >= 8 ? model : null;
    }

    /// <summary>Writes the compound file.</summary>
    public byte[] Write()
    {
        using var file = CompoundFile.Create();
        foreach ((string name, byte[] content) in _streams)
        {
            file.Root.AddStream(name).SetContent(content);
        }

        using OperationScope scope = NewScope();
        using var output = new MemoryStream();
        file.Save(output, new CfbWriteOptions(), scope);
        return output.ToArray();
    }

    public byte[]? Find(string name)
    {
        return _streams.GetValueOrDefault(name);
    }

    public void Set(string name, byte[] content)
    {
        _streams[name] = content;
    }

    public void Remove(string name)
    {
        _ = _streams.Remove(name);
    }

    public uint U32(int offset)
    {
        return StructureBytes.U32(Data, offset, bigEndian: false);
    }

    public void Put(int offset, uint value)
    {
        StructureBytes.Put(Data, offset, 4, value, bigEndian: false);
    }

    /// <summary>Gets the length of a record with its header, as far as the stream reaches.</summary>
    public static int RecordLength(byte[] data, int offset)
    {
        return (int)Math.Min(8L + StructureBytes.U32(data, offset + 4, bigEndian: false), data.Length - offset);
    }

    /// <summary>Gets the offsets of the user edits, the newest one first.</summary>
    public List<int> UserEdits()
    {
        List<int> edits = [];
        uint next = Find(CurrentUserName) is { Length: >= 20 } user ? StructureBytes.U32(user, 16, bigEndian: false) : 0;
        while (IsRecord(next, UserEditType) && next + 24 <= Data.Length && !edits.Contains((int)next) && edits.Count < MaxEdits)
        {
            edits.Add((int)next);
            next = U32((int)next + 16);
        }

        return edits;
    }

    /// <summary>Gets the offsets of the runs of the persist directories.</summary>
    public List<int> PersistRuns()
    {
        List<int> runs = [];
        WalkDirectories(runs, []);
        return runs;
    }

    /// <summary>Gets the offsets of the fields that hold the place of a persist object.</summary>
    public List<int> PersistSlots()
    {
        List<int> slots = [];
        WalkDirectories([], slots);
        return slots;
    }

    /// <summary>Gets the places of the persist objects that are in the stream.</summary>
    public List<int> PersistOffsets()
    {
        return [.. PersistSlots().Select(U32).Where(offset => StructureBytes.Fits(Data.Length, offset, 8)).Select(static offset => (int)offset).Distinct()];
    }

    /// <summary>Replaces a part of the document stream. The offsets of the user edits, of the directories and of the newest edit follow unless the caller says not.</summary>
    public void Replace(int start, int length, byte[] content, bool follow)
    {
        int delta = content.Length - length;
        if (follow && delta != 0)
        {
            // The fields are found before one of them changes, because they lead to each other.
            List<int> edits = UserEdits();
            int[] fields = [.. PersistSlots(), .. edits.Select(static edit => edit + 16), .. edits.Select(static edit => edit + 20)];
            foreach (int field in fields.Distinct())
            {
                if (U32(field) is uint offset && offset >= start + length)
                {
                    Put(field, unchecked(offset + (uint)delta));
                }
            }

            if (edits.Count > 0 && edits[0] >= start + length)
            {
                _ = TryPutCurrentEdit((uint)(edits[0] + delta));
            }
        }

        Data = StructureBytes.Splice(Data, start, length, content);
    }

    public bool TryPutCurrentEdit(uint offset)
    {
        if (Find(CurrentUserName) is not { Length: >= 20 } user)
        {
            return false;
        }

        StructureBytes.Put(user, 16, 4, offset, bigEndian: false);
        return true;
    }

    /// <summary>Picks a compressed storage or metafile.</summary>
    public ZlibData? PickZlib(FuzzRandom random)
    {
        List<ZlibData> all = [];
        foreach (int offset in PersistOffsets().Where(offset => IsRecord((uint)offset, StorageType) && StructureBytes.U16(Data, offset, bigEndian: false) >> 4 == 1))
        {
            Add(all, new ZlibData(false, offset, offset + 8, offset + 12, offset + RecordLength(Data, offset)));
        }

        if (Find(PicturesName) is { } pictures)
        {
            for (int at = 0; StructureBytes.Fits(pictures.Length, at, 8); at += RecordLength(pictures, at))
            {
                ushort head = StructureBytes.U16(pictures, at, bigEndian: false);
                if (StructureBytes.U16(pictures, at + 2, bigEndian: false) is 0xF01A or 0xF01B or 0xF01C)
                {
                    // One id or, when the instance is odd, two of them, then the header of the metafile.
                    int header = at + 8 + ((head >> 4 & 1) == 1 ? 32 : 16);
                    if (StructureBytes.Fits(pictures.Length, header, 34) && pictures[header + 32] == 0)
                    {
                        Add(all, new ZlibData(true, at, header, header + 34, at + RecordLength(pictures, at)));
                    }
                }
            }
        }

        return all.Count == 0 ? null : all[random.Next(all.Count)];
    }

    public byte[] StreamOf(ZlibData data)
    {
        return data.IsPicture ? _streams[PicturesName] : Data;
    }

    public byte[] Read(ZlibData data)
    {
        return StreamOf(data)[data.Start..data.End];
    }

    /// <summary>Replaces compressed data with the lengths and the offsets around it, and the inflated size when there is one.</summary>
    public void ReplaceZlib(ZlibData data, byte[] payload, uint? size)
    {
        byte[] stream = StreamOf(data);
        int delta = payload.Length - (data.End - data.Start);
        if (size is { } stated)
        {
            StructureBytes.Put(stream, data.SizeOffset, 4, stated, bigEndian: false);
        }

        StructureBytes.Add32(stream, data.Record + 4, delta, bigEndian: false);
        if (!data.IsPicture)
        {
            Replace(data.Start, data.End - data.Start, payload, follow: true);
            return;
        }

        StructureBytes.Put(stream, data.SizeOffset + 28, 4, (uint)payload.Length, bigEndian: false);
        _streams[PicturesName] = StructureBytes.Splice(stream, data.Start, data.End - data.Start, payload);

        // The entries of the blip store have the size and the offset of each blip.
        foreach (RecordModel.Node node in new RecordModel(Data).Nodes.Where(static node => node.Type == BlipStoreEntryType && node.End - node.Offset >= 8 + 36))
        {
            uint place = U32(node.Offset + 8 + 28);
            if (place == data.Record)
            {
                StructureBytes.Add32(Data, node.Offset + 8 + 20, delta, bigEndian: false);
            }
            else if (place > data.Record)
            {
                StructureBytes.Add32(Data, node.Offset + 8 + 28, delta, bigEndian: false);
            }
        }
    }

    /// <summary>Inflates data as far as it is valid.</summary>
    public static byte[] Inflate(byte[] data)
    {
        using var output = new MemoryStream();
        try
        {
            using var zlib = new ZLibStream(new MemoryStream(data, writable: false), CompressionMode.Decompress);
            byte[] buffer = new byte[4096];
            for (int read; output.Length < 1 << 20 && (read = zlib.Read(buffer)) > 0;)
            {
                output.Write(buffer, 0, read);
            }
        }
        catch (InvalidDataException)
        {
            // What came before the damage is enough to go on from.
        }

        return output.ToArray();
    }

    public static byte[] Deflate(byte[] data)
    {
        using var output = new MemoryStream();
        using (var zlib = new ZLibStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            zlib.Write(data);
        }

        return output.ToArray();
    }

    private static void Add(List<ZlibData> all, ZlibData data)
    {
        if (data.End > data.Start)
        {
            all.Add(data);
        }
    }

    private bool IsRecord(uint offset, ushort type)
    {
        return StructureBytes.Fits(Data.Length, offset, 8) && StructureBytes.U16(Data, (int)offset + 2, bigEndian: false) == type;
    }

    private void WalkDirectories(List<int> runs, List<int> slots)
    {
        HashSet<uint> seen = [];
        foreach (int edit in UserEdits())
        {
            uint directory = U32(edit + 20);
            if (!IsRecord(directory, PersistDirectoryType) || !seen.Add(directory))
            {
                continue;
            }

            int end = (int)directory + RecordLength(Data, (int)directory);
            for (int at = (int)directory + 8; at + 4 <= end;)
            {
                runs.Add(at);
                uint count = U32(at) >> 20;
                at += 4;
                for (uint i = 0; i < count && at + 4 <= end; i++, at += 4)
                {
                    slots.Add(at);
                }
            }
        }
    }

    private static OperationScope NewScope()
    {
        return new OperationScope(ResourceLimits.Untrusted, new DiagnosticsReporter(DiagnosticsSinks.Null));
    }
}
