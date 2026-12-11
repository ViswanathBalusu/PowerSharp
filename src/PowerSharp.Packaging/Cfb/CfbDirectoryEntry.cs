// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Globalization;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Packaging.Cfb;

/// <summary>The object type of a directory entry ([MS-CFB] section 2.6.1).</summary>
internal enum CfbObjectType : byte
{
    /// <summary>An unallocated (free) entry.</summary>
    Unallocated = 0,

    /// <summary>A storage object.</summary>
    Storage = 1,

    /// <summary>A stream object.</summary>
    Stream = 2,

    /// <summary>The root storage object, always the first entry.</summary>
    Root = 5,
}

/// <summary>The color of a directory entry in the red-black tree of its siblings ([MS-CFB] section 2.6.1).</summary>
internal enum CfbNodeColor : byte
{
    /// <summary>Red.</summary>
    Red = 0,

    /// <summary>Black.</summary>
    Black = 1,
}

/// <summary>
/// One directory entry of a compound file ([MS-CFB] section 2.6.1, spec 06 FR-PKG-333, FR-PKG-334 and FR-PKG-341): the 128 bytes
/// with their fields parsed, and for a storage the entries below it.
/// </summary>
/// <remarks>
/// <para>
/// The fields are those of the file: the sibling and child links are directory entry numbers, the colors are the stored ones (a
/// reader does not need valid red-black colors, FR-PKG-336), and the times are the raw FILETIME values, zero when not set. The name
/// is exposed exactly as stored, every code unit up to the terminating NUL, so a leading control character such as the U+0005 of
/// <c>\u0005SummaryInformation</c> is part of it (FR-PKG-341). Unpaired surrogates are kept, which is why the name is built from
/// the code units and not decoded.
/// </para>
/// <para>
/// The size of a file of version 3 is the low 32 bits of the stored 64-bit value: the upper half may be non-zero in files of writers
/// that left it uninitialized, and [MS-CFB] allows readers to ignore it (FR-PKG-334). For a storage the size is meaningless; for the
/// root entry it is the size of the mini stream, and the start sector the first sector of its chain.
/// </para>
/// <para>
/// <see cref="Children"/> is filled by <see cref="CfbDirectoryReader"/> when the tree has been traversed: the entries of a storage
/// in the name order of <see cref="CfbNameComparer"/>, without duplicates. The instance is immutable for everybody else.
/// </para>
/// </remarks>
internal sealed class CfbDirectoryEntry
{
    private ImmutableArray<CfbDirectoryEntry> _children = [];

    private CfbDirectoryEntry(int id, string name)
    {
        Id = id;
        Name = name;
    }

    /// <summary>Gets the number of the entry in the directory (the root is 0).</summary>
    public int Id { get; }

    /// <summary>Gets the name, exactly as stored, without the terminating NUL; control characters are part of it.</summary>
    public string Name { get; }

    /// <summary>Gets the length of the name field as stored, in bytes including the terminating NUL.</summary>
    public ushort NameLength { get; private init; }

    /// <summary>Gets the object type; a value that [MS-CFB] does not define is kept as stored.</summary>
    public CfbObjectType ObjectType { get; private init; }

    /// <summary>Gets the color in the red-black tree of the siblings; a value other than red and black is kept as stored.</summary>
    public CfbNodeColor Color { get; private init; }

    /// <summary>Gets the number of the left sibling, or <see cref="CfbConstants.NoStream"/>.</summary>
    public uint LeftSiblingId { get; private init; }

    /// <summary>Gets the number of the right sibling, or <see cref="CfbConstants.NoStream"/>.</summary>
    public uint RightSiblingId { get; private init; }

    /// <summary>Gets the number of the root of the sibling tree of the entries below a storage, or <see cref="CfbConstants.NoStream"/>.</summary>
    public uint ChildId { get; private init; }

    /// <summary>Gets the CLSID of a storage; <see cref="Guid.Empty"/> when it has none.</summary>
    public Guid Clsid { get; private init; }

    /// <summary>Gets the user-defined state bits of a storage.</summary>
    public uint StateBits { get; private init; }

    /// <summary>Gets the creation time as a FILETIME (100 ns ticks since 1601-01-01 UTC); 0 when not set.</summary>
    public ulong CreationFileTime { get; private init; }

    /// <summary>Gets the modification time as a FILETIME; 0 when not set.</summary>
    public ulong ModifiedFileTime { get; private init; }

    /// <summary>
    /// Gets the first sector of the stream, or of the mini stream for the root entry; a mini sector number when the stream lives in
    /// the mini stream.
    /// </summary>
    public uint StartSector { get; private init; }

    /// <summary>Gets the size of the stream in bytes; the low 32 bits of the stored value in a file of version 3 (FR-PKG-334).</summary>
    public ulong StreamSize { get; private init; }

    /// <summary>Gets a value that tells whether the entry is the root storage.</summary>
    public bool IsRoot => ObjectType == CfbObjectType.Root;

    /// <summary>Gets a value that tells whether the entry is a storage or the root storage.</summary>
    public bool IsStorage => ObjectType is CfbObjectType.Storage or CfbObjectType.Root;

    /// <summary>Gets a value that tells whether the entry is a stream.</summary>
    public bool IsStream => ObjectType == CfbObjectType.Stream;

    /// <summary>Gets the entries directly below a storage, in the name order of <see cref="CfbNameComparer"/>; empty for a stream.</summary>
    public ImmutableArray<CfbDirectoryEntry> Children => _children;

    internal void SetChildren(ImmutableArray<CfbDirectoryEntry> children)
    {
        _children = children;
    }

    /// <summary>Parses the 128 bytes of a directory entry.</summary>
    /// <param name="bytes">The entry, exactly <see cref="CfbConstants.DirectoryEntrySize"/> bytes.</param>
    /// <param name="id">The number of the entry.</param>
    /// <param name="isVersion3">Whether the file is of version 3, so that the upper 32 bits of the size are ignored.</param>
    /// <param name="offset">The byte offset of the entry in the file, for diagnostics.</param>
    /// <param name="diagnostics">The reporter of PS0670 for a name length that deviates.</param>
    /// <returns>The entry, without children.</returns>
    internal static CfbDirectoryEntry Parse(ReadOnlySpan<byte> bytes, int id, bool isVersion3, long offset, DiagnosticsReporter diagnostics)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(bytes.Length, CfbConstants.DirectoryEntrySize);

        ushort nameLength = BinaryPrimitives.ReadUInt16LittleEndian(bytes[64..]);
        string name = ReadName(bytes, nameLength, id, offset, diagnostics);
        ulong size = BinaryPrimitives.ReadUInt64LittleEndian(bytes[120..]);
        return new CfbDirectoryEntry(id, name)
        {
            NameLength = nameLength,
            ObjectType = (CfbObjectType)bytes[66],
            Color = (CfbNodeColor)bytes[67],
            LeftSiblingId = BinaryPrimitives.ReadUInt32LittleEndian(bytes[68..]),
            RightSiblingId = BinaryPrimitives.ReadUInt32LittleEndian(bytes[72..]),
            ChildId = BinaryPrimitives.ReadUInt32LittleEndian(bytes[76..]),
            Clsid = new Guid(bytes.Slice(80, 16)),
            StateBits = BinaryPrimitives.ReadUInt32LittleEndian(bytes[96..]),
            CreationFileTime = BinaryPrimitives.ReadUInt64LittleEndian(bytes[100..]),
            ModifiedFileTime = BinaryPrimitives.ReadUInt64LittleEndian(bytes[108..]),
            StartSector = BinaryPrimitives.ReadUInt32LittleEndian(bytes[116..]),
            StreamSize = isVersion3 ? size & uint.MaxValue : size,
        };
    }

    // The name field is 64 bytes of UTF-16LE; the length counts the bytes of the name and its terminating NUL. A length that cannot
    // be right (more than the field, odd, or without a terminator) is read as far as it makes sense and reported with PS0670; the
    // name ends at the first NUL, which can only be the terminator.
    private static string ReadName(ReadOnlySpan<byte> bytes, ushort nameLength, int id, long offset, DiagnosticsReporter diagnostics)
    {
        int length = nameLength;
        bool deviates = false;
        if (length > 64)
        {
            length = 64;
            deviates = true;
        }

        if ((length & 1) != 0)
        {
            length--;
            deviates = true;
        }

        int units = length / 2;
        if (units > 0 && BinaryPrimitives.ReadUInt16LittleEndian(bytes[((units - 1) * 2)..]) == 0)
        {
            units--;
        }
        else if (units > 0)
        {
            deviates = true;
        }

        if (deviates)
        {
            string field = string.Create(CultureInfo.InvariantCulture, $"Directory[{id}].NameLength");
            CfbHeader.ReportDeviation(diagnostics, field, offset + 64);
        }

        Span<char> chars = stackalloc char[32];
        int nameUnits = 0;
        while (nameUnits < units)
        {
            ushort unit = BinaryPrimitives.ReadUInt16LittleEndian(bytes[(nameUnits * 2)..]);
            if (unit == 0)
            {
                break;
            }

            chars[nameUnits++] = (char)unit;
        }

        return nameUnits == 0 ? string.Empty : new string(chars[..nameUnits]);
    }
}
