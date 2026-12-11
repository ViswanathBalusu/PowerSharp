// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Buffers.Binary;

namespace PowerSharp.Fuzz.Mutators;

/// <summary>A parsed view of a binary input that a structure-aware mutator edits; the mutators of T36.06.06 keep the bytes in <see cref="Data"/>.</summary>
internal interface IStructureModel
{
    /// <summary>Gets or sets the bytes of the input, a private copy that the model may replace by a longer or shorter array.</summary>
    byte[] Data { get; set; }
}

/// <summary>One mutation of a model. It returns <see langword="false"/>, having changed nothing, when it does not apply to the model.</summary>
/// <typeparam name="TModel">The model type.</typeparam>
/// <param name="model">The model.</param>
/// <param name="context">The random generator and the length limit.</param>
/// <returns>Whether the mutation changed the model.</returns>
internal delegate bool StructureOperation<in TModel>(TModel model, MutationContext context);

/// <summary>Byte-level helpers shared by the structure-aware mutators of CFB, records, images and fonts (FR-TST-212).</summary>
internal static class StructureBytes
{
    /// <summary>The values that parsers of binary formats get wrong: zero, powers of two and their neighbours, sign and width limits.</summary>
    private static readonly uint[] s_boundary =
    [
        0, 1, 2, 3, 4, 7, 8, 0xF, 0x10, 0x1F, 0x20, 0x3F, 0x40, 0x7F, 0x80, 0xFF, 0x100, 0x1FF, 0x200, 0x3FF, 0x400, 0xFFF, 0x1000,
        0x7FFF, 0x8000, 0xFFFF, 0x10000, 0xFFFFFF, 0x1000000, 0x7FFFFFFF, 0x80000000, 0xFFFFFFFE, 0xFFFFFFFF,
    ];

    private static readonly uint[] s_crcTable = BuildCrcTable();

    /// <summary>Applies one operation of a list: random picks first, then every operation in turn from a random start.</summary>
    /// <typeparam name="TModel">The model type.</typeparam>
    /// <param name="model">The model.</param>
    /// <param name="operations">The operations, in a fixed order (the order is part of what a seed reproduces).</param>
    /// <param name="context">The random generator.</param>
    /// <returns>Whether an operation applied.</returns>
    public static bool Apply<TModel>(TModel model, StructureOperation<TModel>[] operations, MutationContext context)
    {
        FuzzRandom random = context.Random;
        for (int attempt = 0; attempt < 8; attempt++)
        {
            if (operations[random.Next(operations.Length)](model, context))
            {
                return true;
            }
        }

        int start = random.Next(operations.Length);
        for (int i = 0; i < operations.Length; i++)
        {
            if (operations[(start + i) % operations.Length](model, context))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// The mutation of an input that the format's model does not describe: an empty input becomes the signature, an input without the
    /// signature gets it with probability one half, and anything else gets one boundary byte.
    /// </summary>
    /// <param name="input">The input.</param>
    /// <param name="context">The random generator and the length limit.</param>
    /// <param name="signature">The magic bytes of the format, or empty for a format without.</param>
    /// <returns>The new input.</returns>
    public static byte[] Fallback(ReadOnlySpan<byte> input, MutationContext context, ReadOnlySpan<byte> signature)
    {
        FuzzRandom random = context.Random;
        if (input.IsEmpty)
        {
            return Cap(signature.ToArray(), context.MaxLength);
        }

        if (!signature.IsEmpty && !input.StartsWith(signature) && random.OneIn(2))
        {
            byte[] restored = new byte[Math.Max(input.Length, signature.Length)];
            input.CopyTo(restored);
            signature.CopyTo(restored);
            return Cap(restored, context.MaxLength);
        }

        byte[] output = input.ToArray();
        output[random.Next(output.Length)] = (byte)Boundary(random, 8);
        return Cap(output, context.MaxLength);
    }

    /// <summary>Cuts an array to the length limit.</summary>
    /// <param name="data">The array.</param>
    /// <param name="maxLength">The limit.</param>
    /// <returns><paramref name="data"/>, or its first <paramref name="maxLength"/> bytes.</returns>
    public static byte[] Cap(byte[] data, int maxLength)
    {
        return data.Length <= maxLength ? data : data[..maxLength];
    }

    /// <summary>A value of the given width from the boundary list, a random value, or one of the extras (values that matter for the field).</summary>
    /// <param name="random">The random generator.</param>
    /// <param name="bits">The width of the field: 8, 16, 32.</param>
    /// <param name="extras">Field-specific values, picked with probability one half when present.</param>
    /// <returns>The value, cut to the width.</returns>
    public static uint Boundary(FuzzRandom random, int bits, ReadOnlySpan<uint> extras = default)
    {
        uint mask = bits >= 32 ? uint.MaxValue : (1u << bits) - 1;
        uint value;
        if (!extras.IsEmpty && random.OneIn(2))
        {
            value = extras[random.Next(extras.Length)];
        }
        else if (random.OneIn(8))
        {
            value = (uint)random.NextUInt64();
        }
        else
        {
            value = s_boundary[random.Next(s_boundary.Length)];
        }

        if (random.OneIn(6))
        {
            value = unchecked(value + (uint)random.Next(5) - 2);
        }

        return value & mask;
    }

    /// <summary>Whether a field of a size lies inside an array.</summary>
    /// <param name="length">The array length.</param>
    /// <param name="offset">The offset of the field.</param>
    /// <param name="size">The size of the field.</param>
    /// <returns><see langword="true"/> when every byte of the field exists.</returns>
    public static bool Fits(int length, long offset, long size)
    {
        return offset >= 0 && size >= 0 && offset + size <= length;
    }

    /// <summary>Reads an unsigned 16-bit field.</summary>
    /// <param name="data">The bytes; the field must fit.</param>
    /// <param name="offset">The offset.</param>
    /// <param name="bigEndian">Whether the field is big-endian.</param>
    /// <returns>The value.</returns>
    public static ushort U16(byte[] data, int offset, bool bigEndian)
    {
        return bigEndian ? BinaryPrimitives.ReadUInt16BigEndian(data.AsSpan(offset)) : BinaryPrimitives.ReadUInt16LittleEndian(data.AsSpan(offset));
    }

    /// <summary>Reads an unsigned 32-bit field.</summary>
    /// <param name="data">The bytes; the field must fit.</param>
    /// <param name="offset">The offset.</param>
    /// <param name="bigEndian">Whether the field is big-endian.</param>
    /// <returns>The value.</returns>
    public static uint U32(byte[] data, int offset, bool bigEndian)
    {
        return bigEndian ? BinaryPrimitives.ReadUInt32BigEndian(data.AsSpan(offset)) : BinaryPrimitives.ReadUInt32LittleEndian(data.AsSpan(offset));
    }

    /// <summary>Writes a field of one, two or four bytes.</summary>
    /// <param name="data">The bytes; the field must fit.</param>
    /// <param name="offset">The offset.</param>
    /// <param name="size">The size: 1, 2 or 4.</param>
    /// <param name="value">The value, cut to the size.</param>
    /// <param name="bigEndian">Whether the field is big-endian.</param>
    public static void Put(byte[] data, int offset, int size, uint value, bool bigEndian)
    {
        Span<byte> span = data.AsSpan(offset, size);
        switch (size)
        {
            case 1:
                span[0] = (byte)value;
                break;
            case 2 when bigEndian:
                BinaryPrimitives.WriteUInt16BigEndian(span, (ushort)value);
                break;
            case 2:
                BinaryPrimitives.WriteUInt16LittleEndian(span, (ushort)value);
                break;
            case 4 when bigEndian:
                BinaryPrimitives.WriteUInt32BigEndian(span, value);
                break;
            case 4:
                BinaryPrimitives.WriteUInt32LittleEndian(span, value);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(size));
        }
    }

    /// <summary>Adds a signed amount to a 32-bit field (wrapping).</summary>
    /// <param name="data">The bytes; the field must fit.</param>
    /// <param name="offset">The offset.</param>
    /// <param name="delta">The amount.</param>
    /// <param name="bigEndian">Whether the field is big-endian.</param>
    public static void Add32(byte[] data, int offset, int delta, bool bigEndian)
    {
        Put(data, offset, 4, unchecked(U32(data, offset, bigEndian) + (uint)delta), bigEndian);
    }

    /// <summary>Returns a copy of <paramref name="data"/> with <paramref name="removeCount"/> bytes at <paramref name="position"/> replaced by <paramref name="insert"/>.</summary>
    /// <param name="data">The bytes.</param>
    /// <param name="position">The position, from 0 to the length.</param>
    /// <param name="removeCount">The number of bytes to remove; not beyond the end.</param>
    /// <param name="insert">The bytes to insert.</param>
    /// <returns>The new array.</returns>
    public static byte[] Splice(byte[] data, int position, int removeCount, ReadOnlySpan<byte> insert)
    {
        byte[] output = new byte[data.Length - removeCount + insert.Length];
        data.AsSpan(0, position).CopyTo(output);
        insert.CopyTo(output.AsSpan(position));
        data.AsSpan(position + removeCount).CopyTo(output.AsSpan(position + insert.Length));
        return output;
    }

    /// <summary>Returns <paramref name="count"/> random bytes, or one repeated byte.</summary>
    /// <param name="random">The random generator.</param>
    /// <param name="count">The number of bytes.</param>
    /// <returns>The bytes.</returns>
    public static byte[] RandomBytes(FuzzRandom random, int count)
    {
        byte[] bytes = new byte[count];
        if (random.OneIn(3))
        {
            Array.Fill(bytes, (byte)random.Next(256));
        }
        else
        {
            random.NextBytes(bytes);
        }

        return bytes;
    }

    /// <summary>Picks an element of an array.</summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="random">The random generator.</param>
    /// <param name="items">The array; not empty.</param>
    /// <returns>The element.</returns>
    public static T Pick<T>(FuzzRandom random, T[] items)
    {
        return items[random.Next(items.Length)];
    }

    /// <summary>The CRC-32 of ISO 3309 and ITU-T V.42 (the polynomial 0xEDB88320, reflected), as PNG chunks use it.</summary>
    /// <param name="data">The bytes.</param>
    /// <returns>The checksum.</returns>
    public static uint Crc32(ReadOnlySpan<byte> data)
    {
        uint crc = uint.MaxValue;
        foreach (byte b in data)
        {
            crc = s_crcTable[(crc ^ b) & 0xFF] ^ (crc >> 8);
        }

        return ~crc;
    }

    private static uint[] BuildCrcTable()
    {
        uint[] table = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            uint c = n;
            for (int k = 0; k < 8; k++)
            {
                c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
            }

            table[n] = c;
        }

        return table;
    }
}
