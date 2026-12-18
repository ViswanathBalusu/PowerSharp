// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Packaging.Cfb;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The compound file reader (T06.13.04, TR-PKG-016, spec 06 section 6.10): <see cref="CompoundFile.Open"/> reads the header, the FAT, the
/// DIFAT and the directory of the input, and the target then visits every storage and reads every stream to its end, as the PPT reader and
/// the OLE object readers do. The CFB mutator (<see cref="FuzzInputFormat.Cfb"/>) mutates the FAT chains, the directory links and sizes,
/// the DIFAT and the header fields of the seeds, so that the cycles, cuts, cross-links and sizes of a hostile file are reached.
/// </summary>
/// <remarks>
/// <para>
/// A file that cannot be opened ends the run in the <c>CorruptDocumentException</c> (PS0671) or <c>ResourceLimitExceededException</c> of the
/// reader, which the oracle accepts. A stream whose chain is damaged fails when it is first asked for, not when the file is opened (spec 06
/// section 6.10), so the target catches that failure per stream, goes on with the other streams, and reports <c>stream-error</c>; only
/// the failures of the library's own error model are caught there. A stream that reads without a failure must yield exactly the
/// <see cref="CfbStreamEntry.Length"/> bytes it declares: anything else is a finding.
/// </para>
/// <para>
/// The seeds are at most 4,096 bytes, the default input length of the engine, so a seed cannot hold a regular stream (4,096 bytes or more
/// in a chain of sectors) and a version 4 file (header sector of 4,096 bytes). The last seed is the front of a file with a regular stream;
/// <see cref="CfbSeeds.RegularStreamFile"/> builds the whole file for a campaign with a longer <c>--max-length</c>.
/// </para>
/// </remarks>
internal sealed class CfbTarget : IFuzzTarget
{
    private static readonly Lazy<IReadOnlyList<ReadOnlyMemory<byte>>> s_seeds = new(CreateSeeds);

    public string Name => "cfb";

    public FuzzInputFormat InputFormat => FuzzInputFormat.Cfb;

    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => s_seeds.Value;

    public IReadOnlyList<string> Dictionary { get; } =
    [
        CfbSeeds.Wide("Root Entry"), CfbSeeds.Wide("PowerPoint Document"), CfbSeeds.Wide("Current User"), CfbSeeds.Wide("\u0005SummaryInformation"),
        CfbSeeds.Wide("\u0005DocumentSummaryInformation"), CfbSeeds.Wide("EncryptionInfo"), CfbSeeds.Wide("EncryptedPackage"),
        CfbSeeds.Wide("WordDocument"), CfbSeeds.Wide("Workbook"), CfbSeeds.Wide("\u0001CompObj"), CfbSeeds.Wide("\u0001Ole10Native"),
        CfbSeeds.Wide("ObjectPool"), CfbSeeds.Wide("Pictures"), CfbSeeds.Wide("VBA"), CfbSeeds.Wide("_VBA_PROJECT"), CfbSeeds.Wide("Ole"),
    ];

    public bool CheckDeterminism => true;

    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        using var stream = new MemoryStream(input.ToArray(), writable: false);
        using var file = CompoundFile.Open(stream, scope);
        return ReadEverything(file);
    }

    private static FuzzRunResult ReadEverything(CompoundFile file)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[8192];
        int elements = 0;
        int failed = 0;
        var pending = new Stack<CfbStorage>();
        pending.Push(file.Root);
        Append(hash, "root:" + file.Root.Name);
        while (pending.Count > 0)
        {
            CfbStorage storage = pending.Pop();
            foreach (CfbEntry entry in storage.Entries)
            {
                elements++;
                if (entry is CfbStorage child)
                {
                    Append(hash, "storage:" + child.Name);
                    pending.Push(child);
                }
                else if (entry is CfbStreamEntry stream)
                {
                    Append(hash, "stream:" + stream.Name);
                    if (ReadStream(stream, hash, buffer))
                    {
                        elements++;
                    }
                    else
                    {
                        failed++;
                    }
                }
            }
        }

        string version = file.Version == CfbVersion.V4 ? "v4" : "v3";
        string digest = string.Concat(version, ":", Convert.ToHexString(hash.GetHashAndReset()));
        return new FuzzRunResult(elements, failed == 0 ? TextInput.Ok : "stream-error", digest);
    }

    // Reads a stream to its end. A stream that the library rejects through its own error model is a result, not a finding; a stream that
    // reads and yields another number of bytes than its length says is one.
    private static bool ReadStream(CfbStreamEntry entry, IncrementalHash hash, byte[] buffer)
    {
        try
        {
            long declared = entry.Length;
            long total = 0;
            using Stream content = entry.OpenRead();
            int read;
            while ((read = content.Read(buffer, 0, buffer.Length)) > 0)
            {
                total += read;
                hash.AppendData(buffer, 0, read);
            }

            if (total != declared)
            {
                throw new InvalidOperationException("A compound file stream yielded another number of bytes than its Length.");
            }

            Append(hash, string.Create(CultureInfo.InvariantCulture, $"length:{total}"));
            return true;
        }
        catch (PowerSharpException)
        {
            Append(hash, "failed");
            return false;
        }
    }

    private static void Append(IncrementalHash hash, string text)
    {
        byte[] bytes = Encoding.Unicode.GetBytes(text);
        hash.AppendData(BitConverter.GetBytes(bytes.Length));
        hash.AppendData(bytes);
    }

    private static IReadOnlyList<ReadOnlyMemory<byte>> CreateSeeds()
    {
        return
        [
            // A presentation: the three streams that a PowerPoint 97 file has, in the mini stream.
            CfbSeeds.Write(root =>
            {
                CfbSeeds.AddStream(root, "PowerPoint Document", CfbSeeds.Pattern(1000, 1));
                CfbSeeds.AddStream(root, "Current User", CfbSeeds.CurrentUser(0xE391C05F));
                CfbSeeds.AddStream(root, "\u0005SummaryInformation", CfbSeeds.Pattern(300, 2));
            }),

            // Nested storages: an embedded object below ObjectPool, and a stream in the root.
            CfbSeeds.Write(root =>
            {
                CfbStorage pool = root.AddStorage("ObjectPool");
                CfbStorage ole = pool.AddStorage("_1234567890");
                CfbSeeds.AddStream(ole, "\u0001Ole10Native", CfbSeeds.Pattern(200, 3));
                CfbSeeds.AddStream(ole, "\u0001CompObj", CfbSeeds.Pattern(100, 4));
                CfbSeeds.AddStream(root, "Pictures", CfbSeeds.Pattern(500, 5));
            }),

            // An encrypted OOXML package: EncryptionInfo with version 4.4 and an EncryptedPackage stream.
            CfbSeeds.Write(root =>
            {
                CfbSeeds.AddStream(root, "EncryptionInfo", CfbSeeds.EncryptionInfo(4, 4));
                CfbSeeds.AddStream(root, "EncryptedPackage", CfbSeeds.Pattern(500, 6));
            }),

            // A compound file without entries: header, FAT and a directory with the root entry only.
            CfbSeeds.Write(static _ => { }),

            // The front of a file with a regular stream of 4,096 bytes, as far as the engine's input length lets a seed go: the directory
            // and the FAT are complete, the chain of the stream is cut off.
            CfbSeeds.RegularStreamFile(4096).AsMemory(0, 4096),
        ];
    }
}

/// <summary>Builds the compound files that the CFB target and the format detector start from.</summary>
internal static class CfbSeeds
{
    private const uint EndOfChain = 0xFFFFFFFE;
    private const uint FatSector = 0xFFFFFFFD;
    private const uint Free = 0xFFFFFFFF;
    private const int SectorSize = 512;
    private const int DirectoryEntrySize = 128;

    private static readonly byte[] s_signature = [0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1];

    /// <summary>Writes a version 3 compound file with the library's writer.</summary>
    /// <param name="fill">Adds the entries to the root storage.</param>
    /// <returns>The file.</returns>
    public static byte[] Write(Action<CfbStorage> fill)
    {
        using var file = CompoundFile.Create(CfbVersion.V3);
        fill(file.Root);
        using var output = new MemoryStream();
        using OperationScope scope = NewScope();
        file.Save(output, new CfbWriteOptions(), scope);
        scope.Complete();
        return output.ToArray();
    }

    /// <summary>Makes the operation scope of seed building: default limits and no diagnostics output.</summary>
    /// <returns>The scope.</returns>
    public static OperationScope NewScope()
    {
        return new OperationScope(new ResourceLimits(), new DiagnosticsReporter(DiagnosticsSinks.Null) { EmitTelemetry = false });
    }

    /// <summary>Adds a stream with content to a storage.</summary>
    /// <param name="storage">The storage.</param>
    /// <param name="name">The name.</param>
    /// <param name="content">The content.</param>
    public static void AddStream(CfbStorage storage, string name, byte[] content)
    {
        storage.AddStream(name).SetContent(content);
    }

    /// <summary>Makes <paramref name="length"/> bytes of a pattern that differs between streams.</summary>
    /// <param name="length">The length.</param>
    /// <param name="seed">A number that selects the pattern.</param>
    /// <returns>The bytes.</returns>
    public static byte[] Pattern(int length, int seed)
    {
        byte[] bytes = new byte[length];
        for (int i = 0; i < bytes.Length; i++)
        {
            bytes[i] = (byte)(((i * 13) + seed) % 251);
        }

        return bytes;
    }

    /// <summary>Makes a <c>Current User</c> stream: a CurrentUserAtom header, the size, the header token and a filler.</summary>
    /// <param name="token">The header token: 0xE391C05F for a plain presentation, 0xF3D1C4DF for an encrypted one.</param>
    /// <returns>The stream content.</returns>
    public static byte[] CurrentUser(uint token)
    {
        byte[] bytes = new byte[40];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), 0x0FF6);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), (uint)(bytes.Length - 8));
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(8), 0x14);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(12), token);
        return bytes;
    }

    /// <summary>Makes an <c>EncryptionInfo</c> stream that starts with a version.</summary>
    /// <param name="major">The major version.</param>
    /// <param name="minor">The minor version.</param>
    /// <returns>The stream content.</returns>
    public static byte[] EncryptionInfo(ushort major, ushort minor)
    {
        byte[] bytes = new byte[64];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, major);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), minor);
        return bytes;
    }

    /// <summary>Spreads the characters of a name over two bytes each, as the directory of a compound file stores them (a token for the mutators, which insert UTF-8).</summary>
    /// <param name="name">The name.</param>
    /// <returns>The name with a NUL after every character.</returns>
    public static string Wide(string name)
    {
        return string.Concat(name.Select(static c => c + "\0"));
    }

    /// <summary>
    /// Builds a version 3 compound file by hand, independently of the library's writer: a header, one FAT sector, one directory sector with
    /// the root entry and a stream named <c>Stream</c> of <paramref name="streamLength"/> bytes, and the sectors of that stream in a chain
    /// (the stream is in regular sectors when it has 4,096 bytes or more).
    /// </summary>
    /// <param name="streamLength">The length of the stream, 1 to 65,024 (a FAT sector holds 128 entries).</param>
    /// <returns>The file: 512 bytes for each of the header, the FAT, the directory and the sectors of the stream.</returns>
    public static byte[] RegularStreamFile(int streamLength)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(streamLength, 1);
        int chain = (streamLength + SectorSize - 1) / SectorSize;
        ArgumentOutOfRangeException.ThrowIfGreaterThan(chain, (SectorSize / 4) - 2);
        byte[] file = new byte[SectorSize * (3 + chain)];

        // The header: signature, version 3.62, little endian, 512-byte and 64-byte sectors, one FAT sector, the directory at sector 1.
        s_signature.CopyTo(file, 0);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(0x18), 0x3E);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(0x1A), 3);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(0x1C), 0xFFFE);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(0x1E), 9);
        BinaryPrimitives.WriteUInt16LittleEndian(file.AsSpan(0x20), 6);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(0x2C), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(0x30), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(0x38), 4096);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(0x3C), EndOfChain);
        BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(0x44), EndOfChain);
        for (int i = 0; i < 109; i++)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(file.AsSpan(0x4C + (4 * i)), i == 0 ? 0 : Free);
        }

        // The FAT (sector 0): itself, the directory, then the chain of the stream.
        Span<byte> fat = file.AsSpan(SectorSize, SectorSize);
        for (int i = 0; i < SectorSize / 4; i++)
        {
            uint value = i switch
            {
                0 => FatSector,
                1 => EndOfChain,
                _ when i < 2 + chain - 1 => (uint)(i + 1),
                _ when i == 2 + chain - 1 => EndOfChain,
                _ => Free,
            };
            BinaryPrimitives.WriteUInt32LittleEndian(fat[(4 * i)..], value);
        }

        // The directory (sector 1): the root entry with the stream as its child, the stream, and two unused entries.
        Span<byte> directory = file.AsSpan(2 * SectorSize, SectorSize);
        WriteDirectoryEntry(directory[..DirectoryEntrySize], "Root Entry", 5, child: 1, start: EndOfChain, size: 0);
        WriteDirectoryEntry(directory.Slice(DirectoryEntrySize, DirectoryEntrySize), "Stream", 2, child: Free, start: 2, size: (ulong)streamLength);
        WriteDirectoryEntry(directory.Slice(2 * DirectoryEntrySize, DirectoryEntrySize), string.Empty, 0, child: Free, start: 0, size: 0);
        WriteDirectoryEntry(directory.Slice(3 * DirectoryEntrySize, DirectoryEntrySize), string.Empty, 0, child: Free, start: 0, size: 0);

        // The sectors of the stream.
        Pattern(streamLength, 7).CopyTo(file, 3 * SectorSize);
        return file;
    }

    private static void WriteDirectoryEntry(Span<byte> entry, string name, byte type, uint child, uint start, ulong size)
    {
        if (name.Length > 0)
        {
            _ = Encoding.Unicode.GetBytes(name, entry);
            BinaryPrimitives.WriteUInt16LittleEndian(entry[0x40..], (ushort)((name.Length + 1) * 2));
            entry[0x43] = 1;
        }

        entry[0x42] = type;
        BinaryPrimitives.WriteUInt32LittleEndian(entry[0x44..], Free);
        BinaryPrimitives.WriteUInt32LittleEndian(entry[0x48..], Free);
        BinaryPrimitives.WriteUInt32LittleEndian(entry[0x4C..], child);
        BinaryPrimitives.WriteUInt32LittleEndian(entry[0x74..], start);
        BinaryPrimitives.WriteUInt64LittleEndian(entry[0x78..], size);
    }
}
