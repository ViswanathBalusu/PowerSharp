// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;

namespace PowerSharp.Testing.Builders;

/// <summary>
/// One extra field of a ZIP local or central header (PKWARE APPNOTE 4.5): a 16-bit header ID, a 16-bit data
/// size and the data. A field can declare a size different from its data, or be raw bytes written verbatim, to
/// build malformed extra areas.
/// </summary>
public sealed class ZipExtraField
{
    private readonly byte[] _data;
    private readonly bool _raw;

    /// <summary>Initializes a well-formed field.</summary>
    /// <param name="id">The header ID, for example 0x0001 (Zip64) or 0x7075 (Info-ZIP Unicode Path).</param>
    /// <param name="data">The field data, without the 4-byte header.</param>
    public ZipExtraField(ushort id, byte[] data)
        : this(id, data, null, raw: false)
    {
    }

    private ZipExtraField(ushort id, byte[] data, ushort? declaredSize, bool raw)
    {
        Id = id;
        _data = data ?? throw new ArgumentNullException(nameof(data));
        DeclaredSize = declaredSize;
        _raw = raw;
    }

    /// <summary>Gets the header ID.</summary>
    public ushort Id { get; }

    /// <summary>Gets or sets the size written in the field header; <see langword="null"/> writes the real data length.</summary>
    public ushort? DeclaredSize { get; set; }

    /// <summary>Creates a field whose bytes are written exactly as given, with no header added.</summary>
    /// <param name="bytes">The bytes, for example a truncated header.</param>
    /// <returns>The field.</returns>
    public static ZipExtraField Raw(byte[] bytes)
    {
        return new ZipExtraField(0, bytes, null, raw: true);
    }

    /// <summary>Returns the bytes this field contributes to the extra area.</summary>
    /// <returns>Header and data, or the raw bytes.</returns>
    public byte[] ToBytes()
    {
        if (_raw)
        {
            return (byte[])_data.Clone();
        }

        byte[] bytes = new byte[4 + _data.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(bytes, Id);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(2), DeclaredSize ?? checked((ushort)_data.Length));
        _data.CopyTo(bytes, 4);
        return bytes;
    }
}
