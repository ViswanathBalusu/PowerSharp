// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Security.Cryptography;
using PowerSharp.Import.Pdf.Syntax;
using PowerSharp.Security.Ciphers;

namespace PowerSharp.Import.Pdf.Security;

/// <summary>The entries of an encryption dictionary that the key derivation of revisions 2 to 4 uses (ISO 32000-2 tables 20 and 21).</summary>
/// <param name="Revision">The <c>/R</c> entry: 2, 3 or 4.</param>
/// <param name="KeyLength">The length of the file key in bytes: 5 to 16.</param>
/// <param name="OwnerEntry">The 32 bytes of <c>/O</c>.</param>
/// <param name="UserEntry">The 32 bytes of <c>/U</c>.</param>
/// <param name="Permissions">The <c>/P</c> entry.</param>
/// <param name="FileId">The first element of the <c>/ID</c> array of the trailer; empty when there is none.</param>
/// <param name="EncryptMetadata">The <c>/EncryptMetadata</c> entry.</param>
internal sealed record LegacyEncryption(
    int Revision,
    int KeyLength,
    ReadOnlyMemory<byte> OwnerEntry,
    ReadOnlyMemory<byte> UserEntry,
    int Permissions,
    ReadOnlyMemory<byte> FileId,
    bool EncryptMetadata);

/// <summary>
/// The algorithms of the standard security handler for revisions 2 to 4 that a reader needs (ISO 32000-2 section 7.6.4, spec 31 FR-IMP-080, FR-IMP-081):
/// the file key from the user password (Algorithm 2), the check of the user password (Algorithms 4 to 6), the user password from the owner password
/// (Algorithms 3 and 7), and the key of one object (Algorithm 1).
/// </summary>
/// <remarks>
/// MD5 comes from .NET and RC4, which .NET does not have, from <see cref="Rc4"/>. Both are broken; they are here to read old files only. Buffers that held a
/// password or a key are cleared (FR-IMP-089).
/// </remarks>
#pragma warning disable CA5351 // ISO 32000-2 defines these algorithms with MD5; they only read files that others encrypted.
internal static class LegacyKeyDerivation
{
    /// <summary>The length of a padded password, of <c>/O</c> and of <c>/U</c>.</summary>
    public const int EntryLength = 32;

    private const int DigestLength = 16;
    private const int DigestRounds = 50;
    private const int LastCipherRound = 19;

    // Algorithm 2 step a.
    private static ReadOnlySpan<byte> Padding =>
    [
        0x28, 0xBF, 0x4E, 0x5E, 0x4E, 0x75, 0x8A, 0x41, 0x64, 0x00, 0x4E, 0x56, 0xFF, 0xFA, 0x01, 0x08,
        0x2E, 0x2E, 0x00, 0xB6, 0xD0, 0x68, 0x3E, 0x80, 0x2F, 0x0C, 0xA9, 0xFE, 0x64, 0x53, 0x69, 0x7A,
    ];

    /// <summary>Encodes a password in PDFDocEncoding, up to the 32 bytes that count.</summary>
    /// <param name="password">The password.</param>
    /// <returns>The bytes, or <see langword="null"/> when a character is outside the encoding, so that no file can have this password.</returns>
    public static byte[]? EncodePassword(ReadOnlySpan<char> password)
    {
        byte[] encoded = new byte[Math.Min(password.Length, EntryLength)];
        for (int i = 0; i < password.Length; i++)
        {
            int code = -1;
            for (int candidate = 0; candidate <= byte.MaxValue; candidate++)
            {
                if (PdfTextString.PdfDocCharacter((byte)candidate) == password[i])
                {
                    code = candidate;
                    break;
                }
            }

            if (code < 0)
            {
                CryptographicOperations.ZeroMemory(encoded);
                return null;
            }

            if (i < encoded.Length)
            {
                encoded[i] = (byte)code;
            }
        }

        return encoded;
    }

    /// <summary>Checks a user password (Algorithm 6).</summary>
    /// <param name="password">The password bytes.</param>
    /// <param name="encryption">The entries of the encryption dictionary.</param>
    /// <returns>The file key, or <see langword="null"/> when the password is wrong. The caller clears it.</returns>
    public static byte[]? TryUserPassword(ReadOnlySpan<byte> password, LegacyEncryption encryption)
    {
        byte[] fileKey = ComputeFileKey(password, encryption);
        Span<byte> expected = stackalloc byte[EntryLength];
        int compared = ComputeUserEntry(fileKey, encryption, expected);
        if (CryptographicOperations.FixedTimeEquals(expected[..compared], encryption.UserEntry.Span[..compared]))
        {
            return fileKey;
        }

        CryptographicOperations.ZeroMemory(fileKey);
        return null;
    }

    /// <summary>Checks an owner password (Algorithm 7): it decrypts <c>/O</c> to the user password.</summary>
    /// <param name="password">The password bytes.</param>
    /// <param name="encryption">The entries of the encryption dictionary.</param>
    /// <returns>The file key, or <see langword="null"/> when the password is wrong. The caller clears it.</returns>
    public static byte[]? TryOwnerPassword(ReadOnlySpan<byte> password, LegacyEncryption encryption)
    {
        Span<byte> digest = stackalloc byte[DigestLength];
        Span<byte> userPassword = stackalloc byte[EntryLength];
        try
        {
            // Algorithm 3 steps a to d: the key that encrypted /O. Every round hashes the whole digest.
            Pad(password, userPassword);
            _ = MD5.HashData(userPassword, digest);
            for (int i = 0; encryption.Revision >= 3 && i < DigestRounds; i++)
            {
                _ = MD5.HashData(digest, digest);
            }

            encryption.OwnerEntry.Span[..EntryLength].CopyTo(userPassword);
            for (int round = encryption.Revision >= 3 ? LastCipherRound : 0; round >= 0; round--)
            {
                ApplyRound(digest[..encryption.KeyLength], round, userPassword);
            }

            return TryUserPassword(userPassword, encryption);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(digest);
            CryptographicOperations.ZeroMemory(userPassword);
        }
    }

    /// <summary>Derives the key of the strings and the stream of one object (Algorithm 1).</summary>
    /// <param name="fileKey">The file key.</param>
    /// <param name="objectNumber">The object number, of which the low 24 bits count.</param>
    /// <param name="generation">The generation number, of which the low 16 bits count.</param>
    /// <param name="aes">Whether the key is for AES, which adds <c>sAlT</c> to the digest.</param>
    /// <returns>The key: five bytes longer than the file key, but at most 16. The caller clears it.</returns>
    public static byte[] DeriveObjectKey(ReadOnlySpan<byte> fileKey, int objectNumber, int generation, bool aes)
    {
        Span<byte> input = stackalloc byte[fileKey.Length + 9];
        Span<byte> digest = stackalloc byte[DigestLength];
        try
        {
            fileKey.CopyTo(input);
            Span<byte> tail = input[fileKey.Length..];
            tail[0] = (byte)objectNumber;
            tail[1] = (byte)(objectNumber >> 8);
            tail[2] = (byte)(objectNumber >> 16);
            tail[3] = (byte)generation;
            tail[4] = (byte)(generation >> 8);
            "sAlT"u8.CopyTo(tail[5..]);
            _ = MD5.HashData(aes ? input : input[..^4], digest);
            return digest[..Math.Min(fileKey.Length + 5, DigestLength)].ToArray();
        }
        finally
        {
            CryptographicOperations.ZeroMemory(input);
            CryptographicOperations.ZeroMemory(digest);
        }
    }

    // Algorithm 2.
    private static byte[] ComputeFileKey(ReadOnlySpan<byte> password, LegacyEncryption encryption)
    {
        Span<byte> padded = stackalloc byte[EntryLength];
        Span<byte> digest = stackalloc byte[DigestLength];
        try
        {
            Pad(password, padded);
            using var md5 = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
            md5.AppendData(padded);
            md5.AppendData(encryption.OwnerEntry.Span[..EntryLength]);
            Span<byte> number = stackalloc byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(number, encryption.Permissions);
            md5.AppendData(number);
            md5.AppendData(encryption.FileId.Span);
            if (encryption.Revision >= 4 && !encryption.EncryptMetadata)
            {
                BinaryPrimitives.WriteInt32LittleEndian(number, -1);
                md5.AppendData(number);
            }

            _ = md5.GetHashAndReset(digest);
            for (int i = 0; encryption.Revision >= 3 && i < DigestRounds; i++)
            {
                _ = MD5.HashData(digest[..encryption.KeyLength], digest);
            }

            return digest[..encryption.KeyLength].ToArray();
        }
        finally
        {
            CryptographicOperations.ZeroMemory(padded);
            CryptographicOperations.ZeroMemory(digest);
        }
    }

    // Algorithm 4 for revision 2 and Algorithm 5 for the others, whose last 16 bytes are arbitrary; returns how many bytes to compare.
    private static int ComputeUserEntry(ReadOnlySpan<byte> fileKey, LegacyEncryption encryption, Span<byte> entry)
    {
        if (encryption.Revision == 2)
        {
            Rc4.Transform(fileKey, Padding, entry);
            return EntryLength;
        }

        using var md5 = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
        md5.AppendData(Padding);
        md5.AppendData(encryption.FileId.Span);
        _ = md5.GetHashAndReset(entry);
        for (int round = 0; round <= LastCipherRound; round++)
        {
            ApplyRound(fileKey, round, entry[..DigestLength]);
        }

        return DigestLength;
    }

    // RC4 with every byte of the key combined with the number of the round by exclusive or.
    private static void ApplyRound(ReadOnlySpan<byte> key, int round, Span<byte> data)
    {
        Span<byte> roundKey = stackalloc byte[key.Length];
        try
        {
            for (int i = 0; i < key.Length; i++)
            {
                roundKey[i] = (byte)(key[i] ^ round);
            }

            Rc4.Transform(roundKey, data, data);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(roundKey);
        }
    }

    private static void Pad(ReadOnlySpan<byte> password, Span<byte> destination)
    {
        int count = Math.Min(password.Length, EntryLength);
        password[..count].CopyTo(destination);
        Padding[..(EntryLength - count)].CopyTo(destination[count..]);
    }
}
#pragma warning restore CA5351
