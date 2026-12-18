// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Security.Cryptography;
using PowerSharp.Export.Pdf.Writer;

namespace PowerSharp.Export.Pdf.Security;

/// <summary>
/// The key and verifier algorithms of the standard security handler for revision 6 (AES-256, <c>/V 5 /R 6</c>; ISO 32000-2 sections
/// 7.6.4.3.3 and 7.6.4.4; spec 27 FR-PDF-360, FR-PDF-364, FR-PDF-365): the hash of Algorithm 2.B, the <c>/U</c> and <c>/UE</c> entries
/// (Algorithm 8), the <c>/O</c> and <c>/OE</c> entries (Algorithm 9), the <c>/Perms</c> entry (Algorithm 10) and the recovery of the file
/// key from either password (Algorithm 2.A).
/// </summary>
/// <remarks>
/// <para>
/// Unlike revisions 2 to 4, the file encryption key is not derived from a password: it is 32 random bytes, and each password only
/// protects a copy of it (<c>/UE</c> and <c>/OE</c>). The class is a set of pure functions over bytes. Passwords are the bytes that
/// <see cref="SaslPrep.PrepareToUtf8"/> returns (at most 127); it does not choose <c>/P</c> (the permission policy does) or encrypt any object (the
/// AES-256 per-object cipher is <see cref="AesCbc"/> with the file key itself, FR-PDF-370).
/// </para>
/// <para>
/// <see cref="Compute"/> takes its randomness from one <see cref="SecurityRandom"/>, in a fixed order, so a deterministic source gives
/// byte-identical entries (FR-PDF-379): the file key (32 bytes), the validation salt and the key salt of <c>/U</c> (8 bytes each), the
/// validation salt and the key salt of <c>/O</c> (8 bytes each) and the 4 random bytes of <c>/Perms</c>.
/// </para>
/// <para>
/// Intermediate buffers that held a password or a key are cleared before the methods return. The cost of Algorithm 2.B is 64 or more
/// rounds of AES-128 over at most 15 KB each; <see cref="Compute"/> runs it four times.
/// </para>
/// </remarks>
internal static class StandardSecurityR6
{
    /// <summary>The length of the file encryption key, in bytes.</summary>
    public const int FileKeyLength = 32;

    /// <summary>The length of a validation salt and of a key salt, in bytes.</summary>
    public const int SaltLength = 8;

    /// <summary>The length of the hash that Algorithm 2.B returns, in bytes.</summary>
    public const int HashLength = 32;

    /// <summary>The length of <c>/U</c> and of <c>/O</c>: the hash, the validation salt and the key salt.</summary>
    public const int VerifierLength = HashLength + SaltLength + SaltLength;

    /// <summary>The length of <c>/UE</c> and of <c>/OE</c>: the file key, encrypted.</summary>
    public const int KeyEntryLength = FileKeyLength;

    /// <summary>The length of <c>/Perms</c>, in bytes.</summary>
    public const int PermsLength = 16;

    /// <summary>The value that <c>/Length</c> shows for the revision 6 handler, in bits.</summary>
    public const int KeyLengthBits = 256;

    /// <summary>The key length in bytes that the <c>AESV3</c> crypt filter states in its <c>/Length</c> entry (FR-PDF-360).</summary>
    public const int Aes256CryptFilterLength = 32;

    private const int HashRepeats = 64;
    private const int AesBlock = 16;

    /// <summary>Gets the name of the crypt filter that <c>/StmF</c> and <c>/StrF</c> select: <c>StdCF</c> (FR-PDF-360).</summary>
    public static ReadOnlySpan<byte> StandardCryptFilterName => "StdCF"u8;

    /// <summary>
    /// Computes the hash of Algorithm 2.B (ISO 32000-2 section 7.6.4.3.4): SHA-256 of the input, then at least 64 rounds that AES-128-CBC encrypt
    /// 64 repetitions of password, previous hash and user entry, and pick SHA-256, SHA-384 or SHA-512 from the ciphertext.
    /// </summary>
    /// <param name="password">The prepared password bytes, 0 to 127.</param>
    /// <param name="salt">The 8-byte validation salt or key salt.</param>
    /// <param name="userEntry">The 48-byte <c>/U</c> entry when the owner password is hashed, empty when the user password is.</param>
    /// <returns>The first 32 bytes of the final hash.</returns>
    /// <exception cref="ArgumentException"><paramref name="password"/> has more than 127 bytes, <paramref name="salt"/> is not 8 bytes, or <paramref name="userEntry"/> is neither empty nor 48 bytes.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.PowerSharpException">The platform has no AES, code <c>PS2735</c>.</exception>
    public static byte[] ComputeHash(ReadOnlySpan<byte> password, ReadOnlySpan<byte> salt, ReadOnlySpan<byte> userEntry)
    {
        using Aes aes = AesCbc.CreatePlatformAes();
        return ComputeHash(aes, password, salt, userEntry);
    }

    /// <summary>
    /// Computes the <c>/Perms</c> entry (Algorithm 10): the permission bits, 0xFFFFFFFF, <c>T</c> or <c>F</c> for <c>EncryptMetadata</c>,
    /// the letters <c>adb</c> and 4 random bytes, encrypted with AES-256 in ECB mode under the file key.
    /// </summary>
    /// <param name="fileKey">The 32-byte file encryption key.</param>
    /// <param name="permissions">The signed 32-bit <c>/P</c> value; its four bytes are stored least significant first.</param>
    /// <param name="encryptMetadata">Whether the XMP metadata stream is encrypted.</param>
    /// <param name="random">The source of the four random bytes.</param>
    /// <returns>The 16-byte entry.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="random"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="fileKey"/> is not 32 bytes long.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.PowerSharpException">The platform has no AES, code <c>PS2735</c>.</exception>
    public static byte[] ComputePermsEntry(ReadOnlySpan<byte> fileKey, int permissions, bool encryptMetadata, SecurityRandom random)
    {
        ArgumentNullException.ThrowIfNull(random);
        RequireFileKey(fileKey);
        using Aes aes = AesCbc.CreatePlatformAes();
        return ComputePermsEntry(aes, fileKey, permissions, encryptMetadata, random);
    }

    /// <summary>
    /// Computes the file key and the six entries of a document from its passwords: a random file key (Algorithm 2.A states that the
    /// readers recover it), then <c>/U</c> and <c>/UE</c> (Algorithm 8), <c>/O</c> and <c>/OE</c> (Algorithm 9) and <c>/Perms</c> (Algorithm 10).
    /// </summary>
    /// <param name="userPassword">The prepared user password, 0 to 127 bytes.</param>
    /// <param name="ownerPassword">The prepared owner password, 0 to 127 bytes. Unlike revisions 2 to 4, an empty one is the empty password.</param>
    /// <param name="permissions">The signed 32-bit <c>/P</c> value.</param>
    /// <param name="encryptMetadata">Whether the XMP metadata stream is encrypted.</param>
    /// <param name="random">The source of the file key, the salts and the random bytes of <c>/Perms</c>; see the remarks of the class for the order.</param>
    /// <returns>The values.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="random"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">A password has more than 127 bytes.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.PowerSharpException">The platform has no AES, code <c>PS2735</c>.</exception>
    public static Entries Compute(ReadOnlySpan<byte> userPassword, ReadOnlySpan<byte> ownerPassword, int permissions, bool encryptMetadata, SecurityRandom random)
    {
        ArgumentNullException.ThrowIfNull(random);
        RequirePassword(userPassword, nameof(userPassword));
        RequirePassword(ownerPassword, nameof(ownerPassword));

        using Aes aes = AesCbc.CreatePlatformAes();
        byte[] fileKey = new byte[FileKeyLength];
        random.Fill(fileKey);

        Span<byte> salts = stackalloc byte[4 * SaltLength];
        random.Fill(salts);
        ReadOnlySpan<byte> userValidationSalt = salts[..SaltLength];
        ReadOnlySpan<byte> userKeySalt = salts.Slice(SaltLength, SaltLength);
        ReadOnlySpan<byte> ownerValidationSalt = salts.Slice(2 * SaltLength, SaltLength);
        ReadOnlySpan<byte> ownerKeySalt = salts.Slice(3 * SaltLength, SaltLength);

        // Algorithm 8: /U is the hash with the validation salt, then both salts; /UE is the file key encrypted under the hash with the key salt.
        byte[] user = new byte[VerifierLength];
        ComputeHash(aes, userPassword, userValidationSalt, default).CopyTo(user, 0);
        userValidationSalt.CopyTo(user.AsSpan(HashLength));
        userKeySalt.CopyTo(user.AsSpan(HashLength + SaltLength));
        byte[] userKey = EncryptFileKey(aes, ComputeHash(aes, userPassword, userKeySalt, default), fileKey);

        // Algorithm 9: the same with the owner password, and the 48 bytes of /U appended to every hash input.
        byte[] owner = new byte[VerifierLength];
        ComputeHash(aes, ownerPassword, ownerValidationSalt, user).CopyTo(owner, 0);
        ownerValidationSalt.CopyTo(owner.AsSpan(HashLength));
        ownerKeySalt.CopyTo(owner.AsSpan(HashLength + SaltLength));
        byte[] ownerKey = EncryptFileKey(aes, ComputeHash(aes, ownerPassword, ownerKeySalt, user), fileKey);

        byte[] perms = ComputePermsEntry(aes, fileKey, permissions, encryptMetadata, random);
        CryptographicOperations.ZeroMemory(salts);
        return new Entries(fileKey, user, userKey, owner, ownerKey, perms);
    }

    /// <summary>
    /// Recovers the file key with the user password (Algorithm 2.A, user branch): the password is accepted when the hash with the
    /// validation salt of <c>/U</c> equals its first 32 bytes, and then <c>/UE</c> is decrypted under the hash with the key salt.
    /// </summary>
    /// <param name="password">The prepared password bytes.</param>
    /// <param name="userEntry">The 48-byte <c>/U</c> entry.</param>
    /// <param name="userKeyEntry">The 32-byte <c>/UE</c> entry.</param>
    /// <returns>The file key, or <see langword="null"/> when the password is not the user password.</returns>
    /// <exception cref="ArgumentException">A value has the wrong length.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.PowerSharpException">The platform has no AES, code <c>PS2735</c>.</exception>
    public static byte[]? TryRecoverFileKeyWithUserPassword(ReadOnlySpan<byte> password, ReadOnlySpan<byte> userEntry, ReadOnlySpan<byte> userKeyEntry)
    {
        RequirePassword(password, nameof(password));
        RequireLength(userEntry, VerifierLength, nameof(userEntry));
        RequireLength(userKeyEntry, KeyEntryLength, nameof(userKeyEntry));
        using Aes aes = AesCbc.CreatePlatformAes();
        return Recover(aes, password, userEntry, userKeyEntry, default);
    }

    /// <summary>
    /// Recovers the file key with the owner password (Algorithm 2.A, owner branch): the same as the user branch, with <c>/O</c> and <c>/OE</c>
    /// and the 48 bytes of <c>/U</c> appended to every hash input.
    /// </summary>
    /// <param name="password">The prepared password bytes.</param>
    /// <param name="ownerEntry">The 48-byte <c>/O</c> entry.</param>
    /// <param name="ownerKeyEntry">The 32-byte <c>/OE</c> entry.</param>
    /// <param name="userEntry">The 48-byte <c>/U</c> entry.</param>
    /// <returns>The file key, or <see langword="null"/> when the password is not the owner password.</returns>
    /// <exception cref="ArgumentException">A value has the wrong length.</exception>
    /// <exception cref="PowerSharp.Primitives.Diagnostics.PowerSharpException">The platform has no AES, code <c>PS2735</c>.</exception>
    public static byte[]? TryRecoverFileKeyWithOwnerPassword(ReadOnlySpan<byte> password, ReadOnlySpan<byte> ownerEntry, ReadOnlySpan<byte> ownerKeyEntry, ReadOnlySpan<byte> userEntry)
    {
        RequirePassword(password, nameof(password));
        RequireLength(ownerEntry, VerifierLength, nameof(ownerEntry));
        RequireLength(ownerKeyEntry, KeyEntryLength, nameof(ownerKeyEntry));
        RequireLength(userEntry, VerifierLength, nameof(userEntry));
        using Aes aes = AesCbc.CreatePlatformAes();
        return Recover(aes, password, ownerEntry, ownerKeyEntry, userEntry);
    }

    /// <summary>
    /// Writes the encryption dictionary of the standard security handler for revision 6 (spec 27 FR-PDF-360, SR-PDF-009):
    /// <c>/Filter /Standard</c>, <c>/V 5</c>, <c>/R 6</c>, <c>/Length 256</c>, the crypt filter
    /// <c>/CF &lt;&lt; /StdCF &lt;&lt; /CFM /AESV3 /Length 32 &gt;&gt; &gt;&gt;</c> with <c>/StmF /StdCF</c> and <c>/StrF /StdCF</c>, then <c>/O</c>, <c>/OE</c>,
    /// <c>/U</c>, <c>/UE</c>, <c>/P</c>, <c>/Perms</c> and, only when <paramref name="encryptMetadata"/> is <see langword="false"/>, <c>/EncryptMetadata false</c>.
    /// </summary>
    /// <remarks>
    /// The value is one dictionary and nothing else: the caller opens the indirect object around it and keeps its strings out of the
    /// encryption (FR-PDF-371). The dictionary does not carry the version raise or the <c>/Extensions</c> entry of the catalog (FR-PDF-361).
    /// </remarks>
    /// <param name="values">The writer; it must be positioned where a value is due.</param>
    /// <param name="entries">The values from <see cref="Compute"/>.</param>
    /// <param name="permissions">The signed 32-bit <c>/P</c> value that <see cref="Compute"/> received.</param>
    /// <param name="encryptMetadata">Whether the XMP metadata stream is encrypted.</param>
    /// <exception cref="ArgumentNullException"><paramref name="values"/> or <paramref name="entries"/> is <see langword="null"/>.</exception>
    public static void WriteEncryptionDictionary(PdfValueWriter values, Entries entries, int permissions, bool encryptMetadata = true)
    {
        ArgumentNullException.ThrowIfNull(values);
        ArgumentNullException.ThrowIfNull(entries);

        values.BeginDictionary();
        values.WriteName("Filter"u8);
        values.WriteName("Standard"u8);
        values.WriteName("V"u8);
        values.WriteInteger(5);
        values.WriteName("R"u8);
        values.WriteInteger(6);
        values.WriteName("Length"u8);
        values.WriteInteger(KeyLengthBits);
        values.WriteName("CF"u8);
        values.BeginDictionary();
        values.WriteName(StandardCryptFilterName);
        values.BeginDictionary();
        values.WriteName("CFM"u8);
        values.WriteName("AESV3"u8);
        values.WriteName("Length"u8);
        values.WriteInteger(Aes256CryptFilterLength);
        values.EndDictionary();
        values.EndDictionary();
        values.WriteName("StmF"u8);
        values.WriteName(StandardCryptFilterName);
        values.WriteName("StrF"u8);
        values.WriteName(StandardCryptFilterName);
        values.WriteName("O"u8);
        values.WriteHexString(entries.OwnerEntry);
        values.WriteName("OE"u8);
        values.WriteHexString(entries.OwnerKeyEntry);
        values.WriteName("U"u8);
        values.WriteHexString(entries.UserEntry);
        values.WriteName("UE"u8);
        values.WriteHexString(entries.UserKeyEntry);
        values.WriteName("P"u8);
        values.WriteInteger(permissions);
        values.WriteName("Perms"u8);
        values.WriteHexString(entries.Perms);
        if (!encryptMetadata)
        {
            values.WriteName("EncryptMetadata"u8);
            values.WriteBoolean(false);
        }

        values.EndDictionary();
    }

    private static byte[]? Recover(Aes aes, ReadOnlySpan<byte> password, ReadOnlySpan<byte> verifier, ReadOnlySpan<byte> keyEntry, ReadOnlySpan<byte> userEntry)
    {
        byte[] check = ComputeHash(aes, password, verifier.Slice(HashLength, SaltLength), userEntry);
        bool valid = CryptographicOperations.FixedTimeEquals(check, verifier[..HashLength]);
        CryptographicOperations.ZeroMemory(check);
        if (!valid)
        {
            return null;
        }

        byte[] intermediate = ComputeHash(aes, password, verifier.Slice(HashLength + SaltLength, SaltLength), userEntry);
        aes.SetKey(intermediate);
        CryptographicOperations.ZeroMemory(intermediate);
        byte[] fileKey = new byte[FileKeyLength];
        Span<byte> iv = stackalloc byte[AesBlock];
        iv.Clear();
        if (!aes.TryDecryptCbc(keyEntry, iv, fileKey, out int written, PaddingMode.None) || written != FileKeyLength)
        {
            throw new InvalidOperationException("The AES decryption produced an unexpected length.");
        }

        return fileKey;
    }

    private static byte[] EncryptFileKey(Aes aes, byte[] intermediateKey, byte[] fileKey)
    {
        aes.SetKey(intermediateKey);
        CryptographicOperations.ZeroMemory(intermediateKey);
        byte[] entry = new byte[KeyEntryLength];
        Span<byte> iv = stackalloc byte[AesBlock];
        iv.Clear();
        if (!aes.TryEncryptCbc(fileKey, iv, entry, out int written, PaddingMode.None) || written != KeyEntryLength)
        {
            throw new InvalidOperationException("The AES encryption produced an unexpected length.");
        }

        return entry;
    }

    private static byte[] ComputePermsEntry(Aes aes, ReadOnlySpan<byte> fileKey, int permissions, bool encryptMetadata, SecurityRandom random)
    {
        Span<byte> block = stackalloc byte[PermsLength];
        BinaryPrimitives.WriteInt32LittleEndian(block, permissions);
        block.Slice(4, 4).Fill(0xFF);
        block[8] = encryptMetadata ? (byte)'T' : (byte)'F';
        block[9] = (byte)'a';
        block[10] = (byte)'d';
        block[11] = (byte)'b';
        random.Fill(block[12..]);
        aes.SetKey(fileKey);
        byte[] entry = new byte[PermsLength];
        if (!aes.TryEncryptEcb(block, entry, PaddingMode.None, out int written) || written != PermsLength)
        {
            throw new InvalidOperationException("The AES encryption produced an unexpected length.");
        }

        CryptographicOperations.ZeroMemory(block);
        return entry;
    }

    private static byte[] ComputeHash(Aes aes, ReadOnlySpan<byte> password, ReadOnlySpan<byte> salt, ReadOnlySpan<byte> userEntry)
    {
        RequirePassword(password, nameof(password));
        RequireLength(salt, SaltLength, nameof(salt));
        if (!userEntry.IsEmpty)
        {
            RequireLength(userEntry, VerifierLength, nameof(userEntry));
        }

        // The round input is 64 copies of password || K || userEntry, with K as long as 64 bytes (the SHA-512 digest).
        int maxUnit = password.Length + 64 + userEntry.Length;
        byte[] input = new byte[maxUnit * HashRepeats];
        byte[] encrypted = new byte[maxUnit * HashRepeats];
        Span<byte> k = stackalloc byte[64];
        Span<byte> iv = stackalloc byte[AesBlock];
        int kLength = HashLength;

        // Step a: K = SHA-256(password || salt || userEntry).
        using (var sha256 = IncrementalHash.CreateHash(HashAlgorithmName.SHA256))
        {
            sha256.AppendData(password);
            sha256.AppendData(salt);
            sha256.AppendData(userEntry);
            sha256.GetHashAndReset(k);
        }

        int round = 0;
        while (true)
        {
            // Step b: K1 is the sequence password || K || userEntry repeated 64 times.
            int unit = password.Length + kLength + userEntry.Length;
            password.CopyTo(input);
            k[..kLength].CopyTo(input.AsSpan(password.Length));
            userEntry.CopyTo(input.AsSpan(password.Length + kLength));
            for (int copy = 1; copy < HashRepeats; copy++)
            {
                input.AsSpan(0, unit).CopyTo(input.AsSpan(copy * unit));
            }

            // Step c: E is K1 encrypted with AES-128-CBC without padding, the key being K[0..16] and the initialization vector K[16..32].
            int total = unit * HashRepeats;
            iv.Clear();
            k.Slice(16, AesBlock).CopyTo(iv);
            aes.SetKey(k[..16]);
            if (!aes.TryEncryptCbc(input.AsSpan(0, total), iv, encrypted, out int written, PaddingMode.None) || written != total)
            {
                throw new InvalidOperationException("The AES encryption produced an unexpected length.");
            }

            // Step d: the first 16 bytes of E as a big-endian number modulo 3 select the digest; 256 is 1 modulo 3, so the sum of the bytes does.
            int remainder = 0;
            for (int index = 0; index < 16; index++)
            {
                remainder += encrypted[index];
            }

            remainder %= 3;
            ReadOnlySpan<byte> e = encrypted.AsSpan(0, total);
            if (remainder == 0)
            {
                SHA256.HashData(e, k);
                kLength = 32;
            }
            else if (remainder == 1)
            {
                SHA384.HashData(e, k);
                kLength = 48;
            }
            else
            {
                SHA512.HashData(e, k);
                kLength = 64;
            }

            // Step e: after round 63 (round number 64 here) stop once the last byte of E is not above the round number minus 32.
            round++;
            if (round >= 64 && encrypted[total - 1] <= round - 32)
            {
                break;
            }
        }

        byte[] result = k[..HashLength].ToArray();
        CryptographicOperations.ZeroMemory(input);
        CryptographicOperations.ZeroMemory(encrypted);
        CryptographicOperations.ZeroMemory(k);
        return result;
    }

    private static void RequirePassword(ReadOnlySpan<byte> password, string name)
    {
        if (password.Length > SaslPrep.MaxPasswordBytes)
        {
            throw new ArgumentException("A revision 6 password has at most 127 bytes.", name);
        }
    }

    private static void RequireFileKey(ReadOnlySpan<byte> fileKey)
    {
        RequireLength(fileKey, FileKeyLength, nameof(fileKey));
    }

    private static void RequireLength(ReadOnlySpan<byte> value, int length, string name)
    {
        if (value.Length != length)
        {
            throw new ArgumentException("The value has " + length.ToString(System.Globalization.CultureInfo.InvariantCulture) + " bytes.", name);
        }
    }

    /// <summary>The values that the revision 6 algorithms produce for one document.</summary>
    /// <remarks>The file key is secret: <see cref="ToString"/> does not show it (FR-PDF-377).</remarks>
    internal sealed class Entries
    {
        /// <summary>Initializes the values.</summary>
        /// <param name="fileKey">The 32-byte file encryption key.</param>
        /// <param name="userEntry">The 48-byte <c>/U</c> entry.</param>
        /// <param name="userKeyEntry">The 32-byte <c>/UE</c> entry.</param>
        /// <param name="ownerEntry">The 48-byte <c>/O</c> entry.</param>
        /// <param name="ownerKeyEntry">The 32-byte <c>/OE</c> entry.</param>
        /// <param name="perms">The 16-byte <c>/Perms</c> entry.</param>
        public Entries(byte[] fileKey, byte[] userEntry, byte[] userKeyEntry, byte[] ownerEntry, byte[] ownerKeyEntry, byte[] perms)
        {
            FileKey = fileKey;
            UserEntry = userEntry;
            UserKeyEntry = userKeyEntry;
            OwnerEntry = ownerEntry;
            OwnerKeyEntry = ownerKeyEntry;
            Perms = perms;
        }

        /// <summary>Gets the file encryption key.</summary>
        public byte[] FileKey { get; }

        /// <summary>Gets the <c>/U</c> entry.</summary>
        public byte[] UserEntry { get; }

        /// <summary>Gets the <c>/UE</c> entry.</summary>
        public byte[] UserKeyEntry { get; }

        /// <summary>Gets the <c>/O</c> entry.</summary>
        public byte[] OwnerEntry { get; }

        /// <summary>Gets the <c>/OE</c> entry.</summary>
        public byte[] OwnerKeyEntry { get; }

        /// <summary>Gets the <c>/Perms</c> entry.</summary>
        public byte[] Perms { get; }

        /// <inheritdoc />
        public override string ToString()
        {
            return "StandardSecurityR6.Entries";
        }
    }
}
