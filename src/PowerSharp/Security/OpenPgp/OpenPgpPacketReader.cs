// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.IO;

namespace PowerSharp.Security.OpenPgp;

/// <summary>The packet types of RFC 9580 section 5 that the library reads or writes, and one that it only recognizes.</summary>
internal static class OpenPgpPacketType
{
    /// <summary>A public-key encrypted session key (section 5.1).</summary>
    internal const int PublicKeyEncryptedSessionKey = 1;

    /// <summary>A signature (section 5.2).</summary>
    internal const int Signature = 2;

    /// <summary>A primary public key (section 5.5.1.1).</summary>
    internal const int PublicKey = 6;

    /// <summary>Compressed data (section 5.6).</summary>
    internal const int CompressedData = 8;

    /// <summary>Symmetrically encrypted data without integrity protection (section 5.7), which is not read.</summary>
    internal const int EncryptedData = 9;

    /// <summary>A marker, which is ignored (section 5.8).</summary>
    internal const int Marker = 10;

    /// <summary>Literal data (section 5.9).</summary>
    internal const int LiteralData = 11;

    /// <summary>A public subkey (section 5.5.1.2).</summary>
    internal const int PublicSubkey = 14;

    /// <summary>Symmetrically encrypted and integrity protected data (section 5.13).</summary>
    internal const int IntegrityProtectedData = 18;

    /// <summary>Padding, which is ignored (section 5.14).</summary>
    internal const int Padding = 21;
}

/// <summary>Reads the packets of an OpenPGP message or key, and the values in them (RFC 9580 sections 3.2 and 4.2).</summary>
internal ref struct OpenPgpPacketReader
{
    private ReadOnlySpan<byte> _rest;

    /// <summary>Initializes a new instance.</summary>
    /// <param name="data">The packets, in their binary form.</param>
    internal OpenPgpPacketReader(ReadOnlySpan<byte> data)
    {
        _rest = data;
    }

    /// <summary>Gets a value indicating whether everything was read.</summary>
    internal readonly bool IsAtEnd => _rest.IsEmpty;

    /// <summary>Reads the next packet.</summary>
    /// <param name="type">The packet type.</param>
    /// <param name="body">The body; it is a copy when the packet came in parts.</param>
    /// <returns><see langword="false"/> at the end or when the packet is damaged.</returns>
    internal bool TryRead(out int type, out ReadOnlySpan<byte> body)
    {
        type = 0;
        body = default;
        if (!TryReadByte(out byte header) || (header & 0x80) == 0)
        {
            return false;
        }

        if ((header & 0x40) != 0)
        {
            type = header & 0x3F;
            return TryReadBody(type, out body);
        }

        // The legacy format; its length type 3 has no length and runs to the end of the data.
        type = (header >> 2) & 0x0F;
        int size = (header & 0x03) switch { 0 => 1, 1 => 2, 2 => 4, _ => 0 };
        return size == 0 ? TryTake((uint)_rest.Length, out body) : TryReadNumber(size, out uint length) && TryTake(length, out body);
    }

    /// <summary>Reads one octet.</summary>
    /// <param name="value">The octet.</param>
    /// <returns>Whether there was one.</returns>
    internal bool TryReadByte(out byte value)
    {
        if (_rest.IsEmpty)
        {
            value = 0;
            return false;
        }

        value = _rest[0];
        _rest = _rest[1..];
        return true;
    }

    /// <summary>Reads a big-endian number.</summary>
    /// <param name="size">Its size: 1, 2 or 4 octets.</param>
    /// <param name="value">The number.</param>
    /// <returns>Whether there were that many octets.</returns>
    internal bool TryReadNumber(int size, out uint value)
    {
        value = 0;
        if (!TryTake((uint)size, out ReadOnlySpan<byte> octets))
        {
            return false;
        }

        value = size switch
        {
            1 => octets[0],
            2 => BinaryPrimitives.ReadUInt16BigEndian(octets),
            _ => BinaryPrimitives.ReadUInt32BigEndian(octets),
        };
        return true;
    }

    /// <summary>Takes a number of octets.</summary>
    /// <param name="length">How many.</param>
    /// <param name="value">The octets.</param>
    /// <returns>Whether there were that many.</returns>
    internal bool TryTake(uint length, out ReadOnlySpan<byte> value)
    {
        if (length > (uint)_rest.Length)
        {
            value = default;
            return false;
        }

        value = _rest[..(int)length];
        _rest = _rest[(int)length..];
        return true;
    }

    /// <summary>Reads a multiprecision integer (section 3.2) without its leading zero octets.</summary>
    /// <param name="value">The octets, the most significant one first.</param>
    /// <returns>Whether there was one.</returns>
    internal bool TryReadInteger(out ReadOnlySpan<byte> value)
    {
        value = default;
        if (!TryReadNumber(2, out uint bits) || !TryTake((bits + 7) / 8, out value))
        {
            return false;
        }

        while (value.Length > 0 && value[0] == 0)
        {
            value = value[1..];
        }

        return true;
    }

    /// <summary>Reads a length of a signature subpacket (section 5.2.3.7) and takes the subpacket.</summary>
    /// <param name="subpacket">The type octet and the data.</param>
    /// <returns>Whether there was one.</returns>
    internal bool TryReadSubpacket(out ReadOnlySpan<byte> subpacket)
    {
        subpacket = default;
        if (!TryReadByte(out byte first))
        {
            return false;
        }

        uint length = first;
        if (first == 255)
        {
            if (!TryReadNumber(4, out length))
            {
                return false;
            }
        }
        else if (first >= 192)
        {
            if (!TryReadByte(out byte second))
            {
                return false;
            }

            length = (uint)(((first - 192) << 8) + second + 192);
        }

        return length > 0 && TryTake(length, out subpacket);
    }

    // The lengths of the current format (section 4.2.1). Only packets of data may come in parts.
    private bool TryReadBody(int type, out ReadOnlySpan<byte> body)
    {
        body = default;
        MemoryStream? parts = null;
        while (TryReadByte(out byte first))
        {
            uint length;
            bool partial = first is >= 224 and < 255;
            if (first < 192)
            {
                length = first;
            }
            else if (first < 224)
            {
                if (!TryReadByte(out byte second))
                {
                    return false;
                }

                length = (uint)(((first - 192) << 8) + second + 192);
            }
            else if (partial)
            {
                length = 1u << (first & 0x1F);
            }
            else if (!TryReadNumber(4, out length))
            {
                return false;
            }

            if (!TryTake(length, out ReadOnlySpan<byte> part))
            {
                return false;
            }

            if (!partial && parts is null)
            {
                body = part;
                return true;
            }

            if (type is not (OpenPgpPacketType.CompressedData or OpenPgpPacketType.EncryptedData or OpenPgpPacketType.LiteralData or OpenPgpPacketType.IntegrityProtectedData))
            {
                return false;
            }

            parts ??= new MemoryStream();
            parts.Write(part);
            if (!partial)
            {
                body = parts.ToArray();
                return true;
            }
        }

        return false;
    }
}
