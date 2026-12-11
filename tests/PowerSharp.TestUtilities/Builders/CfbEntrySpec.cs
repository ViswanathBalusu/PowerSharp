// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

namespace PowerSharp.Testing.Builders;

/// <summary>The kind of a compound file directory entry ([MS-CFB] 2.6.1 "Object Type").</summary>
public enum CfbEntryKind : byte
{
    /// <summary>An unallocated (free) entry.</summary>
    Unallocated = 0,

    /// <summary>A storage object.</summary>
    Storage = 1,

    /// <summary>A stream object.</summary>
    Stream = 2,

    /// <summary>The root storage object.</summary>
    Root = 5,
}

/// <summary>The color of a directory entry in the red-black tree of its siblings ([MS-CFB] 2.6.1).</summary>
public enum CfbColor : byte
{
    /// <summary>Red.</summary>
    Red = 0,

    /// <summary>Black.</summary>
    Black = 1,
}

/// <summary>Where <see cref="CfbBuilder"/> stores the data of a stream.</summary>
public enum CfbStreamPlacement
{
    /// <summary>In the mini stream when shorter than 4096 bytes, otherwise in regular sectors (the rule of [MS-CFB] 2.6.3).</summary>
    Auto,

    /// <summary>Always in the mini stream, whatever the size.</summary>
    MiniStream,

    /// <summary>Always in regular sectors, whatever the size.</summary>
    RegularSectors,
}

/// <summary>
/// Describes one storage or stream of a compound file (FR-TST-322). A default spec produces a valid directory entry;
/// every nullable property overrides the computed field and is written exactly, so a test can build invalid
/// links, colors, sizes and start sectors. Link overrides use directory IDs, which <see cref="CfbBuilder"/> assigns in
/// pre-order of insertion (root 0, then each entry followed by its children); see <see cref="CfbBuilder.GetDirectoryId"/>.
/// </summary>
public sealed class CfbEntrySpec
{
    private readonly List<CfbEntrySpec> _children = [];

    internal CfbEntrySpec(string name, CfbEntryKind kind, byte[] data)
    {
        Name = name ?? throw new ArgumentNullException(nameof(name));
        Kind = kind;
        Data = data;
    }

    /// <summary>Gets the entry name; at most 31 UTF-16 code units are accepted unless <see cref="NameBytes"/> is set.</summary>
    public string Name { get; }

    /// <summary>Gets the kind the entry was created with.</summary>
    public CfbEntryKind Kind { get; }

    /// <summary>Gets or sets the content of a stream. A storage has none.</summary>
    public byte[] Data { get; set; }

    /// <summary>Gets the entries directly below a storage, in insertion order (the sibling tree is built in name order).</summary>
    public IReadOnlyList<CfbEntrySpec> Children => _children;

    /// <summary>Gets or sets where the data of a stream is stored.</summary>
    public CfbStreamPlacement Placement { get; set; }

    /// <summary>Gets or sets whether the entry is allocated in the directory but left out of its parent's sibling tree (an orphan).</summary>
    public bool Unlinked { get; set; }

    /// <summary>Gets or sets the 64 bytes of the name field (UTF-16LE, any content); the default is <see cref="Name"/> and a terminating zero.</summary>
    public byte[]? NameBytes { get; set; }

    /// <summary>Gets or sets the "Directory Entry Name Length" in bytes; the default is two bytes per code unit plus the terminator.</summary>
    public ushort? NameLength { get; set; }

    /// <summary>Gets or sets the object type byte.</summary>
    public byte? ObjectType { get; set; }

    /// <summary>Gets or sets the color byte.</summary>
    public byte? Color { get; set; }

    /// <summary>Gets or sets the left sibling directory ID (0xFFFFFFFF is NOSTREAM).</summary>
    public uint? LeftSibling { get; set; }

    /// <summary>Gets or sets the right sibling directory ID.</summary>
    public uint? RightSibling { get; set; }

    /// <summary>Gets or sets the child directory ID.</summary>
    public uint? ChildId { get; set; }

    /// <summary>Gets or sets the 16-byte CLSID.</summary>
    public byte[]? Clsid { get; set; }

    /// <summary>Gets or sets the state bits.</summary>
    public uint? StateBits { get; set; }

    /// <summary>Gets or sets the creation time (FILETIME).</summary>
    public ulong? CreationTime { get; set; }

    /// <summary>Gets or sets the modified time (FILETIME).</summary>
    public ulong? ModifiedTime { get; set; }

    /// <summary>Gets or sets the starting sector (a sector number, or a mini sector number for mini stream data).</summary>
    public uint? StartSector { get; set; }

    /// <summary>Gets or sets the 64-bit stream size (for the root entry the size of the mini stream).</summary>
    public ulong? Size { get; set; }

    /// <summary>Adds a storage below this entry.</summary>
    /// <param name="name">The storage name.</param>
    /// <returns>The new entry.</returns>
    public CfbEntrySpec AddStorage(string name)
    {
        return Add(new CfbEntrySpec(name, CfbEntryKind.Storage, []));
    }

    /// <summary>Adds a stream below this entry.</summary>
    /// <param name="name">The stream name.</param>
    /// <param name="data">The content.</param>
    /// <returns>The new entry.</returns>
    public CfbEntrySpec AddStream(string name, byte[] data)
    {
        return Add(new CfbEntrySpec(name, CfbEntryKind.Stream, data ?? throw new ArgumentNullException(nameof(data))));
    }

    private CfbEntrySpec Add(CfbEntrySpec child)
    {
        if (Kind == CfbEntryKind.Stream)
        {
            throw new InvalidOperationException("A stream cannot have children.");
        }

        _children.Add(child);
        return child;
    }
}
