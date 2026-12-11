// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Testing.Builders;

/// <summary>Where one <see cref="ZipEntrySpec"/> ended up in the bytes of a built archive. An absent record has offset -1.</summary>
public sealed class ZipEntryLayout
{
    /// <summary>Gets the offset of the local file header (or where it would have been when omitted; see <see cref="HasLocalRecord"/>).</summary>
    public long LocalHeaderOffset { get; internal set; }

    /// <summary>Gets whether a local header, payload and descriptor were written.</summary>
    public bool HasLocalRecord { get; internal set; }

    /// <summary>Gets the length of the local header, with name and extra field.</summary>
    public long LocalHeaderLength { get; internal set; }

    /// <summary>Gets the offset of the payload (the compressed data), or -1.</summary>
    public long DataOffset { get; internal set; } = -1;

    /// <summary>Gets the length of the payload.</summary>
    public long DataLength { get; internal set; }

    /// <summary>Gets the offset of the data descriptor, or -1.</summary>
    public long DescriptorOffset { get; internal set; } = -1;

    /// <summary>Gets the length of the data descriptor.</summary>
    public long DescriptorLength { get; internal set; }

    /// <summary>Gets the offset of the central directory header, or -1 when the entry is not in the central directory.</summary>
    public long CentralHeaderOffset { get; internal set; } = -1;

    /// <summary>Gets the length of the central directory header, with name, extra field and comment.</summary>
    public long CentralHeaderLength { get; internal set; }
}

/// <summary>The bytes of a built ZIP archive together with the offsets of its structures, for assertions and byte patches.</summary>
public sealed class ZipLayout
{
    private byte[] _bytes = [];

    internal ZipLayout(IReadOnlyList<ZipEntryLayout> entries)
    {
        Entries = entries;
    }

    /// <summary>Gets the layout of each entry, in the order of <see cref="ZipBuilder.Entries"/>.</summary>
    public IReadOnlyList<ZipEntryLayout> Entries { get; }

    /// <summary>Gets the offset of the first central directory header (the offset the end record would normally name).</summary>
    public long CentralDirectoryOffset { get; internal set; }

    /// <summary>Gets the total length of the central directory headers.</summary>
    public long CentralDirectoryLength { get; internal set; }

    /// <summary>Gets the offset of the Zip64 end of central directory record, or -1.</summary>
    public long Zip64EndOfCentralDirectoryOffset { get; internal set; } = -1;

    /// <summary>Gets the offset of the Zip64 end of central directory locator, or -1.</summary>
    public long Zip64LocatorOffset { get; internal set; } = -1;

    /// <summary>Gets the offset of the end of central directory record, or -1 when it was omitted.</summary>
    public long EndOfCentralDirectoryOffset { get; internal set; } = -1;

    internal void SetBytes(byte[] bytes)
    {
        _bytes = bytes;
    }

    /// <summary>Returns a copy of the archive bytes.</summary>
    /// <returns>The bytes.</returns>
    public byte[] ToArray()
    {
        return (byte[])_bytes.Clone();
    }
}
