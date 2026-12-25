// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Text;

namespace PowerSharp.Provenance.Jumbf;

/// <summary>
/// Serializes <see cref="JumbfBox"/> trees to bytes (ISO/IEC 19566-5): big-endian lengths, the extended length
/// field (<c>XLBox</c>) when a box is 4 GiB or larger, and a deterministic layout (description box first, then the
/// children in order).
/// </summary>
public static class JumbfWriter
{
    /// <summary>The deepest superbox nesting the writer accepts.</summary>
    public const int MaxNestingDepth = 64;

    private const int ShortHeaderLength = 8;
    private const int ExtendedHeaderLength = 16;

    /// <summary>Gets the UTF-8 encoding that rejects ill-formed text, used for labels and media types.</summary>
    internal static UTF8Encoding StrictUtf8 { get; } = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>Serializes a box.</summary>
    /// <param name="box">The box to write.</param>
    /// <param name="forceExtendedLengths">Write the 16-byte extended header for every box even when the 8-byte header would do. The result is valid but larger; use it to exercise readers.</param>
    /// <returns>The serialized box.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="box"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The boxes nest deeper than <see cref="MaxNestingDepth"/>, or the result would not fit in a byte array.</exception>
    public static byte[] Write(JumbfBox box, bool forceExtendedLengths = false)
    {
        long length = GetEncodedLength(box, forceExtendedLengths);
        if (length > Array.MaxLength)
        {
            throw new InvalidOperationException("The serialized box is larger than the maximum array size.");
        }

        byte[] buffer = new byte[(int)length];
        int written = WriteBox(box, buffer, forceExtendedLengths);
        if (written != buffer.Length)
        {
            throw new InvalidOperationException("The JUMBF writer produced a different length than it computed.");
        }

        return buffer;
    }

    /// <summary>Computes the serialized length of a box.</summary>
    /// <param name="box">The box.</param>
    /// <param name="forceExtendedLengths">Whether every box uses the extended header.</param>
    /// <returns>The number of bytes <see cref="Write"/> produces.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="box"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidOperationException">The boxes nest deeper than <see cref="MaxNestingDepth"/>.</exception>
    public static long GetEncodedLength(JumbfBox box, bool forceExtendedLengths = false)
    {
        ArgumentNullException.ThrowIfNull(box);
        long payloadLength = PayloadLength(box, forceExtendedLengths, 1);
        return checked(HeaderLength(payloadLength, forceExtendedLengths) + payloadLength);
    }

    /// <summary>Tells whether a box with this payload size needs the extended length field.</summary>
    internal static bool RequiresExtendedLength(ulong payloadLength)
    {
        return payloadLength > uint.MaxValue - ShortHeaderLength;
    }

    /// <summary>Writes a box header and returns its length (8, or 16 with the extended length field).</summary>
    internal static int WriteHeader(Span<byte> destination, uint type, ulong payloadLength, bool forceExtendedLengths)
    {
        if (forceExtendedLengths || RequiresExtendedLength(payloadLength))
        {
            BinaryPrimitives.WriteUInt32BigEndian(destination, 1);
            BinaryPrimitives.WriteUInt32BigEndian(destination[4..], type);
            BinaryPrimitives.WriteUInt64BigEndian(destination[8..], payloadLength + ExtendedHeaderLength);
            return ExtendedHeaderLength;
        }

        BinaryPrimitives.WriteUInt32BigEndian(destination, (uint)(payloadLength + ShortHeaderLength));
        BinaryPrimitives.WriteUInt32BigEndian(destination[4..], type);
        return ShortHeaderLength;
    }

    private static long HeaderLength(long payloadLength, bool forceExtendedLengths)
    {
        return forceExtendedLengths || RequiresExtendedLength((ulong)payloadLength) ? ExtendedHeaderLength : ShortHeaderLength;
    }

    private static long PayloadLength(JumbfBox box, bool force, int depth)
    {
        if (!box.IsSuperbox)
        {
            return box.Payload.Length;
        }

        if (depth > MaxNestingDepth)
        {
            throw new InvalidOperationException("The boxes nest deeper than the writer limit.");
        }

        if (!force && box.KeepsBytes)
        {
            return box.RawContent.Length;
        }

        JumbfDescription description = box.Description!;
        long descriptionPayload = DescriptionPayloadLength(description, force, depth);
        long total = checked(HeaderLength(descriptionPayload, force) + descriptionPayload);
        foreach (JumbfBox child in box.Children)
        {
            long childPayload = PayloadLength(child, force, depth + 1);
            total = checked(total + HeaderLength(childPayload, force) + childPayload);
        }

        return total;
    }

    private static long DescriptionPayloadLength(JumbfDescription description, bool force, int depth)
    {
        long length = 16 + 1;
        if (description.Label is not null)
        {
            length += StrictUtf8.GetByteCount(description.Label) + 1;
        }

        if (description.Id is not null)
        {
            length += 4;
        }

        if (description.HasSha256)
        {
            length += JumbfDescription.Sha256Length;
        }

        if (description.PrivateBox is { } privateBox)
        {
            long privatePayload = PayloadLength(privateBox, force, depth + 1);
            length = checked(length + HeaderLength(privatePayload, force) + privatePayload);
        }

        return length;
    }

    private static int WriteBox(JumbfBox box, Span<byte> destination, bool force)
    {
        long payloadLength = PayloadLength(box, force, 1);
        int offset = WriteHeader(destination, box.Type, (ulong)payloadLength, force);
        if (!box.IsSuperbox)
        {
            box.Payload.Span.CopyTo(destination[offset..]);
            return offset + box.Payload.Length;
        }

        if (!force && box.KeepsBytes)
        {
            box.RawContent.Span.CopyTo(destination[offset..]);
            return offset + box.RawContent.Length;
        }

        offset += WriteDescriptionBox(box.Description!, destination[offset..], force);
        foreach (JumbfBox child in box.Children)
        {
            offset += WriteBox(child, destination[offset..], force);
        }

        return offset;
    }

    private static int WriteDescriptionBox(JumbfDescription description, Span<byte> destination, bool force)
    {
        long payloadLength = DescriptionPayloadLength(description, force, 1);
        int offset = WriteHeader(destination, JumbfBoxTypes.Description, (ulong)payloadLength, force);
        _ = description.TypeUuid.TryWriteBytes(destination[offset..], bigEndian: true, out int uuidLength);
        offset += uuidLength;
        destination[offset++] = description.Toggles;
        if (description.Label is not null)
        {
            offset += StrictUtf8.GetBytes(description.Label, destination[offset..]);
            destination[offset++] = 0;
        }

        if (description.Id is { } id)
        {
            BinaryPrimitives.WriteUInt32BigEndian(destination[offset..], id);
            offset += 4;
        }

        if (description.HasSha256)
        {
            description.Sha256.Span.CopyTo(destination[offset..]);
            offset += JumbfDescription.Sha256Length;
        }

        if (description.PrivateBox is { } privateBox)
        {
            offset += WriteBox(privateBox, destination[offset..], force);
        }

        return offset;
    }
}
