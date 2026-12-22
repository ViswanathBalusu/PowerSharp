// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Security.Cryptography;
using PowerSharp.Export.Pdf.Diagnostics;
using PowerSharp.Export.Pdf.Writer;
using PowerSharp.Primitives.Diagnostics;

namespace PowerSharp.Export.Pdf.Security;

/// <summary>
/// The key and verifier algorithms of the standard security handler for revisions 2 to 4 (ISO 32000-2 section 7.6.4.3, Algorithms 1 to 5
/// of the revision 2 to 4 handler; spec 27 FR-PDF-360, FR-PDF-363, FR-PDF-365): the password padding string, the <c>/O</c> and <c>/U</c>
/// entries, the file encryption key and the per-object keys. Revision 2 is RC4 with a 40-bit key (<c>/V 1 /R 2</c>), revision 3 is RC4
/// with a key of 40 to 128 bits (<c>/V 2 /R 3</c>, the writer uses 128), and revision 4 is the crypt-filter handler (<c>/V 4 /R 4</c>)
/// whose file-key derivation differs only by the <c>EncryptMetadata</c> suffix.
/// </summary>
/// <remarks>
/// <para>
/// The class is a set of pure functions over bytes. It does not choose a version, compute <c>/P</c> (that is the permission policy),
/// write the encryption dictionary or encrypt any object; the writer hook builds on it. The AES crypt filter of revision 4 adds only the
/// <c>sAlT</c> suffix of <see cref="DeriveObjectKey"/> and the cipher.
/// </para>
/// <para>
/// Passwords are byte strings here. <see cref="EncodePassword"/> turns text into PDFDocEncoding bytes truncated to 32 bytes
/// (FR-PDF-365) and rejects characters outside the encoding with <c>PS2731</c>; the diagnostic and the exception never contain the password.
/// The methods that take password bytes read them and keep no copy; <see cref="Compute"/> clears the buffers it makes.
/// </para>
/// <para>
/// Every digest and cipher call allocates at most the result arrays, so the cost of a document is the cost of its objects, not of the setup.
/// </para>
/// </remarks>
internal static class StandardSecurityR2R4
{
    /// <summary>The length of a padded password, of <c>/O</c> and of <c>/U</c>, in bytes.</summary>
    public const int EntryLength = 32;

    /// <summary>The longest password, in bytes, after PDFDocEncoding; longer passwords are truncated (FR-PDF-365).</summary>
    public const int MaxPasswordLength = 32;

    /// <summary>The key length in bytes that the <c>AESV2</c> crypt filter states in its <c>/Length</c> entry (FR-PDF-360).</summary>
    public const int Aes128CryptFilterLength = 16;

    /// <summary>The number of MD5 rounds that Algorithm 2 and Algorithm 3 add for revision 3 and later.</summary>
    private const int Md5Rounds = 50;

    /// <summary>The number of extra RC4 passes that Algorithm 3 and Algorithm 5 add for revision 3 and later.</summary>
    private const int Rc4Rounds = 19;

    /// <summary>Gets the name of the crypt filter that revision 4 defines and that <c>/StmF</c> and <c>/StrF</c> select: <c>StdCF</c> (FR-PDF-360).</summary>
    public static ReadOnlySpan<byte> StandardCryptFilterName => "StdCF"u8;

    /// <summary>Gets the 32-byte padding string of Algorithm 2 (ISO 32000-2 section 7.6.4.3.2, step a).</summary>
    public static ReadOnlySpan<byte> PasswordPadding =>
    [
        0x28, 0xBF, 0x4E, 0x5E, 0x4E, 0x75, 0x8A, 0x41, 0x64, 0x00, 0x4E, 0x56, 0xFF, 0xFA, 0x01, 0x08,
        0x2E, 0x2E, 0x00, 0xB6, 0xD0, 0x68, 0x3E, 0x80, 0x2F, 0x0C, 0xA9, 0xFE, 0x64, 0x53, 0x69, 0x7A,
    ];

    /// <summary>
    /// Encodes a password as PDFDocEncoding bytes, truncated to <see cref="MaxPasswordLength"/> bytes (FR-PDF-365).
    /// </summary>
    /// <param name="password">The password; <see langword="null"/> is the empty password.</param>
    /// <param name="reporter">The reporter that receives <c>PS2731</c> before the exception is thrown, or <see langword="null"/> when the caller has none.</param>
    /// <returns>The bytes, 0 to 32 of them.</returns>
    /// <exception cref="PowerSharpException">A character of the password (also one beyond the 32nd, which truncation would drop) is outside PDFDocEncoding, code <c>PS2731</c>. The password is not part of the message.</exception>
    public static byte[] EncodePassword(string? password, DiagnosticsReporter? reporter = null)
    {
        if (string.IsNullOrEmpty(password))
        {
            return [];
        }

        byte[] encoded = new byte[password.Length];
        if (PdfDocEncoding.TryEncode(password, encoded) < 0)
        {
            CryptographicOperations.ZeroMemory(encoded);
            DiagnosticDescriptor descriptor = DiagnosticDescriptors.PasswordContainsCharactersAlgorithmCannotEncode;
            (reporter ?? new DiagnosticsReporter(DiagnosticsSinks.Null)).ReportAndThrow(
                descriptor,
                new PowerSharpException(descriptor.Code, descriptor.MessageTemplate.Format(ReadOnlySpan<KeyValuePair<string, string>>.Empty)));
        }

        if (encoded.Length <= MaxPasswordLength)
        {
            return encoded;
        }

        byte[] truncated = encoded.AsSpan(0, MaxPasswordLength).ToArray();
        CryptographicOperations.ZeroMemory(encoded);
        return truncated;
    }

    /// <summary>
    /// Pads or truncates a password to 32 bytes (Algorithm 2, step a): the password's first 32 bytes, then as many bytes of the padding
    /// string, from its start, as are needed.
    /// </summary>
    /// <param name="password">The password bytes.</param>
    /// <param name="destination">Receives <see cref="EntryLength"/> bytes.</param>
    /// <exception cref="ArgumentException"><paramref name="destination"/> is shorter than 32 bytes.</exception>
    public static void PadPassword(ReadOnlySpan<byte> password, Span<byte> destination)
    {
        if (destination.Length < EntryLength)
        {
            throw new ArgumentException("A padded password has 32 bytes.", nameof(destination));
        }

        int count = Math.Min(password.Length, EntryLength);
        password[..count].CopyTo(destination);
        PasswordPadding[..(EntryLength - count)].CopyTo(destination[count..]);
    }

    /// <summary>Gets the key length in bytes that the writer uses for a revision (FR-PDF-360): 5 for revision 2, 16 for revisions 3 and 4.</summary>
    /// <param name="revision">The revision, 2 to 4.</param>
    /// <returns>The key length in bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="revision"/> is not 2, 3 or 4.</exception>
    public static int KeyLengthOf(int revision)
    {
        RequireRevision(revision);
        return revision == 2 ? 5 : 16;
    }

    /// <summary>
    /// Computes the <c>/O</c> entry (Algorithm 3): the user password, RC4-encrypted under a key derived from the owner password.
    /// </summary>
    /// <param name="md5">The digest to use; it is left empty.</param>
    /// <param name="revision">The revision, 2 to 4.</param>
    /// <param name="keyLength">The key length in bytes: 5 for revision 2, 5 to 16 for revision 3, 16 for revision 4.</param>
    /// <param name="ownerPassword">The owner password bytes; an empty password stands for the user password, as the algorithm says.</param>
    /// <param name="userPassword">The user password bytes.</param>
    /// <returns>The 32-byte entry.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="revision"/> or <paramref name="keyLength"/> is not valid for the revision.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="md5"/> is <see langword="null"/>.</exception>
    public static byte[] ComputeOwnerEntry(SecurityMd5 md5, int revision, int keyLength, ReadOnlySpan<byte> ownerPassword, ReadOnlySpan<byte> userPassword)
    {
        ArgumentNullException.ThrowIfNull(md5);
        RequireKeyLength(revision, keyLength);

        Span<byte> padded = stackalloc byte[EntryLength];
        Span<byte> digest = stackalloc byte[SecurityMd5.HashSize];
        PadPassword(ownerPassword.IsEmpty ? userPassword : ownerPassword, padded);
        md5.Append(padded);
        md5.GetHashAndReset(digest);
        if (revision >= 3)
        {
            // Step c: the whole 16-byte digest is hashed again, 50 times (unlike Algorithm 2, which keeps only the key bytes).
            for (int round = 0; round < Md5Rounds; round++)
            {
                md5.Append(digest);
                md5.GetHashAndReset(digest);
            }
        }

        Span<byte> key = stackalloc byte[SecurityMd5.HashSize];
        byte[] entry = new byte[EntryLength];
        Span<byte> roundKey = stackalloc byte[SecurityMd5.HashSize];
        try
        {
            digest[..keyLength].CopyTo(key);
            PadPassword(userPassword, padded);
            Rc4 rc4 = new(key[..keyLength]);
            rc4.Process(padded, entry);
            if (revision >= 3)
            {
                for (int round = 1; round <= Rc4Rounds; round++)
                {
                    XorWith(key[..keyLength], (byte)round, roundKey[..keyLength]);
                    rc4.Initialize(roundKey[..keyLength]);
                    rc4.Process(entry, entry);
                }
            }

            return entry;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(roundKey);
            CryptographicOperations.ZeroMemory(padded);
            CryptographicOperations.ZeroMemory(digest);
            CryptographicOperations.ZeroMemory(key);
        }
    }

    /// <summary>
    /// Computes the file encryption key (Algorithm 2) from the user password, the <c>/O</c> entry, the permission bits and the first
    /// element of the file identifier.
    /// </summary>
    /// <param name="md5">The digest to use; it is left empty.</param>
    /// <param name="revision">The revision, 2 to 4.</param>
    /// <param name="keyLength">The key length in bytes: 5 for revision 2, 5 to 16 for revision 3, 16 for revision 4.</param>
    /// <param name="userPassword">The user password bytes.</param>
    /// <param name="ownerEntry">The 32-byte <c>/O</c> entry.</param>
    /// <param name="permissions">The signed 32-bit <c>/P</c> value; its four bytes enter the digest least significant first.</param>
    /// <param name="firstFileId">The first element of the trailer's <c>/ID</c> array.</param>
    /// <param name="encryptMetadata">For revision 4, <see langword="false"/> adds the four bytes 0xFF to the digest; revisions 2 and 3 ignore it, because they always encrypt metadata (FR-PDF-372).</param>
    /// <returns>The key, <paramref name="keyLength"/> bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="revision"/> or <paramref name="keyLength"/> is not valid for the revision.</exception>
    /// <exception cref="ArgumentException"><paramref name="ownerEntry"/> is not 32 bytes long.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="md5"/> is <see langword="null"/>.</exception>
    public static byte[] ComputeFileKey(
        SecurityMd5 md5,
        int revision,
        int keyLength,
        ReadOnlySpan<byte> userPassword,
        ReadOnlySpan<byte> ownerEntry,
        int permissions,
        ReadOnlySpan<byte> firstFileId,
        bool encryptMetadata = true)
    {
        ArgumentNullException.ThrowIfNull(md5);
        RequireKeyLength(revision, keyLength);
        if (ownerEntry.Length != EntryLength)
        {
            throw new ArgumentException("The /O entry has 32 bytes.", nameof(ownerEntry));
        }

        Span<byte> padded = stackalloc byte[EntryLength];
        Span<byte> permissionBytes = stackalloc byte[4];
        Span<byte> digest = stackalloc byte[SecurityMd5.HashSize];
        PadPassword(userPassword, padded);
        BinaryPrimitives.WriteInt32LittleEndian(permissionBytes, permissions);
        md5.Append(padded);
        md5.Append(ownerEntry);
        md5.Append(permissionBytes);
        md5.Append(firstFileId);
        if (revision >= 4 && !encryptMetadata)
        {
            permissionBytes.Fill(0xFF);
            md5.Append(permissionBytes);
        }

        md5.GetHashAndReset(digest);
        if (revision >= 3)
        {
            for (int round = 0; round < Md5Rounds; round++)
            {
                md5.Append(digest[..keyLength]);
                md5.GetHashAndReset(digest);
            }
        }

        byte[] key = digest[..keyLength].ToArray();
        CryptographicOperations.ZeroMemory(padded);
        CryptographicOperations.ZeroMemory(digest);
        return key;
    }

    /// <summary>
    /// Computes the <c>/U</c> entry (Algorithm 4 for revision 2, Algorithm 5 for revisions 3 and 4) from the file encryption key.
    /// </summary>
    /// <param name="md5">The digest to use; it is left empty.</param>
    /// <param name="revision">The revision, 2 to 4.</param>
    /// <param name="fileKey">The file encryption key from <see cref="ComputeFileKey"/>.</param>
    /// <param name="firstFileId">The first element of the trailer's <c>/ID</c> array (used by revisions 3 and 4).</param>
    /// <returns>
    /// The 32-byte entry. For revisions 3 and 4 the last 16 bytes are the arbitrary padding of Algorithm 5 step f; they are zero so that
    /// the entry is a function of its inputs, and readers compare only the first 16 bytes.
    /// </returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="revision"/> is not 2, 3 or 4.</exception>
    /// <exception cref="ArgumentException"><paramref name="fileKey"/> is empty or longer than 16 bytes.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="md5"/> is <see langword="null"/>.</exception>
    public static byte[] ComputeUserEntry(SecurityMd5 md5, int revision, ReadOnlySpan<byte> fileKey, ReadOnlySpan<byte> firstFileId)
    {
        ArgumentNullException.ThrowIfNull(md5);
        RequireRevision(revision);
        if (fileKey.Length is < 1 or > SecurityMd5.HashSize)
        {
            throw new ArgumentException("A file key has 1 to 16 bytes.", nameof(fileKey));
        }

        byte[] entry = new byte[EntryLength];
        Rc4 rc4 = new(fileKey);
        if (revision == 2)
        {
            rc4.Process(PasswordPadding, entry);
            return entry;
        }

        Span<byte> digest = stackalloc byte[SecurityMd5.HashSize];
        md5.Append(PasswordPadding);
        md5.Append(firstFileId);
        md5.GetHashAndReset(digest);
        Span<byte> first = entry.AsSpan(0, SecurityMd5.HashSize);
        rc4.Process(digest, first);
        Span<byte> roundKey = stackalloc byte[SecurityMd5.HashSize];
        try
        {
            for (int round = 1; round <= Rc4Rounds; round++)
            {
                XorWith(fileKey, (byte)round, roundKey[..fileKey.Length]);
                rc4.Initialize(roundKey[..fileKey.Length]);
                rc4.Process(first, first);
            }

            return entry;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(roundKey);
        }
    }

    /// <summary>
    /// Derives the key of one object's strings and streams (Algorithm 1, FR-PDF-370): the MD5 of the file key, the object number as 3 bytes
    /// and the generation number as 2 bytes (both least significant first) and, for AES, the four bytes <c>sAlT</c>, truncated to the file
    /// key length plus 5 bytes but at most 16.
    /// </summary>
    /// <param name="md5">The digest to use; it is left empty.</param>
    /// <param name="fileKey">The file encryption key.</param>
    /// <param name="objectNumber">The object number; only the low 24 bits take part, and PDF object numbers fit in them.</param>
    /// <param name="generation">The generation number, 0 to 65,535.</param>
    /// <param name="aes"><see langword="true"/> to append <c>sAlT</c> (the AESV2 crypt filter of revision 4).</param>
    /// <returns>The key, <c>min(fileKey.Length + 5, 16)</c> bytes.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="objectNumber"/> is negative or <paramref name="generation"/> is outside 0 to 65,535.</exception>
    /// <exception cref="ArgumentNullException"><paramref name="md5"/> is <see langword="null"/>.</exception>
    public static byte[] DeriveObjectKey(SecurityMd5 md5, ReadOnlySpan<byte> fileKey, int objectNumber, int generation, bool aes = false)
    {
        ArgumentNullException.ThrowIfNull(md5);
        ArgumentOutOfRangeException.ThrowIfNegative(objectNumber);
        ArgumentOutOfRangeException.ThrowIfNegative(generation);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(generation, ushort.MaxValue);

        Span<byte> suffix = stackalloc byte[5];
        suffix[0] = (byte)objectNumber;
        suffix[1] = (byte)(objectNumber >> 8);
        suffix[2] = (byte)(objectNumber >> 16);
        suffix[3] = (byte)generation;
        suffix[4] = (byte)(generation >> 8);
        Span<byte> digest = stackalloc byte[SecurityMd5.HashSize];
        md5.Append(fileKey);
        md5.Append(suffix);
        if (aes)
        {
            md5.Append("sAlT"u8);
        }

        md5.GetHashAndReset(digest);
        return digest[..Math.Min(fileKey.Length + 5, SecurityMd5.HashSize)].ToArray();
    }

    /// <summary>
    /// Computes the file key, <c>/O</c> and <c>/U</c> of a document from its passwords: the sequence Algorithm 3, Algorithm 2, Algorithm 4
    /// or 5 that the writer runs once the file identifier and the permissions are known.
    /// </summary>
    /// <param name="revision">The revision, 2 to 4.</param>
    /// <param name="keyLength">The key length in bytes; <see cref="KeyLengthOf"/> gives the writer's choice.</param>
    /// <param name="userPassword">The user password, as encoded by <see cref="EncodePassword"/>.</param>
    /// <param name="ownerPassword">The owner password, as encoded by <see cref="EncodePassword"/>; an empty one stands for the user password.</param>
    /// <param name="permissions">The signed 32-bit <c>/P</c> value.</param>
    /// <param name="firstFileId">The first element of the trailer's <c>/ID</c> array.</param>
    /// <param name="encryptMetadata">See <see cref="ComputeFileKey"/>.</param>
    /// <returns>The three values.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="revision"/> or <paramref name="keyLength"/> is not valid for the revision.</exception>
    public static Entries Compute(
        int revision,
        int keyLength,
        ReadOnlySpan<byte> userPassword,
        ReadOnlySpan<byte> ownerPassword,
        int permissions,
        ReadOnlySpan<byte> firstFileId,
        bool encryptMetadata = true)
    {
        using SecurityMd5 md5 = new();
        byte[] owner = ComputeOwnerEntry(md5, revision, keyLength, ownerPassword, userPassword);
        byte[] key = ComputeFileKey(md5, revision, keyLength, userPassword, owner, permissions, firstFileId, encryptMetadata);
        byte[] user = ComputeUserEntry(md5, revision, key, firstFileId);
        return new Entries(key, owner, user);
    }

    /// <summary>
    /// Writes the encryption dictionary of the standard security handler for revisions 2 to 4 (spec 27 FR-PDF-360, SR-PDF-009):
    /// <c>/Filter /Standard</c>, <c>/V</c>, <c>/R</c>, <c>/Length</c> (bits), for revision 4 the crypt filter
    /// <c>/CF &lt;&lt; /StdCF &lt;&lt; /CFM /AESV2 /Length 16 &gt;&gt; &gt;&gt;</c> with <c>/StmF /StdCF</c> and <c>/StrF /StdCF</c>, then <c>/O</c>, <c>/U</c>,
    /// <c>/P</c> and, for revision 4 with <paramref name="encryptMetadata"/> <see langword="false"/> only, <c>/EncryptMetadata false</c>.
    /// </summary>
    /// <remarks>
    /// The value is one dictionary and nothing else: the caller opens the indirect object around it and keeps its strings out of the
    /// encryption (FR-PDF-371). Revision 4 here is the AES filter; the RC4 crypt filter (<c>/V2</c>) is not written, because the
    /// writer offers RC4 only through revisions 2 and 3 (FR-PDF-360). Revisions 2 and 3 never write <c>/EncryptMetadata</c>, because they
    /// always encrypt the metadata (FR-PDF-372).
    /// </remarks>
    /// <param name="values">The writer; it must be positioned where a value is due.</param>
    /// <param name="revision">The revision, 2 to 4.</param>
    /// <param name="keyLength">The key length in bytes (see <see cref="KeyLengthOf"/>); the dictionary shows it in bits.</param>
    /// <param name="ownerEntry">The 32-byte <c>/O</c> entry.</param>
    /// <param name="userEntry">The 32-byte <c>/U</c> entry.</param>
    /// <param name="permissions">The signed 32-bit <c>/P</c> value.</param>
    /// <param name="encryptMetadata">Whether the XMP metadata stream is encrypted; <see langword="false"/> is written for revision 4 only.</param>
    /// <exception cref="ArgumentNullException"><paramref name="values"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="revision"/> or <paramref name="keyLength"/> is not valid for the revision.</exception>
    /// <exception cref="ArgumentException"><paramref name="ownerEntry"/> or <paramref name="userEntry"/> is not 32 bytes long.</exception>
    public static void WriteEncryptionDictionary(
        PdfValueWriter values,
        int revision,
        int keyLength,
        ReadOnlySpan<byte> ownerEntry,
        ReadOnlySpan<byte> userEntry,
        int permissions,
        bool encryptMetadata = true)
    {
        ArgumentNullException.ThrowIfNull(values);
        RequireKeyLength(revision, keyLength);
        if (ownerEntry.Length != EntryLength)
        {
            throw new ArgumentException("The /O entry has 32 bytes.", nameof(ownerEntry));
        }

        if (userEntry.Length != EntryLength)
        {
            throw new ArgumentException("The /U entry has 32 bytes.", nameof(userEntry));
        }

        values.BeginDictionary();
        values.WriteName("Filter"u8);
        values.WriteName("Standard"u8);
        values.WriteName("V"u8);
        values.WriteInteger(revision == 2 ? 1 : revision == 3 ? 2 : 4);
        values.WriteName("R"u8);
        values.WriteInteger(revision);
        values.WriteName("Length"u8);
        values.WriteInteger(keyLength * 8);
        if (revision == 4)
        {
            values.WriteName("CF"u8);
            values.BeginDictionary();
            values.WriteName(StandardCryptFilterName);
            values.BeginDictionary();
            values.WriteName("CFM"u8);
            values.WriteName("AESV2"u8);
            values.WriteName("Length"u8);
            values.WriteInteger(Aes128CryptFilterLength);
            values.EndDictionary();
            values.EndDictionary();
            values.WriteName("StmF"u8);
            values.WriteName(StandardCryptFilterName);
            values.WriteName("StrF"u8);
            values.WriteName(StandardCryptFilterName);
        }

        values.WriteName("O"u8);
        values.WriteHexString(ownerEntry);
        values.WriteName("U"u8);
        values.WriteHexString(userEntry);
        values.WriteName("P"u8);
        values.WriteInteger(permissions);
        if (revision == 4 && !encryptMetadata)
        {
            values.WriteName("EncryptMetadata"u8);
            values.WriteBoolean(false);
        }

        values.EndDictionary();
    }

    private static void XorWith(ReadOnlySpan<byte> key, byte value, Span<byte> destination)
    {
        for (int index = 0; index < key.Length; index++)
        {
            destination[index] = (byte)(key[index] ^ value);
        }
    }

    private static void RequireRevision(int revision)
    {
        if (revision is < 2 or > 4)
        {
            throw new ArgumentOutOfRangeException(nameof(revision), revision, "The revision must be 2, 3 or 4.");
        }
    }

    private static void RequireKeyLength(int revision, int keyLength)
    {
        RequireRevision(revision);
        bool valid = revision switch
        {
            2 => keyLength == 5,
            3 => keyLength is >= 5 and <= 16,
            _ => keyLength == 16,
        };
        if (!valid)
        {
            throw new ArgumentOutOfRangeException(nameof(keyLength), keyLength, "The key length does not fit the revision (revision 2: 5 bytes; revision 3: 5 to 16; revision 4: 16).");
        }
    }

    /// <summary>The values that the legacy algorithms produce for one document.</summary>
    /// <remarks>The file key is secret: <see cref="ToString"/> does not show it (FR-PDF-377).</remarks>
    internal sealed class Entries
    {
        /// <summary>Initializes the values.</summary>
        /// <param name="fileKey">The file encryption key.</param>
        /// <param name="ownerEntry">The 32-byte <c>/O</c> entry.</param>
        /// <param name="userEntry">The 32-byte <c>/U</c> entry.</param>
        public Entries(byte[] fileKey, byte[] ownerEntry, byte[] userEntry)
        {
            FileKey = fileKey;
            OwnerEntry = ownerEntry;
            UserEntry = userEntry;
        }

        /// <summary>Gets the file encryption key.</summary>
        public byte[] FileKey { get; }

        /// <summary>Gets the <c>/O</c> entry.</summary>
        public byte[] OwnerEntry { get; }

        /// <summary>Gets the <c>/U</c> entry.</summary>
        public byte[] UserEntry { get; }

        /// <inheritdoc />
        public override string ToString()
        {
            return "StandardSecurityR2R4.Entries";
        }
    }
}
