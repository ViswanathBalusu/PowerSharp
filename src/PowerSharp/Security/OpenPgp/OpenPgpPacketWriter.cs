// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.IO;
using System.Numerics;

namespace PowerSharp.Security.OpenPgp;

/// <summary>Writes the packets of an OpenPGP message and the values in them (RFC 9580 sections 3.2 and 4.2.1).</summary>
internal static class OpenPgpPacketWriter
{
    /// <summary>Writes a packet with a header of the current format.</summary>
    /// <param name="output">The stream.</param>
    /// <param name="type">The packet type.</param>
    /// <param name="body">The body.</param>
    internal static void WritePacket(Stream output, int type, ReadOnlySpan<byte> body)
    {
        output.WriteByte((byte)(0xC0 | type));
        int length = body.Length;
        if (length < 192)
        {
            output.WriteByte((byte)length);
        }
        else if (length < 8384)
        {
            output.WriteByte((byte)(((length - 192) >> 8) + 192));
            output.WriteByte((byte)(length - 192));
        }
        else
        {
            Span<byte> number = stackalloc byte[4];
            BinaryPrimitives.WriteInt32BigEndian(number, length);
            output.WriteByte(255);
            output.Write(number);
        }

        output.Write(body);
    }

    /// <summary>Writes a multiprecision integer: the number of its bits and its octets without leading zeros.</summary>
    /// <param name="output">The stream.</param>
    /// <param name="value">The octets, the most significant one first.</param>
    internal static void WriteInteger(Stream output, ReadOnlySpan<byte> value)
    {
        while (value.Length > 0 && value[0] == 0)
        {
            value = value[1..];
        }

        int bits = value.IsEmpty ? 0 : (value.Length * 8) - (BitOperations.LeadingZeroCount((uint)value[0]) - 24);
        output.WriteByte((byte)(bits >> 8));
        output.WriteByte((byte)bits);
        output.Write(value);
    }
}
