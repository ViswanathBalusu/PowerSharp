// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;

namespace PowerSharp.Import.Pdf.Fonts.Type1;

/// <summary>The containers and the encryption of Type 1 font programs (Adobe Type 1 Font Format, chapter 7; T31.11.05, FR-IMP-187).</summary>
internal static class Eexec
{
    /// <summary>The key of the encrypted portion of a font program.</summary>
    public const ushort FileKey = 55665;

    /// <summary>The key of charstrings and subroutines.</summary>
    public const ushort CharstringKey = 4330;

    private const int FileRandomBytes = 4;
    private const ushort C1 = 52845;
    private const ushort C2 = 22719;

    /// <summary>Decrypts bytes and drops the random bytes at their start (section 7.1).</summary>
    /// <param name="cipher">The encrypted bytes.</param>
    /// <param name="key">The initial key.</param>
    /// <param name="skip">The number of random bytes; a negative number means that the bytes are not encrypted at all.</param>
    /// <returns>The plain bytes; empty when there are not more than the random ones.</returns>
    public static byte[] Decrypt(ReadOnlySpan<byte> cipher, ushort key, int skip)
    {
        if (skip < 0)
        {
            return cipher.ToArray();
        }

        if (skip >= cipher.Length)
        {
            return [];
        }

        byte[] plain = new byte[cipher.Length - skip];
        ushort state = key;
        for (int i = 0; i < cipher.Length; i++)
        {
            byte value = cipher[i];
            if (i >= skip)
            {
                plain[i - skip] = (byte)(value ^ (state >> 8));
            }

            state = unchecked((ushort)(((value + state) * C1) + C2));
        }

        return plain;
    }

    /// <summary>
    /// Splits a font program into its clear text and its decrypted private portion. The keyword <c>eexec</c> decides where the encrypted bytes start,
    /// because the <c>/Length1</c> of many files is wrong; hexadecimal digits are recognized as in section 7.2. A program without the keyword is
    /// its own private portion.
    /// </summary>
    /// <param name="program">The font program, with or without the segment headers of the PFB format.</param>
    /// <returns>The two portions.</returns>
    public static (ReadOnlyMemory<byte> Clear, ReadOnlyMemory<byte> Private) Open(ReadOnlyMemory<byte> program)
    {
        ReadOnlyMemory<byte> data = RemoveSegments(program);
        ReadOnlySpan<byte> bytes = data.Span;
        int start = FindKeyword(bytes);
        if (start < 0)
        {
            return (data, data);
        }

        ReadOnlyMemory<byte> clear = data[..start];
        while (start < bytes.Length && IsWhiteSpace(bytes[start]))
        {
            start++;
        }

        ReadOnlySpan<byte> cipher = bytes[start..];
        byte[] plain = IsHexadecimal(cipher) ? Decrypt(ReadHexadecimal(cipher), FileKey, FileRandomBytes) : Decrypt(cipher, FileKey, FileRandomBytes);
        return (clear, plain);
    }

    // The word itself, not a part of another one and not in front of anything but white space.
    private static int FindKeyword(ReadOnlySpan<byte> bytes)
    {
        ReadOnlySpan<byte> keyword = "eexec"u8;
        int position = 0;
        while (bytes[position..].IndexOf(keyword) is >= 0 and var found)
        {
            int start = position + found;
            position = start + keyword.Length;
            if ((start == 0 || IsWhiteSpace(bytes[start - 1])) && position < bytes.Length && IsWhiteSpace(bytes[position]))
            {
                return position;
            }
        }

        return -1;
    }

    // PFB (Adobe Technical Note #5040): 128, a type (1 text, 2 binary, 3 end) and the length of the segment, low byte first.
    private static ReadOnlyMemory<byte> RemoveSegments(ReadOnlyMemory<byte> program)
    {
        ReadOnlySpan<byte> bytes = program.Span;
        if (bytes.Length < 6 || bytes[0] != 0x80 || bytes[1] is not (1 or 2))
        {
            return program;
        }

        var joined = new List<byte>(bytes.Length);
        int position = 0;
        while (bytes.Length - position >= 6 && bytes[position] == 0x80 && bytes[position + 1] is (1 or 2))
        {
            uint length = BinaryPrimitives.ReadUInt32LittleEndian(bytes[(position + 2)..]);
            position += 6;
            int count = (int)Math.Min(length, (uint)(bytes.Length - position));
            joined.AddRange(bytes.Slice(position, count));
            position += count;
        }

        return joined.ToArray();
    }

    private static bool IsHexadecimal(ReadOnlySpan<byte> cipher)
    {
        if (cipher.Length < FileRandomBytes)
        {
            return false;
        }

        foreach (byte value in cipher[..FileRandomBytes])
        {
            if (!char.IsAsciiHexDigit((char)value))
            {
                return false;
            }
        }

        return true;
    }

    private static byte[] ReadHexadecimal(ReadOnlySpan<byte> digits)
    {
        byte[] values = new byte[(digits.Length + 1) / 2];
        int count = 0;
        foreach (byte digit in digits)
        {
            if (!char.IsAsciiHexDigit((char)digit))
            {
                if (IsWhiteSpace(digit))
                {
                    continue;
                }

                break;
            }

            int value = char.IsAsciiDigit((char)digit) ? digit - '0' : (digit | 0x20) - 'a' + 10;
            values[count / 2] |= (byte)(count % 2 == 0 ? value << 4 : value);
            count++;
        }

        return values[..(count / 2)];
    }

    private static bool IsWhiteSpace(byte value)
    {
        return value is (byte)' ' or (byte)'\t' or (byte)'\r' or (byte)'\n';
    }
}
