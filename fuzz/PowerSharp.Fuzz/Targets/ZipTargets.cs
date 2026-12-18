// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;
using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Fuzz.Mutators;
using PowerSharp.Packaging.Opc;
using PowerSharp.Packaging.Zip;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Limits;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Fuzz.Targets;

/// <summary>
/// The ZIP pre-scan (T06.13.01, TR-PKG-016): <see cref="ZipPackageReader.Open(Stream, OperationScope, ZipRecoveryMode)"/> with recovery off reads the
/// end records and the central directory and makes the verdicts about the entries (offsets, overlap, names, encryption, methods), the way every
/// package open does. The target judges what the pre-scan decided: the entries that it calls readable lie inside the archive, overlap nothing,
/// are not duplicates up to ASCII case and have names that map to parts.
/// </summary>
/// <remarks>
/// The input is a ZIP archive, so the engine mutates it with the ZIP mutator of chapter 36 (<see cref="ZipMutator"/>). The seeds are
/// <see cref="ZipFuzz.Seeds"/>: conforming packages and the bomb corpus (a ratio bomb, entries that share one record, a Zip64 entry count that the
/// directory cannot hold, an archive inside an archive), plus damaged archives for the recovery path. A rejected archive is a
/// <c>PowerSharpException</c> and ends the run as an accepted failure.
/// </remarks>
internal sealed class ZipPrescanTarget : IFuzzTarget
{
    /// <inheritdoc />
    public string Name => "zip-prescan";

    /// <inheritdoc />
    public FuzzInputFormat InputFormat => FuzzInputFormat.Zip;

    /// <inheritdoc />
    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => ZipFuzz.Seeds;

    /// <inheritdoc />
    public IReadOnlyList<string> Dictionary => ZipFuzz.Dictionary;

    /// <inheritdoc />
    public bool CheckDeterminism => true;

    /// <inheritdoc />
    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        using var stream = new MemoryStream(input.ToArray(), writable: false);
        using var reader = ZipPackageReader.Open(stream, scope, ZipRecoveryMode.Off);
        string directory = ZipFuzz.JudgeEntries(reader, stream.Length, scope);
        if (reader.WasRecovered)
        {
            throw new InvalidOperationException("The reader recovered the entry list with recovery off.");
        }

        return new FuzzRunResult(reader.Entries.Count, TextInput.Ok, ZipFuzz.HashOf(directory));
    }
}

/// <summary>
/// Entry reading (T06.13.01, TR-PKG-005, TR-PKG-016): opens an archive with recovery on failure, then reads every entry that the pre-scan calls
/// readable to its end through <see cref="ZipPackageReader.OpenEntry"/>, the stack of the range, the decompressor, the decompression monitor and the
/// CRC check. A damaged entry or an exceeded limit (a <c>PowerSharpException</c>) ends that entry only, so the entries behind it are read too. The
/// target judges the limits: no entry returns more bytes than <c>MaxEntryUncompressedBytes</c>, none beyond the grace size returns more than
/// <c>MaxCompressionRatio</c> times its compressed size, and all together stay below <c>MaxTotalUncompressedBytes</c>, whatever the headers declare.
/// </summary>
internal sealed class ZipEntriesTarget : IFuzzTarget
{
    /// <inheritdoc />
    public string Name => "zip-entries";

    /// <inheritdoc />
    public FuzzInputFormat InputFormat => FuzzInputFormat.Zip;

    /// <inheritdoc />
    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => ZipFuzz.Seeds;

    /// <inheritdoc />
    public IReadOnlyList<string> Dictionary => ZipFuzz.Dictionary;

    /// <inheritdoc />
    public bool CheckDeterminism => true;

    /// <inheritdoc />
    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        return ZipFuzz.OpenAndRead(input, scope, ZipRecoveryMode.OnFailure);
    }
}

/// <summary>
/// Recovery (T06.13.01, FR-PKG-080 to FR-PKG-084, TR-PKG-016): opens an archive with <see cref="ZipRecoveryMode.Always"/>, so the entry list is rebuilt from
/// the local file headers (PS0615) whatever the central directory says, and reads every entry that results. The target judges the recovered list like
/// any other and requires that a list reported as recovered is not empty.
/// </summary>
internal sealed class ZipRecoveryTarget : IFuzzTarget
{
    /// <inheritdoc />
    public string Name => "zip-recovery";

    /// <inheritdoc />
    public FuzzInputFormat InputFormat => FuzzInputFormat.Zip;

    /// <inheritdoc />
    public IReadOnlyList<ReadOnlyMemory<byte>> Seeds => ZipFuzz.Seeds;

    /// <inheritdoc />
    public IReadOnlyList<string> Dictionary => ZipFuzz.Dictionary;

    /// <inheritdoc />
    public bool CheckDeterminism => true;

    /// <inheritdoc />
    public FuzzRunResult Run(ReadOnlySpan<byte> input, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        return ZipFuzz.OpenAndRead(input, scope, ZipRecoveryMode.Always);
    }
}

/// <summary>What the ZIP targets and the targets that open packages share: the seed archives, the checks of an opened archive and a few small writers.</summary>
internal static class ZipFuzz
{
    /// <summary>The input length that the engine cuts to by default; seeds are kept below it.</summary>
    public const int SeedLimit = 4096;

    /// <summary>The label of a run that read an archive and every entry without an exception of the library.</summary>
    public const string Recovered = "recovered";

    /// <summary>The label of a run in which at least one entry failed with a <c>PowerSharpException</c>.</summary>
    public const string EntryError = "entry-error";

    /// <summary>The label of a run that ended in a defect of the library that this target found and that is reported to the owner of the code (<see cref="IsReservedPrefixDefect"/>).</summary>
    public const string KnownDefect = "known-defect";

    private const int ReadBufferLength = 16 * 1024;

    private static readonly Lazy<IReadOnlyList<ReadOnlyMemory<byte>>> s_seeds = new(CreateSeeds);

    /// <summary>Gets the seed archives: conforming packages, the bomb corpus of chapter 5 and damaged archives (all below <see cref="SeedLimit"/>).</summary>
    public static IReadOnlyList<ReadOnlyMemory<byte>> Seeds => s_seeds.Value;

    /// <summary>Gets the tokens of ZIP archives that the text mutators insert (the signatures and the names of a package).</summary>
    public static IReadOnlyList<string> Dictionary { get; } =
    [
        "PK\u0003\u0004", "PK\u0001\u0002", "PK\u0005\u0006", "PK\u0006\u0006", "PK\u0006\u0007", "PK\a\b",
        "[Content_Types].xml", "_rels/.rels", "ppt/presentation.xml", "docProps/core.xml", "../", "ppt/",
    ];

    /// <summary>The content types stream of the seed packages.</summary>
    public const string ContentTypesText = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/ppt/presentation.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.presentationml.presentation.main+xml\"/></Types>";

    /// <summary>The package relationships of the seed packages.</summary>
    public const string PackageRelationshipsText = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\"><Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"ppt/presentation.xml\"/></Relationships>";

    /// <summary>The main part of the seed packages.</summary>
    public const string PresentationText = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<p:presentation xmlns:p=\"http://schemas.openxmlformats.org/presentationml/2006/main\" xmlns:a=\"http://schemas.openxmlformats.org/drawingml/2006/main\"><p:sldIdLst/></p:presentation>";

    /// <summary>Opens an archive with a recovery mode, judges its entries, reads every readable entry and judges what the reading produced.</summary>
    /// <param name="input">The archive.</param>
    /// <param name="scope">The operation scope of the run.</param>
    /// <param name="recovery">The recovery mode.</param>
    /// <returns>The elements are the entries of the list; the digest describes the list and what each entry produced.</returns>
    /// <exception cref="InvalidOperationException">The archive was accepted and something that the pre-scan or the readers promise does not hold.</exception>
    public static FuzzRunResult OpenAndRead(ReadOnlySpan<byte> input, OperationScope scope, ZipRecoveryMode recovery)
    {
        using var stream = new MemoryStream(input.ToArray(), writable: false);
        using var reader = ZipPackageReader.Open(stream, scope, recovery);
        if (reader.WasRecovered && reader.Entries.Count == 0)
        {
            throw new InvalidOperationException("The reader reports a recovered entry list that is empty.");
        }

        string directory = JudgeEntries(reader, stream.Length, scope);
        var summary = new StringBuilder(directory);
        bool failed = ReadEntries(reader, scope, summary);
        string outcome = failed ? EntryError : reader.WasRecovered ? Recovered : TextInput.Ok;
        return new FuzzRunResult(reader.Entries.Count, outcome, HashOf(summary.ToString()));
    }

    /// <summary>
    /// Tells whether an exception is the one that the readers of XML parts throw for an element whose prefix is <c>xmlns</c>, such as <c>&lt;xmlns:x/&gt;</c>:
    /// <see cref="System.Xml.XmlReader"/> accepts the name, the <see cref="System.Xml.XmlWriter"/> that copies the element (for the preserved elements of the
    /// core properties and of markup compatibility) refuses it with an <see cref="ArgumentException"/>, which is not one of the exceptions that a reader
    /// of damaged input throws. The defect was found by the targets of T06.13.02 and T06.13.03 and reported on them; the targets report the run as
    /// <see cref="KnownDefect"/> until the readers reject the name as <see cref="System.Xml.XmlException"/>.
    /// </summary>
    /// <param name="exception">The exception.</param>
    /// <returns><see langword="true"/> for the exception of the reserved prefix.</returns>
    public static bool IsReservedPrefixDefect(ArgumentException exception)
    {
        return exception.Message.Contains("\"xmlns\" is reserved", StringComparison.Ordinal);
    }

    /// <summary>Gets a hash of the input bytes (FNV-1a) that targets use to choose their options, so that the choice is a function of the input and a mutation of the input can change it.</summary>
    /// <param name="input">The input.</param>
    /// <returns>The hash.</returns>
    public static uint Fnv(ReadOnlySpan<byte> input)
    {
        uint hash = 2166136261;
        foreach (byte value in input)
        {
            hash = (hash ^ value) * 16777619;
        }

        return hash;
    }

    /// <summary>Gets the hash of a text as hexadecimal: the digest of a run that has more to say than a label.</summary>
    /// <param name="text">The text.</param>
    /// <returns>SHA-256 as 64 uppercase hexadecimal characters.</returns>
    public static string HashOf(string text)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text)));
    }

    /// <summary>
    /// Judges the entry list that an opened archive offers: what the verdicts of the pre-scan promise for the entries that they call readable.
    /// </summary>
    /// <param name="reader">The reader.</param>
    /// <param name="length">The length of the archive.</param>
    /// <param name="scope">The operation scope, for the limits.</param>
    /// <returns>A canonical text that describes the entry list.</returns>
    /// <exception cref="InvalidOperationException">A promise does not hold.</exception>
    public static string JudgeEntries(ZipPackageReader reader, long length, OperationScope scope)
    {
        IReadOnlyList<ZipPackageEntry> entries = reader.Entries;
        if (entries.Count > scope.Limits.MaxPackageEntries)
        {
            throw new InvalidOperationException(Invariant($"The archive has {entries.Count} entries, more than MaxPackageEntries {scope.Limits.MaxPackageEntries}."));
        }

        var text = new StringBuilder();
        var names = new HashSet<string>(StringComparer.Ordinal);
        List<(long Start, long End, int Index)> ranges = [];
        for (int i = 0; i < entries.Count; i++)
        {
            ZipPackageEntry entry = entries[i];
            if (entry.Index != i)
            {
                throw new InvalidOperationException(Invariant($"Entry {i} has the index {entry.Index}."));
            }

            // The length of the local extra field is asked only for the entries whose local header the pre-scan has read: for the others the offset may
            // lie anywhere, and GetLocalExtraFieldLength seeks to it, which a MemoryStream refuses from 2 GiB on (found by this target; reported on T06.13.01).
            int extra = entry.IsReadable ? reader.GetLocalExtraFieldLength(entry) : -1;
            if (extra is < -1 or > ushort.MaxValue)
            {
                throw new InvalidOperationException(Invariant($"Entry {i} reports the local extra field length {extra}."));
            }

            _ = text.Append(CultureInfo.InvariantCulture, $"{i}|{entry.Name.Length}|{HashOf(entry.Name)}|{entry.Method}|{entry.Crc32}|{entry.CompressedSize}|{entry.UncompressedSize}|{entry.LocalHeaderOffset}|{entry.DataOffset}|{entry.IsFolder}|{entry.IsReadable}|{extra}\n");

            if (!entry.IsReadable)
            {
                if (entry.DataOffset != -1)
                {
                    throw new InvalidOperationException(Invariant($"The unreadable entry {i} has the data offset {entry.DataOffset}."));
                }

                continue;
            }

            if (entry.IsFolder)
            {
                throw new InvalidOperationException(Invariant($"The folder item {i} is readable."));
            }

            if (entry.Method is not (0 or 8 or 9))
            {
                throw new InvalidOperationException(Invariant($"The readable entry {i} has the method {entry.Method}."));
            }

            if (!IsItemName(entry.Name))
            {
                throw new InvalidOperationException(Invariant($"The readable entry {i} has a name that cannot map to a part."));
            }

            if (!names.Add(AsciiLower(entry.Name)))
            {
                throw new InvalidOperationException(Invariant($"The readable entry {i} repeats the name of another readable entry up to ASCII case."));
            }

            long end = entry.DataOffset + entry.CompressedSize;
            if (entry.LocalHeaderOffset < 0 || entry.DataOffset < entry.LocalHeaderOffset + 30 || entry.CompressedSize < 0 || end > length || end < entry.DataOffset)
            {
                throw new InvalidOperationException(Invariant($"The readable entry {i} is not inside the archive: header {entry.LocalHeaderOffset}, data {entry.DataOffset} + {entry.CompressedSize}, length {length}."));
            }

            ranges.Add((entry.LocalHeaderOffset, end, i));
        }

        ranges.Sort(static (left, right) => left.Start != right.Start ? left.Start.CompareTo(right.Start) : left.Index.CompareTo(right.Index));
        for (int i = 1; i < ranges.Count; i++)
        {
            if (ranges[i].Start < ranges[i - 1].End)
            {
                throw new InvalidOperationException(Invariant($"The readable entries {ranges[i - 1].Index} and {ranges[i].Index} overlap."));
            }
        }

        foreach (ZipPackageEntry entry in entries.Where(static e => e.IsReadable))
        {
            if (!reader.TryGetEntry(entry.Name, out ZipPackageEntry? found) || !found.IsReadable)
            {
                throw new InvalidOperationException(Invariant($"The readable entry {entry.Index} is not found by its name."));
            }
        }

        return text.ToString();
    }

    /// <summary>
    /// Reads every readable entry to its end and judges the limits on what was produced. An exception of the library ends that entry only.
    /// </summary>
    /// <param name="reader">The reader.</param>
    /// <param name="scope">The operation scope, for the limits.</param>
    /// <param name="summary">Receives, per entry, the bytes produced, their hash and the code of the failure.</param>
    /// <returns><see langword="true"/> when at least one entry failed with an exception of the library.</returns>
    /// <exception cref="InvalidOperationException">An entry produced more than its limits allow.</exception>
    public static bool ReadEntries(ZipPackageReader reader, OperationScope scope, StringBuilder summary)
    {
        ResourceLimits limits = scope.Limits;
        byte[] buffer = new byte[ReadBufferLength];
        long total = 0;
        bool failed = false;
        foreach (ZipPackageEntry entry in reader.Entries)
        {
            if (!entry.IsReadable)
            {
                continue;
            }

            long produced = 0;
            string code = "-";
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            try
            {
                using Stream stream = reader.OpenEntry(entry);
                int read;
                while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
                {
                    produced += read;
                    hash.AppendData(buffer, 0, read);
                }
            }
            catch (PowerSharpException exception)
            {
                failed = true;
                code = exception.Code.Value;
            }

            total += produced;
            long allowed = Math.Max(1, entry.CompressedSize);
            if (produced > limits.MaxEntryUncompressedBytes)
            {
                throw new InvalidOperationException(Invariant($"Entry {entry.Index} produced {produced} bytes, more than MaxEntryUncompressedBytes {limits.MaxEntryUncompressedBytes}."));
            }

            if (produced > DecompressionMonitorStream.RatioGraceBytes && produced > limits.MaxCompressionRatio * allowed)
            {
                throw new InvalidOperationException(Invariant($"Entry {entry.Index} produced {produced} bytes from {entry.CompressedSize}, beyond MaxCompressionRatio {limits.MaxCompressionRatio}."));
            }

            if (total > limits.MaxTotalUncompressedBytes)
            {
                throw new InvalidOperationException(Invariant($"The entries produced {total} bytes, more than MaxTotalUncompressedBytes {limits.MaxTotalUncompressedBytes}."));
            }

            _ = summary.Append(CultureInfo.InvariantCulture, $"{entry.Index}:{produced}:{Convert.ToHexString(hash.GetHashAndReset())}:{code}\n");
        }

        return failed;
    }

    /// <summary>
    /// Tells whether an item name can map to a part (FR-PKG-035): it is not empty, has no control character and no backslash, does not start with a
    /// drive letter, and none of its slash-separated segments is empty, <c>.</c> or <c>..</c>. Written from the rule, not from the code that applies it.
    /// </summary>
    /// <param name="name">The item name.</param>
    /// <returns><see langword="true"/> when the name follows the rule.</returns>
    public static bool IsItemName(string name)
    {
        if (name.Length == 0 || (name.Length >= 2 && char.IsAsciiLetter(name[0]) && name[1] == ':'))
        {
            return false;
        }

        foreach (string segment in name.Split('/'))
        {
            if (segment.Length == 0 || segment is "." or "..")
            {
                return false;
            }
        }

        return !name.Any(static c => c is '\\' or < ' ' or (>= '\u007F' and <= '\u009F'));
    }

    /// <summary>Folds the ASCII letters of a name to lowercase and leaves every other character as it is (FR-PKG-034).</summary>
    /// <param name="name">The name.</param>
    /// <returns>The folded name.</returns>
    public static string AsciiLower(string name)
    {
        return string.Create(name.Length, name, static (span, source) =>
        {
            for (int i = 0; i < span.Length; i++)
            {
                char c = source[i];
                span[i] = char.IsAsciiLetterUpper(c) ? (char)(c + ('a' - 'A')) : c;
            }
        });
    }

    /// <summary>Formats an interpolated message with the invariant culture.</summary>
    /// <param name="message">The message.</param>
    /// <returns>The text.</returns>
    public static string Invariant(FormattableString message)
    {
        return message.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Compresses data to a raw Deflate stream, the form of a ZIP entry with the method 8.</summary>
    /// <param name="data">The data.</param>
    /// <returns>The stream.</returns>
    public static byte[] Deflate(byte[] data)
    {
        using var output = new MemoryStream();
        using (var deflate = new DeflateStream(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            deflate.Write(data);
        }

        return output.ToArray();
    }

    /// <summary>Creates an entry that stores its content.</summary>
    /// <param name="name">The item name.</param>
    /// <param name="text">The content.</param>
    /// <returns>The entry.</returns>
    public static ZipEntryModel Stored(string name, string text)
    {
        return ZipEntryModel.CreateStored(Encoding.UTF8.GetBytes(name), Encoding.UTF8.GetBytes(text));
    }

    /// <summary>Creates an entry that stores its content as it is.</summary>
    /// <param name="name">The item name.</param>
    /// <param name="data">The content.</param>
    /// <returns>The entry.</returns>
    public static ZipEntryModel StoredBytes(string name, byte[] data)
    {
        return ZipEntryModel.CreateStored(Encoding.UTF8.GetBytes(name), data);
    }

    /// <summary>Creates an entry that compresses its content with Deflate.</summary>
    /// <param name="name">The item name.</param>
    /// <param name="text">The content.</param>
    /// <returns>The entry.</returns>
    public static ZipEntryModel Deflated(string name, string text)
    {
        byte[] data = Encoding.UTF8.GetBytes(text);
        var entry = ZipEntryModel.CreateStored(Encoding.UTF8.GetBytes(name), data);
        entry.SetContent(Deflate(data), 8, data, ZipModel.Crc32(data));
        return entry;
    }

    /// <summary>Writes an archive of entries in the order given.</summary>
    /// <param name="entries">The entries.</param>
    /// <returns>The archive.</returns>
    public static byte[] Archive(params ZipEntryModel[] entries)
    {
        return Model(entries).Write();
    }

    /// <summary>Makes a model of entries in the order given.</summary>
    /// <param name="entries">The entries.</param>
    /// <returns>The model.</returns>
    public static ZipModel Model(params ZipEntryModel[] entries)
    {
        var model = new ZipModel();
        model.Entries.AddRange(entries);
        model.Renumber();
        return model;
    }

    /// <summary>Writes a small conforming package: the content types, the package relationships and the main part, stored.</summary>
    /// <returns>The archive.</returns>
    public static byte[] MinimalPackage()
    {
        return Archive(Stored("[Content_Types].xml", ContentTypesText), Stored("_rels/.rels", PackageRelationshipsText), Stored("ppt/presentation.xml", PresentationText));
    }

    private static List<ReadOnlyMemory<byte>> CreateSeeds()
    {
        List<ReadOnlyMemory<byte>> seeds = [];

        // Conforming packages: stored, Deflate, with a data descriptor and with a Zip64 end record.
        seeds.Add(MinimalPackage());
        seeds.Add(Archive(Deflated("[Content_Types].xml", ContentTypesText), Deflated("_rels/.rels", PackageRelationshipsText), Deflated("ppt/presentation.xml", PresentationText)));
        seeds.Add(DescriptorPackage());
        ZipModel zip64 = Model(Stored("[Content_Types].xml", ContentTypesText), Stored("_rels/.rels", PackageRelationshipsText));
        zip64.Zip64End = true;
        seeds.Add(zip64.Write());
        seeds.Add(Archive());
        seeds.Add(NamesAndExtraFields());

        // Entries that the pre-scan sets aside: duplicates, encryption, unknown methods, Deflate64 with a damaged stream, a name that is no part name.
        seeds.Add(UnreadableEntries());

        // The bomb corpus of chapter 5: high ratio, entries that share one record, a Zip64 count that no directory holds, an archive inside an archive.
        seeds.Add(RatioBomb(2000));
        seeds.Add(OverlappingEntries());
        foreach (byte[] bomb in CountBombs())
        {
            seeds.Add(bomb);
        }
        seeds.Add(NestedArchive());

        // Damaged archives that only recovery can read: no central directory, no end record, a cut archive, a split archive.
        ZipModel noDirectory = Model(Stored("[Content_Types].xml", ContentTypesText), Stored("_rels/.rels", PackageRelationshipsText), Stored("ppt/presentation.xml", PresentationText));
        noDirectory.OmitCentralDirectory = true;
        noDirectory.OmitEnd = true;
        seeds.Add(noDirectory.Write());
        byte[] whole = MinimalPackage();
        seeds.Add(whole.AsMemory(0, whole.Length - 30));
        ZipModel split = Model(Stored("a.xml", "<a/>"));
        split.EndDisk = 1;
        split.EndCentralDisk = 1;
        seeds.Add(split.Write());
        ZipModel prefixed = Model(Stored("a.xml", "<a/>"));
        prefixed.Prefix = "MZ\0\0stub"u8.ToArray();
        seeds.Add(prefixed.Write());

        foreach (ReadOnlyMemory<byte> seed in seeds)
        {
            if (seed.Length > SeedLimit)
            {
                throw new InvalidOperationException(Invariant($"A ZIP seed has {seed.Length} bytes, more than the {SeedLimit} that the engine keeps."));
            }
        }

        return seeds;
    }

    private static byte[] DescriptorPackage()
    {
        byte[] data = Encoding.UTF8.GetBytes(PresentationText);
        ZipEntryModel entry = StoredBytes("ppt/presentation.xml", data);
        uint crc = ZipModel.Crc32(data);

        // Flag bit 3: the local header holds zeros, the descriptor behind the data holds the CRC and the sizes.
        entry.LocalFlags = entry.CentralFlags = 0x0008;
        entry.LocalCrc = 0;
        entry.LocalCompressedSize = 0;
        entry.LocalUncompressedSize = 0;
        byte[] descriptor = new byte[16];
        BinaryPrimitives.WriteUInt32LittleEndian(descriptor, ZipModel.DescriptorSignature);
        BinaryPrimitives.WriteUInt32LittleEndian(descriptor.AsSpan(4), crc);
        BinaryPrimitives.WriteUInt32LittleEndian(descriptor.AsSpan(8), (uint)data.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(descriptor.AsSpan(12), (uint)data.Length);
        entry.Descriptor = descriptor;
        return Archive(Stored("[Content_Types].xml", ContentTypesText), entry);
    }

    private static byte[] NamesAndExtraFields()
    {
        // A name in code page 437 with the Info-ZIP Unicode Path field that gives the UTF-8 name, a name with the UTF-8 flag, an extended timestamp, a folder item and a comment.
        byte[] legacy = [.. "ppt/slides/caf"u8, 0x82, .. ".xml"u8];
        byte[] unicode = Encoding.UTF8.GetBytes("ppt/slides/caf\u00E9.xml");
        byte[] pathField = new byte[4 + 5 + unicode.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(pathField, 0x7075);
        BinaryPrimitives.WriteUInt16LittleEndian(pathField.AsSpan(2), (ushort)(5 + unicode.Length));
        pathField[4] = 1;
        BinaryPrimitives.WriteUInt32LittleEndian(pathField.AsSpan(5), ZipModel.Crc32(legacy));
        unicode.CopyTo(pathField.AsSpan(9));
        var first = ZipEntryModel.CreateStored(legacy, "<a/>"u8.ToArray());
        first.CentralExtra = pathField;
        first.LocalExtra = pathField;

        ZipEntryModel second = Stored("ppt/slides/na\u00EFve.xml", "<b/>");
        second.LocalFlags = second.CentralFlags = 0x0800;
        byte[] timestamp = [0x55, 0x54, 5, 0, 1, 0x80, 0x51, 0x4B, 0x5D];
        second.CentralExtra = timestamp;
        second.LocalExtra = timestamp;
        second.Comment = "entry comment"u8.ToArray();

        ZipEntryModel folder = Stored("ppt/", string.Empty);
        ZipModel model = Model(folder, first, second);
        model.Comment = "written by the fuzz seed builder"u8.ToArray();
        return model.Write();
    }

    private static byte[] UnreadableEntries()
    {
        ZipEntryModel encrypted = Stored("enc.xml", "<e/>");
        encrypted.LocalFlags = encrypted.CentralFlags = 0x0001;
        ZipEntryModel unknown = Stored("m99.xml", "<m/>");
        unknown.LocalMethod = unknown.CentralMethod = 99;
        ZipEntryModel deflate64 = Stored("d64.xml", "<d/>");
        deflate64.LocalMethod = deflate64.CentralMethod = 9;
        deflate64.Payload = [0x63, 0x60, 0x60, 0xF8, 0xFF, 0xFF, 0x3F, 0x03, 0x00];
        deflate64.LocalCompressedSize = deflate64.CentralCompressedSize = (uint)deflate64.Payload.Length;
        return Archive(
            Stored("a.xml", "<a/>"),
            Stored("A.xml", "<other/>"),
            encrypted,
            unknown,
            deflate64,
            Stored("bad/../x.xml", "<x/>"),
            Stored("ppt/ok.xml", "<ok/>"));
    }

    private static byte[] RatioBomb(int matches)
    {
        byte[] payload = DeflateWriter.ZeroBomb(matches);
        ulong inflated = 1UL + ((ulong)matches * DeflateWriter.MatchLength);
        ZipEntryModel entry = StoredBytes("ppt/media/zeros.bin", []);
        entry.LocalMethod = entry.CentralMethod = 8;
        entry.Payload = payload;
        entry.LocalCompressedSize = entry.CentralCompressedSize = (uint)payload.Length;
        entry.LocalUncompressedSize = entry.CentralUncompressedSize = (uint)inflated;
        entry.LocalCrc = entry.CentralCrc = ZipModel.CrcOfZeros(inflated);
        return Archive(Stored("[Content_Types].xml", ContentTypesText), entry);
    }

    /// <summary>Writes an archive with one entry that Deflate-codes a long run of zeros: the ratio bomb of chapter 5, in a size of your choice.</summary>
    /// <param name="matches">The number of 258-byte matches; the entry inflates to <c>1 + 258 * matches</c> bytes.</param>
    /// <returns>The archive.</returns>
    public static byte[] RatioBombArchive(int matches)
    {
        return RatioBomb(matches);
    }

    private static byte[] OverlappingEntries()
    {
        // Three central directory records for one local record, and one that points into the middle of it.
        ZipEntryModel owner = Stored("ppt/slides/slide1.xml", PresentationText);
        ZipEntryModel second = Stored("ppt/slides/slide2.xml", PresentationText);
        second.HasLocal = false;
        second.OffsetFrom = owner;
        ZipEntryModel third = Stored("ppt/slides/slide3.xml", PresentationText);
        third.HasLocal = false;
        third.OffsetFrom = owner;
        ZipEntryModel inside = Stored("ppt/slides/slide4.xml", PresentationText);
        inside.HasLocal = false;
        inside.OffsetOverride = 45;
        return Archive(owner, second, third, inside);
    }

    private static IEnumerable<byte[]> CountBombs()
    {
        // The end record promises 65,535 entries and the Zip64 record promises 2^40, while the directory holds two.
        ZipModel classic = Model(Stored("a.xml", "<a/>"), Stored("b.xml", "<b/>"));
        classic.EndTotalEntries = ushort.MaxValue;
        classic.EndEntriesOnDisk = ushort.MaxValue;
        yield return classic.Write();

        ZipModel zip64 = Model(Stored("a.xml", "<a/>"), Stored("b.xml", "<b/>"));
        zip64.Zip64End = true;
        zip64.Zip64Entries = 1UL << 40;
        zip64.EndTotalEntries = ushort.MaxValue;
        zip64.EndEntriesOnDisk = ushort.MaxValue;
        yield return zip64.Write();
    }

    private static byte[] NestedArchive()
    {
        // A package inside a package inside a package: the entry streams are bytes of an archive, which only a caller that opens them again would read.
        byte[] inner = MinimalPackage();
        byte[] middle = Archive(Stored("[Content_Types].xml", ContentTypesText), StoredBytes("ppt/embeddings/inner.pptx", inner));
        return Archive(Stored("[Content_Types].xml", ContentTypesText), StoredBytes("ppt/embeddings/middle.pptx", middle));
    }
}
