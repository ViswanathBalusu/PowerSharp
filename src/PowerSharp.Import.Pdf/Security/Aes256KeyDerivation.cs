// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using PowerSharp.Text.Unicode;

namespace PowerSharp.Import.Pdf.Security;

/// <summary>The entries of an encryption dictionary that the key derivation of revision 6 uses (ISO 32000-2 table 21).</summary>
/// <param name="OwnerEntry">The 48 bytes of <c>/O</c>: a hash, the validation salt and the key salt.</param>
/// <param name="UserEntry">The 48 bytes of <c>/U</c>.</param>
/// <param name="OwnerKeyEntry">The 32 bytes of <c>/OE</c>.</param>
/// <param name="UserKeyEntry">The 32 bytes of <c>/UE</c>.</param>
internal sealed record Aes256Encryption(
    ReadOnlyMemory<byte> OwnerEntry,
    ReadOnlyMemory<byte> UserEntry,
    ReadOnlyMemory<byte> OwnerKeyEntry,
    ReadOnlyMemory<byte> UserKeyEntry);

/// <summary>
/// The algorithms of the standard security handler for revision 6 that a reader needs (spec 31 FR-IMP-080, FR-IMP-081): the file key from a password
/// (ISO 32000-2 Algorithm 2.A) with the hash of Algorithm 2.B, and the check of <c>/Perms</c> (Algorithm 13).
/// </summary>
/// <remarks>
/// Passwords come prepared from <see cref="EncodePassword"/>. Buffers that held a password or a key are cleared (FR-IMP-089).
/// </remarks>
internal static class Aes256KeyDerivation
{
    /// <summary>The length of <c>/O</c> and <c>/U</c>.</summary>
    public const int EntryLength = 48;

    /// <summary>The length of the file key, of <c>/OE</c> and of <c>/UE</c>.</summary>
    public const int KeyLength = 32;

    /// <summary>The length of <c>/Perms</c>.</summary>
    public const int PermsLength = 16;

    private const int HashLength = 32;
    private const int SaltLength = 8;
    private const int Repetitions = 64;
    private const int MinRounds = 64;
    private const int LongestDigest = 64;
    private const int MaxPasswordBytes = 127;

    /// <summary>Encodes a password: SASLprep, UTF-8, and at most 127 bytes.</summary>
    /// <param name="password">The password.</param>
    /// <returns>The bytes, or <see langword="null"/> when SASLprep prohibits a character, so that no file can have this password.</returns>
    public static byte[]? EncodePassword(ReadOnlySpan<char> password)
    {
        // SASLprep changes nothing in printable ASCII, so that no string is made of nearly every password.
        if (password.Length <= MaxPasswordBytes && !password.ContainsAnyExceptInRange(' ', '~'))
        {
            byte[] encoded = new byte[password.Length];
            _ = Encoding.ASCII.GetBytes(password, encoded);
            return encoded;
        }

        return SaslPrepProfile.TryPrepareToUtf8(password.ToString());
    }

    /// <summary>Checks a user password.</summary>
    /// <param name="password">The prepared password bytes.</param>
    /// <param name="encryption">The entries of the encryption dictionary.</param>
    /// <returns>The file key, or <see langword="null"/> when the password is wrong. The caller clears it.</returns>
    public static byte[]? TryUserPassword(ReadOnlySpan<byte> password, Aes256Encryption encryption)
    {
        return TryPassword(password, encryption.UserEntry.Span, encryption.UserKeyEntry.Span, default);
    }

    /// <summary>Checks an owner password, whose hashes include the 48 bytes of <c>/U</c>.</summary>
    /// <param name="password">The prepared password bytes.</param>
    /// <param name="encryption">The entries of the encryption dictionary.</param>
    /// <returns>The file key, or <see langword="null"/> when the password is wrong. The caller clears it.</returns>
    public static byte[]? TryOwnerPassword(ReadOnlySpan<byte> password, Aes256Encryption encryption)
    {
        return TryPassword(password, encryption.OwnerEntry.Span, encryption.OwnerKeyEntry.Span, encryption.UserEntry.Span);
    }

    /// <summary>Reads the permissions that <c>/Perms</c> protects.</summary>
    /// <param name="fileKey">The file key.</param>
    /// <param name="perms">The 16 bytes of <c>/Perms</c>.</param>
    /// <param name="permissions">The permission bits.</param>
    /// <returns><see langword="false"/> when the entry does not decrypt to the letters <c>adb</c> in the bytes 9 to 11.</returns>
    public static bool TryReadPermissions(ReadOnlySpan<byte> fileKey, ReadOnlySpan<byte> perms, out int permissions)
    {
        using var aes = Aes.Create();
        aes.SetKey(fileKey);
        Span<byte> block = stackalloc byte[PermsLength];
        _ = aes.DecryptEcb(perms, block, PaddingMode.None);
        permissions = BinaryPrimitives.ReadInt32LittleEndian(block);
        return block[9] == 'a' && block[10] == 'd' && block[11] == 'b';
    }

    /// <summary>Computes the hash of a password (Algorithm 2.B).</summary>
    /// <param name="password">The prepared password bytes.</param>
    /// <param name="salt">The validation salt or the key salt.</param>
    /// <param name="userEntry">The 48 bytes of <c>/U</c> for the owner password; empty for the user password.</param>
    /// <returns>The 32 bytes of the hash. The caller clears them.</returns>
    public static byte[] ComputeHash(ReadOnlySpan<byte> password, ReadOnlySpan<byte> salt, ReadOnlySpan<byte> userEntry)
    {
        Span<byte> digest = stackalloc byte[LongestDigest];
        int longest = (password.Length + LongestDigest + userEntry.Length) * Repetitions;
        byte[] keyInput = new byte[longest];
        byte[] keyOutput = new byte[longest];
        try
        {
            using (var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
            {
                sha.AppendData(password);
                sha.AppendData(salt);
                sha.AppendData(userEntry);
                _ = sha.GetHashAndReset(digest);
            }

            using var aes = Aes.Create();
            int digestLength = HashLength;
            for (int round = 1; ; round++)
            {
                // Step a: 64 repetitions of the password, the digest and the user entry.
                int part = password.Length + digestLength + userEntry.Length;
                Span<byte> input = keyInput.AsSpan(0, part * Repetitions);
                password.CopyTo(input);
                digest[..digestLength].CopyTo(input[password.Length..]);
                userEntry.CopyTo(input[(password.Length + digestLength)..]);
                for (int i = 1; i < Repetitions; i++)
                {
                    input[..part].CopyTo(input[(i * part)..]);
                }

                // Step b: AES-128 in CBC mode, with the two halves of the digest as the key and the initialization vector.
                Span<byte> output = keyOutput.AsSpan(0, input.Length);
                aes.SetKey(digest[..16]);
                _ = aes.EncryptCbc(input, digest[16..32], output, PaddingMode.None);

                // Steps c and d: the first 16 bytes as a number modulo 3 choose the digest. 256 is 1 modulo 3, so the sum of the bytes decides.
                int sum = 0;
                foreach (byte value in output[..16])
                {
                    sum += value;
                }

                digestLength = (sum % 3) switch
                {
                    0 => SHA256.HashData(output, digest),
                    1 => SHA384.HashData(output, digest),
                    _ => SHA512.HashData(output, digest),
                };

                // Steps e and f: at least 64 rounds, and then until the last byte is no more than the number of the round less 32.
                if (round >= MinRounds && output[^1] <= round - 32)
                {
                    return digest[..HashLength].ToArray();
                }
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(digest);
            CryptographicOperations.ZeroMemory(keyInput);
            CryptographicOperations.ZeroMemory(keyOutput);
        }
    }

    private static byte[]? TryPassword(ReadOnlySpan<byte> password, ReadOnlySpan<byte> entry, ReadOnlySpan<byte> keyEntry, ReadOnlySpan<byte> userEntry)
    {
        byte[] check = ComputeHash(password, entry.Slice(HashLength, SaltLength), userEntry);
        bool accepted = CryptographicOperations.FixedTimeEquals(check, entry[..HashLength]);
        CryptographicOperations.ZeroMemory(check);
        if (!accepted)
        {
            return null;
        }

        byte[] intermediateKey = ComputeHash(password, entry.Slice(HashLength + SaltLength, SaltLength), userEntry);
        try
        {
            using var aes = Aes.Create();
            aes.SetKey(intermediateKey);
            Span<byte> vector = stackalloc byte[16];
            vector.Clear();
            byte[] fileKey = new byte[KeyLength];
            _ = aes.DecryptCbc(keyEntry, vector, fileKey, PaddingMode.None);
            return fileKey;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(intermediateKey);
        }
    }
}
