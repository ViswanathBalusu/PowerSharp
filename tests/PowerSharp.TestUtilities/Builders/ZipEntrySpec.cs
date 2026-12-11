// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.IO.Compression;
using System.Text;

namespace PowerSharp.Testing.Builders;

/// <summary>How <see cref="ZipEntrySpec"/> produces the payload of a Deflate (method 8) entry.</summary>
public enum ZipDeflateMode
{
    /// <summary>Compress with <see cref="DeflateStream"/>. The bytes depend on the runtime's zlib.</summary>
    Compressed,

    /// <summary>Wrap the data in uncompressed Deflate blocks (RFC 1951 BTYPE 00). The bytes are fixed by the standard.</summary>
    StoredBlocks,
}

/// <summary>
/// Describes one entry of a ZIP archive field by field (FR-TST-321). Every value that a conforming writer
/// would compute has a default; a property set to a value is written exactly, whether or not it is
/// consistent with the rest of the entry. <see cref="ZipBuilder"/> turns specs into bytes. Per PKWARE APPNOTE
/// the local header carries the values of 4.3.7 and the central directory the values of 4.3.12.
/// </summary>
/// <remarks>
/// Rule for the paired properties: <see cref="Method"/>, <see cref="Flags"/> and <see cref="VersionNeeded"/>
/// apply to both headers and have a <c>Central</c> override; <see cref="Crc32"/>, <see cref="CompressedSize"/>
/// and <see cref="UncompressedSize"/> describe the central directory (and the local header unless a data
/// descriptor is used) and have a <c>Local</c> override.
/// </remarks>
public sealed class ZipEntrySpec
{
    /// <summary>The Stored method (no compression).</summary>
    public const ushort MethodStored = 0;

    /// <summary>The Deflate method.</summary>
    public const ushort MethodDeflate = 8;

    /// <summary>General purpose flag bit 3: sizes and CRC follow the data in a data descriptor.</summary>
    public const ushort FlagDataDescriptor = 0x0008;

    /// <summary>General purpose flag bit 11: the name and comment are UTF-8.</summary>
    public const ushort FlagUtf8 = 0x0800;

    private byte[] _nameBytes;
    private byte[] _data;

    /// <summary>Initializes an entry whose name is given as raw bytes.</summary>
    /// <param name="nameBytes">The name exactly as stored (any encoding, any byte values).</param>
    /// <param name="data">The uncompressed content.</param>
    public ZipEntrySpec(byte[] nameBytes, byte[] data)
    {
        _nameBytes = nameBytes ?? throw new ArgumentNullException(nameof(nameBytes));
        _data = data ?? throw new ArgumentNullException(nameof(data));
    }

    /// <summary>Initializes an entry with a UTF-8 name. Bit 11 is set by default when the name is not ASCII.</summary>
    /// <param name="name">The entry name.</param>
    /// <param name="data">The uncompressed content.</param>
    public ZipEntrySpec(string name, byte[] data)
        : this(Encoding.UTF8.GetBytes(name ?? throw new ArgumentNullException(nameof(name))), data)
    {
        NameIsUtf8 = true;
    }

    /// <summary>Gets or sets the name bytes of the local header (and of the central directory unless <see cref="CentralNameBytes"/> is set).</summary>
    public byte[] NameBytes
    {
        get => _nameBytes;
        set => _nameBytes = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>Gets or sets the name bytes of the central directory entry, to build a name that differs from the local one.</summary>
    public byte[]? CentralNameBytes { get; set; }

    /// <summary>Gets or sets whether the name is UTF-8 text; with the default <see cref="Flags"/> this sets bit 11 when the name has non-ASCII bytes.</summary>
    public bool NameIsUtf8 { get; set; }

    /// <summary>Gets or sets the uncompressed content, which CRC, size and compression defaults are computed from.</summary>
    public byte[] Data
    {
        get => _data;
        set => _data = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>Gets or sets the compression method (0 Stored, 8 Deflate, any other value is written as is). Default Stored.</summary>
    public ushort Method { get; set; } = MethodStored;

    /// <summary>Gets or sets the method written in the central directory when it differs from <see cref="Method"/>.</summary>
    public ushort? CentralMethod { get; set; }

    /// <summary>Gets or sets how a Deflate payload is produced when <see cref="CompressedData"/> is not set.</summary>
    public ZipDeflateMode DeflateMode { get; set; } = ZipDeflateMode.Compressed;

    /// <summary>Gets or sets the bytes written as the entry payload instead of <see cref="Data"/> processed by <see cref="Method"/> (for corrupt or foreign compressed streams, or any method).</summary>
    public byte[]? CompressedData { get; set; }

    /// <summary>
    /// Gets or sets the general purpose bit flag. When <see langword="null"/> it is bit 3 if <see cref="DataDescriptor"/>
    /// is set, plus bit 11 for a non-ASCII <see cref="NameIsUtf8"/> name. A value is written exactly (so a
    /// descriptor can exist without bit 3, and the other way round).
    /// </summary>
    public ushort? Flags { get; set; }

    /// <summary>Gets or sets the flag written in the central directory when it differs from the local one.</summary>
    public ushort? CentralFlags { get; set; }

    /// <summary>Gets or sets the "version needed to extract"; the default is 45 for Zip64, 20 for Deflate or a descriptor, else 10.</summary>
    public ushort? VersionNeeded { get; set; }

    /// <summary>Gets or sets the version needed written in the central directory when it differs from the local one.</summary>
    public ushort? CentralVersionNeeded { get; set; }

    /// <summary>Gets or sets the "version made by" of the central directory (host in the high byte); the default is 0x002D with Zip64, else 0x0014.</summary>
    public ushort? VersionMadeBy { get; set; }

    /// <summary>Gets or sets the DOS modification time; the default is 0 (00:00:00).</summary>
    public ushort DosTime { get; set; }

    /// <summary>Gets or sets the DOS modification date; the default is 0x0021 (1980-01-01), so output is deterministic.</summary>
    public ushort DosDate { get; set; } = 0x0021;

    /// <summary>Gets or sets the CRC-32 of the central directory (and of the local header and descriptor unless overridden); the default is computed over <see cref="Data"/>.</summary>
    public uint? Crc32 { get; set; }

    /// <summary>Gets or sets the CRC-32 of the local header.</summary>
    public uint? LocalCrc32 { get; set; }

    /// <summary>Gets or sets the compressed size; the default is the payload length. Above 32 bits it is truncated unless <see cref="Zip64"/> is set.</summary>
    public ulong? CompressedSize { get; set; }

    /// <summary>Gets or sets the compressed size of the local header.</summary>
    public ulong? LocalCompressedSize { get; set; }

    /// <summary>Gets or sets the uncompressed size; the default is the length of <see cref="Data"/>.</summary>
    public ulong? UncompressedSize { get; set; }

    /// <summary>Gets or sets the uncompressed size of the local header.</summary>
    public ulong? LocalUncompressedSize { get; set; }

    /// <summary>Gets or sets the "internal file attributes" of the central directory.</summary>
    public ushort InternalAttributes { get; set; }

    /// <summary>Gets or sets the "external file attributes" of the central directory.</summary>
    public uint ExternalAttributes { get; set; }

    /// <summary>Gets or sets the "disk number start" of the central directory entry.</summary>
    public ushort DiskNumberStart { get; set; }

    /// <summary>Gets or sets the file comment of the central directory entry.</summary>
    public byte[] Comment { get; set; } = [];

    /// <summary>Gets the extra fields of the local header, written after the Zip64 field when there is one (see <see cref="Zip64ExtraFirst"/>).</summary>
    public IList<ZipExtraField> LocalExtraFields { get; } = [];

    /// <summary>Gets the extra fields of the central directory entry.</summary>
    public IList<ZipExtraField> CentralExtraFields { get; } = [];

    /// <summary>Gets or sets the name length written in the local header; the default is the real length.</summary>
    public ushort? LocalNameLength { get; set; }

    /// <summary>Gets or sets the extra length written in the local header; the default is the real length.</summary>
    public ushort? LocalExtraLength { get; set; }

    /// <summary>Gets or sets the name length written in the central directory entry.</summary>
    public ushort? CentralNameLength { get; set; }

    /// <summary>Gets or sets the extra length written in the central directory entry.</summary>
    public ushort? CentralExtraLength { get; set; }

    /// <summary>Gets or sets the comment length written in the central directory entry.</summary>
    public ushort? CentralCommentLength { get; set; }

    /// <summary>Gets or sets whether a data descriptor follows the payload. The local header then has zero CRC and sizes.</summary>
    public bool DataDescriptor { get; set; }

    /// <summary>Gets or sets whether the descriptor starts with the optional signature 0x08074B50. Default true.</summary>
    public bool DescriptorSignature { get; set; } = true;

    /// <summary>Gets or sets whether the descriptor has 8-byte sizes; the default follows <see cref="Zip64"/>.</summary>
    public bool? DescriptorZip64 { get; set; }

    /// <summary>Gets or sets the CRC of the descriptor; the default is the central CRC.</summary>
    public uint? DescriptorCrc32 { get; set; }

    /// <summary>Gets or sets the compressed size of the descriptor; the default is the central compressed size.</summary>
    public ulong? DescriptorCompressedSize { get; set; }

    /// <summary>Gets or sets the uncompressed size of the descriptor; the default is the central uncompressed size.</summary>
    public ulong? DescriptorUncompressedSize { get; set; }

    /// <summary>
    /// Gets or sets whether the entry uses Zip64 records: both size fields are 0xFFFFFFFF in the headers and the
    /// sizes live in a Zip64 extra field (ID 0x0001), 8-byte values in the data descriptor, version needed 45.
    /// </summary>
    public bool Zip64 { get; set; }

    /// <summary>Gets or sets whether the central directory offset is also 0xFFFFFFFF and stored in the Zip64 extra field.</summary>
    public bool Zip64Offset { get; set; }

    /// <summary>Gets or sets whether the Zip64 field is omitted although the 32-bit fields hold the 0xFFFFFFFF markers.</summary>
    public bool OmitZip64Extra { get; set; }

    /// <summary>Gets or sets whether the Zip64 extra field comes before <see cref="LocalExtraFields"/> and <see cref="CentralExtraFields"/>. Default true.</summary>
    public bool Zip64ExtraFirst { get; set; } = true;

    /// <summary>Gets or sets bytes written before the local header (a gap after the previous entry).</summary>
    public byte[] GapBefore { get; set; } = [];

    /// <summary>Gets or sets bytes written after the payload and descriptor (slack space, or the start of an overlapping range).</summary>
    public byte[] GapAfter { get; set; } = [];

    /// <summary>Gets or sets whether the local header, payload and descriptor are left out, so the central directory entry dangles.</summary>
    public bool OmitLocalRecord { get; set; }

    /// <summary>Gets or sets whether the entry is left out of the central directory.</summary>
    public bool OmitFromCentralDirectory { get; set; }

    /// <summary>Gets or sets the local header offset written in the central directory.</summary>
    public ulong? CentralLocalHeaderOffset { get; set; }

    /// <summary>
    /// Gets or sets the index (in <see cref="ZipBuilder.Entries"/>) of the entry whose local header offset this central
    /// entry points to, which builds two entries over the same bytes, or any overlap with a neighbour.
    /// </summary>
    public int? CentralOffsetPointsToEntry { get; set; }

    internal byte[] GetPayload()
    {
        if (CompressedData is not null)
        {
            return CompressedData;
        }

        if (Method != MethodDeflate)
        {
            return _data;
        }

        return DeflateMode == ZipDeflateMode.StoredBlocks ? DeflateStoredBlocks(_data) : DeflateCompressed(_data);
    }

    internal ushort GetFlags()
    {
        if (Flags is { } flags)
        {
            return flags;
        }

        ushort value = DataDescriptor ? FlagDataDescriptor : (ushort)0;
        if (NameIsUtf8 && _nameBytes.Any(static b => b >= 0x80))
        {
            value |= FlagUtf8;
        }

        return value;
    }

    private static byte[] DeflateCompressed(byte[] data)
    {
        using MemoryStream output = new();
        using (DeflateStream deflate = new(output, CompressionLevel.Optimal, leaveOpen: true))
        {
            deflate.Write(data, 0, data.Length);
        }

        return output.ToArray();
    }

    private static byte[] DeflateStoredBlocks(byte[] data)
    {
        const int MaxBlock = 0xFFFF;
        using MemoryStream output = new();
        int offset = 0;
        do
        {
            int length = Math.Min(MaxBlock, data.Length - offset);
            bool final = offset + length >= data.Length;
            output.WriteByte(final ? (byte)1 : (byte)0);
            output.WriteByte((byte)length);
            output.WriteByte((byte)(length >> 8));
            output.WriteByte((byte)~length);
            output.WriteByte((byte)(~length >> 8));
            output.Write(data, offset, length);
            offset += length;
        }
        while (offset < data.Length);

        return output.ToArray();
    }
}
