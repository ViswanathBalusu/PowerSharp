// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using System.Globalization;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Manifest;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security;
using PowerSharp.Security.Kdf;

namespace PowerSharp.Formats.Odf.Crypto;

/// <summary>The cipher that a <c>manifest:algorithm</c> names for one encrypted entry (FR-ODP-341, FR-ODP-347).</summary>
internal enum OdfEntryCipher
{
    /// <summary>The name is missing or is none of the ones below.</summary>
    Unknown = 0,

    /// <summary><c>Blowfish CFB</c>: the legacy cipher of ODF 1.0 and 1.1, read only (FR-ODP-345).</summary>
    BlowfishCfb,

    /// <summary><c>http://www.w3.org/2001/04/xmlenc#aes256-cbc</c>: AES-256 in cipher-block-chaining mode, the cipher of ODF 1.2 and 1.3.</summary>
    Aes256Cbc,

    /// <summary>
    /// <c>http://www.w3.org/2009/xmlenc11#aes256-gcm</c>: AES-256 in Galois/counter mode, the authenticated cipher that LibreOffice writes with
    /// Argon2id (FR-ODP-347; <see cref="OdfGcmCipher"/>).
    /// </summary>
    Aes256Gcm,
}

/// <summary>The hash of the start key: the hash of the password that the key derivation starts from (FR-ODP-342).</summary>
internal enum OdfStartKeyHash
{
    /// <summary>The name is none of the ones below.</summary>
    Unknown = 0,

    /// <summary>SHA-1: <c>SHA1</c> or a name that ends in <c>#sha1</c>. It is implied when the manifest has no start key generation.</summary>
    Sha1,

    /// <summary>SHA-256: a name that ends in <c>#sha256</c> (<c>xmlenc</c> or <c>xmldsig</c>, producers use both).</summary>
    Sha256,

    /// <summary>SHA-512: a name that ends in <c>#sha512</c>. It is recognized and not supported for reading.</summary>
    Sha512,
}

/// <summary>The function that derives the key of an entry from the start key (FR-ODP-341, FR-ODP-347).</summary>
internal enum OdfKeyDerivation
{
    /// <summary>The name is missing or is none of the ones below.</summary>
    Unknown = 0,

    /// <summary><c>PBKDF2</c> or <c>urn:oasis:names:tc:opendocument:xmlns:manifest:1.0#pbkdf2</c>: PBKDF2 with HMAC-SHA1 (RFC 8018).</summary>
    Pbkdf2HmacSha1,

    /// <summary>
    /// Argon2id (RFC 9106), the derivation that producers pair with AES-GCM: LibreOffice's
    /// <c>urn:org:documentfoundation:names:experimental:office:manifest:argon2id</c>, the
    /// <c>urn:oasis:names:tc:opendocument:xmlns:manifest:1.5#argon2id</c> of the next ODF edition, or the bare name.
    /// </summary>
    Argon2id,

    /// <summary><c>PGP</c>: no derivation. The key of the entry is the session key of the package, which <c>manifest:encrypted-key</c> holds for each OpenPGP recipient (FR-ODP-349; <see cref="OdfPgpKeyInfo"/>).</summary>
    OpenPgp,
}

/// <summary>The checksum that lets a reader tell a wrong password from a damaged entry (FR-ODP-343).</summary>
internal enum OdfChecksumKind
{
    /// <summary>The entry has no checksum type: nothing checks the password (always the case with AES-GCM, whose tag does).</summary>
    None = 0,

    /// <summary>The checksum type is none of the ones below.</summary>
    Unknown,

    /// <summary>SHA-1 over the first 1,024 bytes of the decrypted, still compressed data: <c>SHA1/1K</c> or <c>...manifest:1.0#sha1-1k</c>.</summary>
    Sha1First1K,

    /// <summary>SHA-256 over the first 1,024 bytes of the decrypted, still compressed data: <c>...manifest:1.0#sha256-1k</c>.</summary>
    Sha256First1K,
}

/// <summary>
/// What a <c>manifest:encryption-data</c> element says about how one package entry is encrypted (OASIS ODF 1.4 Part 2, packages; FR-ODP-340,
/// FR-ODP-341, FR-ODP-347): the values of the manifest as the manifest reader found them, and the typed views and checks that a decryptor needs.
/// </summary>
/// <remarks>
/// <para>
/// The members that come from the constructor are the manifest's own values, unchecked beyond their syntax: a number that is not a decimal
/// number, and a Base64 value that is invalid or longer than 1,024 bytes, were ignored by the manifest reader with PS2308 and are
/// <see langword="null"/> or empty here. The typed views (<see cref="Cipher"/>, <see cref="StartKeyHash"/>, <see cref="KeyDerivation"/>,
/// <see cref="ChecksumKind"/>) recognize the names that producers write; <see cref="Check"/> says whether a reader of this library can use
/// the data and, when it cannot, why: an algorithm it does not implement is PS2336 (<see cref="UnsupportedFormatException"/>), data that
/// contradicts the algorithm is PS3208 (<see cref="CorruptDocumentException"/>).
/// </para>
/// <para>
/// The record holds no password and no key. Its salt, IV and checksum are public values of the document.
/// </para>
/// </remarks>
/// <param name="ChecksumType">The value of <c>manifest:checksum-type</c> (a URN such as <c>urn:oasis:names:tc:opendocument:xmlns:manifest:1.0#sha256-1k</c>, or the legacy <c>SHA1/1K</c>), or <see langword="null"/>.</param>
/// <param name="Checksum">The decoded <c>manifest:checksum</c>; empty when absent or not valid Base64.</param>
/// <param name="AlgorithmName">The value of <c>manifest:algorithm-name</c> of the <c>manifest:algorithm</c> child, or <see langword="null"/>.</param>
/// <param name="InitialisationVector">The decoded <c>manifest:initialisation-vector</c>; empty when absent or not valid Base64.</param>
/// <param name="StartKeyGenerationName">The value of <c>manifest:start-key-generation-name</c>, or <see langword="null"/> (the format then implies SHA-1).</param>
/// <param name="StartKeySize">The <c>manifest:key-size</c> of the <c>manifest:start-key-generation</c> child in bytes, or <see langword="null"/> (the format then implies 20).</param>
/// <param name="KeyDerivationName">The value of <c>manifest:key-derivation-name</c>, or <see langword="null"/>.</param>
/// <param name="KeySize">The <c>manifest:key-size</c> of the <c>manifest:key-derivation</c> child in bytes, or <see langword="null"/> (the format then implies 16).</param>
/// <param name="IterationCount">The <c>manifest:iteration-count</c> of the key derivation, or <see langword="null"/>.</param>
/// <param name="Salt">The decoded <c>manifest:salt</c>; empty when absent or not valid Base64.</param>
/// <param name="HasKeyInfo">Whether the element has a <c>manifest:keyinfo</c> child (OpenPGP key transport, FR-ODP-349).</param>
/// <param name="Argon2Iterations">The number of passes of Argon2id (<c>argon2-iterations</c> of the key derivation), or <see langword="null"/> when the derivation gives none.</param>
/// <param name="Argon2MemoryKiB">The memory of Argon2id in kibibytes (<c>argon2-memory</c>), or <see langword="null"/>.</param>
/// <param name="Argon2Lanes">The degree of parallelism of Argon2id (<c>argon2-lanes</c>), or <see langword="null"/>.</param>
internal sealed record OdfEncryptionData(
    string? ChecksumType,
    ImmutableArray<byte> Checksum,
    string? AlgorithmName,
    ImmutableArray<byte> InitialisationVector,
    string? StartKeyGenerationName,
    int? StartKeySize,
    string? KeyDerivationName,
    int? KeySize,
    int? IterationCount,
    ImmutableArray<byte> Salt,
    bool HasKeyInfo,
    int? Argon2Iterations = null,
    int? Argon2MemoryKiB = null,
    int? Argon2Lanes = null)
{
    /// <summary>The <c>manifest:algorithm-name</c> of the legacy cipher.</summary>
    internal const string BlowfishCfbName = "Blowfish CFB";

    /// <summary>The URN that ODF 1.4 Part 2 section 4.16.1 defines as another name of <see cref="BlowfishCfbName"/>.</summary>
    internal const string BlowfishUrn = "urn:oasis:names:tc:opendocument:xmlns:manifest:1.0#blowfish";

    /// <summary>The <c>manifest:algorithm-name</c> of AES-256-CBC (XML Encryption 1.0).</summary>
    internal const string Aes256CbcName = "http://www.w3.org/2001/04/xmlenc#aes256-cbc";

    /// <summary>The <c>manifest:algorithm-name</c> of AES-256-GCM (XML Encryption 1.1).</summary>
    internal const string Aes256GcmName = "http://www.w3.org/2009/xmlenc11#aes256-gcm";

    /// <summary>The size of the IV of Blowfish in CFB mode: one block.</summary>
    internal const int BlowfishIvLength = 8;

    /// <summary>The size of the IV of AES in CBC mode: one block.</summary>
    internal const int AesCbcIvLength = 16;

    /// <summary>The size of the nonce of AES-GCM.</summary>
    internal const int AesGcmIvLength = 12;

    /// <summary>The size of the key that the derivation produces for Blowfish: 16 bytes.</summary>
    internal const int BlowfishKeyLength = 16;

    /// <summary>The size of the key that the derivation produces for AES-256: 32 bytes.</summary>
    internal const int Aes256KeyLength = 32;

    /// <summary>The number of leading bytes of the decrypted, compressed data that the <c>sha1-1k</c> and <c>sha256-1k</c> checksums cover.</summary>
    internal const int ChecksumCoverage = 1024;

    private const string Sha1ChecksumTypeLegacy = "SHA1/1K";
    private const string Sha1ChecksumTypeSuffix = "#sha1-1k";
    private const string Sha256ChecksumTypeSuffix = "#sha256-1k";
    private const string Pbkdf2Name = "PBKDF2";
    private const string Pbkdf2Urn = "urn:oasis:names:tc:opendocument:xmlns:manifest:1.0#pbkdf2";
    private const string Argon2idSuffix = "argon2id";
    private const int Sha1Length = 20;
    private const int Sha256Length = 32;

    /// <summary>Gets the cipher that <see cref="AlgorithmName"/> names.</summary>
    public OdfEntryCipher Cipher => Classify(AlgorithmName);

    /// <summary>Gets the hash of the start key: SHA-1 when the manifest has no start key generation (the format implies it).</summary>
    public OdfStartKeyHash StartKeyHash => string.IsNullOrWhiteSpace(StartKeyGenerationName) ? OdfStartKeyHash.Sha1 : ClassifyStartKey(StartKeyGenerationName);

    /// <summary>Gets the key derivation that <see cref="KeyDerivationName"/> names.</summary>
    public OdfKeyDerivation KeyDerivation => ClassifyDerivation(KeyDerivationName);

    /// <summary>Gets the checksum that <see cref="ChecksumType"/> names; <see cref="OdfChecksumKind.None"/> when the entry has no checksum type.</summary>
    public OdfChecksumKind ChecksumKind => ClassifyChecksum(ChecksumType);

    /// <summary>Gets the size in bytes of the IV that <see cref="Cipher"/> needs, or <see langword="null"/> for an unknown cipher.</summary>
    public int? ExpectedInitialisationVectorLength => Cipher switch
    {
        OdfEntryCipher.BlowfishCfb => BlowfishIvLength,
        OdfEntryCipher.Aes256Cbc => AesCbcIvLength,
        OdfEntryCipher.Aes256Gcm => AesGcmIvLength,
        _ => null,
    };

    /// <summary>
    /// Gets the size in bytes of the key that the derivation produces for <see cref="Cipher"/> (16 for Blowfish, 32 for AES-256), or
    /// <see langword="null"/> for an unknown cipher. <see cref="KeySize"/> is the manifest's statement of it and <see cref="Check"/> compares the two.
    /// </summary>
    public int? ExpectedKeyLength => Cipher switch
    {
        OdfEntryCipher.BlowfishCfb => BlowfishKeyLength,
        OdfEntryCipher.Aes256Cbc or OdfEntryCipher.Aes256Gcm => Aes256KeyLength,
        _ => null,
    };

    /// <summary>Gets the Argon2id parameters of the manifest, or <see langword="null"/> when one of the three is missing.</summary>
    public Argon2Parameters? Argon2Parameters => Argon2Iterations is { } passes && Argon2MemoryKiB is { } memory && Argon2Lanes is { } lanes
        ? new Argon2Parameters(passes, memory, lanes)
        : null;

    /// <summary>Gets the size in bytes of <see cref="Checksum"/> that <see cref="ChecksumKind"/> needs (20 or 32), or <see langword="null"/> when there is no checksum.</summary>
    public int? ExpectedChecksumLength => ChecksumKind switch
    {
        OdfChecksumKind.Sha1First1K => Sha1Length,
        OdfChecksumKind.Sha256First1K => Sha256Length,
        _ => null,
    };

    /// <summary>
    /// Gets a value indicating whether a reader of this library can decrypt the entry: <see cref="Check"/> finds nothing wrong.
    /// </summary>
    public bool IsSupportedForReading => Check(string.Empty) is null;

    /// <summary>Tells whether a name is the one of a cipher; the comparison ignores the letter case and surrounding white space.</summary>
    /// <param name="algorithmName">The value of <c>manifest:algorithm-name</c>, or <see langword="null"/>.</param>
    /// <returns>The cipher, or <see cref="OdfEntryCipher.Unknown"/>.</returns>
    public static OdfEntryCipher Classify(string? algorithmName)
    {
        string name = algorithmName?.Trim() ?? string.Empty;
        if (name.Equals(BlowfishCfbName, StringComparison.OrdinalIgnoreCase) || name.Equals(BlowfishUrn, StringComparison.OrdinalIgnoreCase))
        {
            return OdfEntryCipher.BlowfishCfb;
        }

        if (name.Equals(Aes256CbcName, StringComparison.OrdinalIgnoreCase))
        {
            return OdfEntryCipher.Aes256Cbc;
        }

        return name.Equals(Aes256GcmName, StringComparison.OrdinalIgnoreCase) ? OdfEntryCipher.Aes256Gcm : OdfEntryCipher.Unknown;
    }

    /// <summary>
    /// Checks the data for what a reader needs, in this order: OpenPGP key transport, the cipher, the key derivation, the start key hash and the
    /// checksum type (PS2336 when the library does not implement them, <see cref="EncryptionRejection.IsStructural"/> <see langword="false"/>),
    /// then the sizes of the IV and the salt, the iteration count of PBKDF2 or the parameters of Argon2id, the derived key and the checksum
    /// (PS3208 when they contradict the algorithm or exceed what is accepted: <see cref="OdfEncryptionOptions.MaxPbkdf2Iterations"/> iterations,
    /// <see cref="OdfGcmCipher.MaxArgon2MemoryKiB"/> of memory and <see cref="OdfGcmCipher.MaxArgon2Work"/> of work).
    /// </summary>
    /// <param name="partName">The <c>manifest:full-path</c> of the entry, reported as the part the rejection concerns.</param>
    /// <returns>The first problem found, or <see langword="null"/> when the entry can be decrypted. The message names no text of the document.</returns>
    public EncryptionRejection? Check(string partName)
    {
        if (HasKeyInfo)
        {
            return Unsupported("The entry has a key of its own (manifest:keyinfo in its encryption data), which is not supported.", partName);
        }

        OdfEntryCipher cipher = Cipher;
        if (cipher == OdfEntryCipher.Unknown)
        {
            return Unsupported("The entry is encrypted with an algorithm that is not supported.", partName);
        }

        if (cipher == OdfEntryCipher.Aes256Gcm && !OdfGcmCipher.IsSupported)
        {
            return Unsupported("The entry is encrypted with AES-256-GCM, which this platform does not implement.", partName);
        }

        OdfKeyDerivation derivation = KeyDerivation;
        if (derivation == OdfKeyDerivation.Unknown || (cipher == OdfEntryCipher.BlowfishCfb && derivation != OdfKeyDerivation.Pbkdf2HmacSha1))
        {
            return Unsupported("The entry uses a key derivation that is not supported.", partName);
        }

        OdfStartKeyHash start = StartKeyHash;
        if (derivation == OdfKeyDerivation.OpenPgp)
        {
            // The session key is used as it is, so there is no start key.
        }
        else if (start is OdfStartKeyHash.Unknown or OdfStartKeyHash.Sha512 || (cipher == OdfEntryCipher.BlowfishCfb && start != OdfStartKeyHash.Sha1))
        {
            return Unsupported("The entry uses a start key hash that is not supported.", partName);
        }

        OdfChecksumKind checksum = ChecksumKind;
        if (checksum == OdfChecksumKind.Unknown)
        {
            return Unsupported("The entry uses a checksum type that is not supported.", partName);
        }

        return CheckStructure(cipher, derivation, partName);
    }

    private static OdfStartKeyHash ClassifyStartKey(string name)
    {
        string trimmed = name.Trim();
        if (trimmed.Equals("SHA1", StringComparison.OrdinalIgnoreCase) || trimmed.EndsWith("#sha1", StringComparison.OrdinalIgnoreCase))
        {
            return OdfStartKeyHash.Sha1;
        }

        if (trimmed.EndsWith("#sha256", StringComparison.OrdinalIgnoreCase))
        {
            return OdfStartKeyHash.Sha256;
        }

        return trimmed.EndsWith("#sha512", StringComparison.OrdinalIgnoreCase) ? OdfStartKeyHash.Sha512 : OdfStartKeyHash.Unknown;
    }

    private static OdfKeyDerivation ClassifyDerivation(string? name)
    {
        string trimmed = name?.Trim() ?? string.Empty;
        if (trimmed.Equals(Pbkdf2Name, StringComparison.OrdinalIgnoreCase) || trimmed.Equals(Pbkdf2Urn, StringComparison.OrdinalIgnoreCase))
        {
            return OdfKeyDerivation.Pbkdf2HmacSha1;
        }

        if (trimmed.Equals(OdfPgpKeyInfo.DerivationName, StringComparison.Ordinal))
        {
            return OdfKeyDerivation.OpenPgp;
        }

        // Argon2id is named by a URN that ends in ":argon2id" (LibreOffice's experimental one) or "#argon2id" (the next ODF edition), or by the bare name.
        return trimmed.Equals(Argon2idSuffix, StringComparison.OrdinalIgnoreCase)
            || trimmed.EndsWith(":" + Argon2idSuffix, StringComparison.OrdinalIgnoreCase)
            || trimmed.EndsWith("#" + Argon2idSuffix, StringComparison.OrdinalIgnoreCase)
            ? OdfKeyDerivation.Argon2id
            : OdfKeyDerivation.Unknown;
    }

    private static OdfChecksumKind ClassifyChecksum(string? type)
    {
        string trimmed = type?.Trim() ?? string.Empty;
        if (trimmed.Length == 0)
        {
            return OdfChecksumKind.None;
        }

        if (trimmed.Equals(Sha1ChecksumTypeLegacy, StringComparison.OrdinalIgnoreCase) || trimmed.EndsWith(Sha1ChecksumTypeSuffix, StringComparison.OrdinalIgnoreCase))
        {
            return OdfChecksumKind.Sha1First1K;
        }

        return trimmed.EndsWith(Sha256ChecksumTypeSuffix, StringComparison.OrdinalIgnoreCase) ? OdfChecksumKind.Sha256First1K : OdfChecksumKind.Unknown;
    }

    private EncryptionRejection? CheckStructure(OdfEntryCipher cipher, OdfKeyDerivation derivation, string partName)
    {
        int ivLength = ExpectedInitialisationVectorLength!.Value;
        if (InitialisationVector.Length != ivLength)
        {
            return Damaged(
                string.Create(CultureInfo.InvariantCulture, $"The initialisation vector of the entry has {InitialisationVector.Length} bytes, not the {ivLength} that {Describe(cipher)} needs."),
                partName);
        }

        if (derivation != OdfKeyDerivation.OpenPgp && Salt.IsDefaultOrEmpty)
        {
            return Damaged("The key derivation of the entry has no salt.", partName);
        }

        if (CheckDerivation(derivation, partName) is { } derivationProblem)
        {
            return derivationProblem;
        }

        int keyLength = ExpectedKeyLength!.Value;
        if (KeySize is { } declared && declared != keyLength)
        {
            return Damaged(
                string.Create(CultureInfo.InvariantCulture, $"The key size of the entry is {declared} bytes, not the {keyLength} that {Describe(cipher)} needs."),
                partName);
        }

        if (ExpectedChecksumLength is { } checksumLength && Checksum.Length != checksumLength)
        {
            return Damaged(
                string.Create(CultureInfo.InvariantCulture, $"The checksum of the entry has {Checksum.Length} bytes, not the {checksumLength} that its checksum type needs."),
                partName);
        }

        return null;
    }

    private EncryptionRejection? CheckDerivation(OdfKeyDerivation derivation, string partName)
    {
        return derivation switch
        {
            OdfKeyDerivation.OpenPgp => null,
            OdfKeyDerivation.Argon2id => CheckArgon2(partName),
            _ => CheckPbkdf2(partName),
        };
    }

    private EncryptionRejection? CheckPbkdf2(string partName)
    {
        if (IterationCount is not { } iterations)
        {
            return Damaged("The key derivation of the entry has no valid iteration count.", partName);
        }

        if (iterations > OdfEncryptionOptions.MaxPbkdf2Iterations)
        {
            return Damaged(
                string.Create(CultureInfo.InvariantCulture, $"The iteration count of the entry is {iterations}, more than the {OdfEncryptionOptions.MaxPbkdf2Iterations} that are accepted."),
                partName);
        }

        return null;
    }

    // RFC 9106 section 3.1 ranges, then the ceilings of a hostile manifest: the memory and the work (passes times blocks) that a reader accepts.
    private EncryptionRejection? CheckArgon2(string partName)
    {
        if (Argon2Parameters is not { } parameters)
        {
            return Damaged("The Argon2id key derivation of the entry lacks its number of passes, its memory or its lanes.", partName);
        }

        if (!parameters.IsValid())
        {
            return Damaged("The Argon2id parameters of the entry are outside the ranges of RFC 9106.", partName);
        }

        if (parameters.MemoryKiB > OdfGcmCipher.MaxArgon2MemoryKiB)
        {
            return Damaged(
                string.Create(CultureInfo.InvariantCulture, $"The Argon2id memory of the entry is {parameters.MemoryKiB} KiB, more than the {OdfGcmCipher.MaxArgon2MemoryKiB} KiB that are accepted."),
                partName);
        }

        long work = (long)parameters.Iterations * parameters.MemoryKiB;
        if (work > OdfGcmCipher.MaxArgon2Work)
        {
            return Damaged(
                string.Create(CultureInfo.InvariantCulture, $"The Argon2id work of the entry is {work} blocks (passes times memory), more than the {OdfGcmCipher.MaxArgon2Work} that are accepted."),
                partName);
        }

        return null;
    }

    private static string Describe(OdfEntryCipher cipher)
    {
        return cipher == OdfEntryCipher.BlowfishCfb ? "Blowfish" : "AES-256";
    }

    private static EncryptionRejection Unsupported(string message, string partName)
    {
        return new EncryptionRejection(DiagnosticDescriptors.UnsupportedEncryptionAlgorithm, message, partName, IsStructural: false);
    }

    private static EncryptionRejection Damaged(string message, string partName)
    {
        return new EncryptionRejection(DiagnosticDescriptors.InvalidEncryptionParametersOrStructure, message, partName, IsStructural: true);
    }
}

/// <summary>
/// What the reader does with the encryption data of a package without decrypting it (FR-ODP-340): the classification of the package, and the
/// gate that turns "encrypted, no password" into <see cref="EncryptedDocumentException"/>.
/// </summary>
/// <remarks>
/// <see cref="EncryptedContainerDetector.ClassifyOdf"/> says whether the package is encrypted and rejects OpenPGP key transport; it leaves the
/// algorithms to the decryptor, as <c>Inspect</c> reports what a load would refuse. <see cref="Classify"/> adds the judgement of the algorithms
/// of every encrypted entry, which is what a load does before it asks for a password.
/// </remarks>
internal static class OdfEncryption
{
    /// <summary>
    /// Classifies the encryption of a package for a load: <see cref="EncryptedContainerDetector.ClassifyOdf"/> and, when that accepts the
    /// package, <see cref="OdfEncryptionData.Check"/> of every encrypted entry in manifest order (the first problem is the rejection).
    /// </summary>
    /// <param name="manifest">The manifest of the package.</param>
    /// <param name="format">The format of the package: <see cref="DocumentFormat.Odp"/> or <see cref="DocumentFormat.Otp"/>.</param>
    /// <returns>
    /// <see cref="EncryptedContainerScheme.None"/> when no entry is encrypted; <see cref="EncryptedContainerScheme.Odf"/> otherwise, with the
    /// rejection (PS2336 or PS3208) when an entry cannot be decrypted.
    /// </returns>
    /// <exception cref="ArgumentNullException"><paramref name="manifest"/> is <see langword="null"/>.</exception>
    public static EncryptedContainerInfo Classify(OdfManifest manifest, DocumentFormat format)
    {
        EncryptedContainerInfo info = EncryptedContainerDetector.ClassifyOdf(manifest, format);
        if (!info.IsEncrypted || info.Rejection is not null)
        {
            return info;
        }

        foreach (ManifestEntry entry in manifest.Entries)
        {
            if (entry.Encryption is { } data && data.Check(entry.FullPath) is { } rejection)
            {
                return info with { Rejection = rejection };
            }
        }

        return info;
    }

    /// <summary>
    /// Opens the session key of a package that is encrypted to OpenPGP recipients (FR-ODP-349), after everything that cannot be decrypted was rejected (<see cref="Classify"/>).
    /// </summary>
    /// <param name="manifest">The manifest of the package.</param>
    /// <param name="format">The format of the package.</param>
    /// <param name="options">The load options with the private keys.</param>
    /// <param name="scope">The operation scope.</param>
    /// <returns>The session key, which the caller clears; <see langword="null"/> when a password encrypts the package, or nothing does.</returns>
    /// <exception cref="UnsupportedFormatException">The encryption is not supported (PS2336).</exception>
    /// <exception cref="CorruptDocumentException">The encryption data is damaged, or some entries need a password and others the session key (PS3208).</exception>
    /// <exception cref="EncryptedDocumentException">None of the given keys opens the package.</exception>
    public static byte[]? OpenSessionKey(OdfManifest manifest, DocumentFormat format, LoadOptions options, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);
        string? mixed = null;
        bool any = false;
        foreach (ManifestEntry entry in manifest.Entries)
        {
            if (entry.Encryption is { } data)
            {
                bool isOpenPgp = data.KeyDerivation == OdfKeyDerivation.OpenPgp;
                any |= isOpenPgp;
                mixed ??= isOpenPgp ? null : entry.FullPath;
            }
        }

        if (!any)
        {
            return null;
        }

        EncryptedContainerInfo info = Classify(manifest, format);
        if (info.Rejection is null && mixed is not null)
        {
            info = info with { Rejection = new EncryptionRejection(DiagnosticDescriptors.InvalidEncryptionParametersOrStructure, "Some entries are encrypted with a password and others to OpenPGP keys.", mixed, IsStructural: true) };
        }

        EncryptedContainerDetector.ThrowIfRejected(info, scope.Diagnostics);
        return OdfPgpKeyInfo.Open(manifest.EncryptedKeys, options.Odp.OpenPgpKeys, scope);
    }

    /// <summary>
    /// Requires the password of an encrypted package: rejects what cannot be decrypted (<see cref="Classify"/>), then resolves the password with
    /// <see cref="PasswordResolution.Unlock"/>, so a package without a password fails with <see cref="EncryptedDocumentException"/> before any
    /// entry is read and <paramref name="verify"/> is not called.
    /// </summary>
    /// <param name="manifest">The manifest of the package.</param>
    /// <param name="format">The format of the package, passed to the password provider.</param>
    /// <param name="options">The load options: the password, the provider and the attempt limit.</param>
    /// <param name="scope">The operation scope.</param>
    /// <param name="verify">Checks one password against the checksum of the first encrypted entry (FR-ODP-343); it must not keep the password.</param>
    /// <returns>The accepted password, which the caller disposes; <see langword="null"/> when the package is not encrypted.</returns>
    /// <exception cref="ArgumentNullException">An argument is <see langword="null"/>.</exception>
    /// <exception cref="UnsupportedFormatException">An entry uses OpenPGP, an unknown algorithm or an algorithm not supported yet (PS2336).</exception>
    /// <exception cref="CorruptDocumentException">The encryption data of an entry contradicts its algorithm (PS3208).</exception>
    /// <exception cref="EncryptedDocumentException">No password was given, or the provider cancelled before a password was tried.</exception>
    /// <exception cref="InvalidPasswordException">A password was tried and rejected, and no attempt is left or the provider cancelled.</exception>
    public static SecretValue? Unlock(OdfManifest manifest, DocumentFormat format, LoadOptions options, OperationScope scope, Func<SecretValue, bool> verify)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(scope);
        ArgumentNullException.ThrowIfNull(verify);

        EncryptedContainerInfo info = Classify(manifest, format);
        if (!info.IsEncrypted)
        {
            return null;
        }

        EncryptedContainerDetector.ThrowIfRejected(info, scope.Diagnostics);
        return PasswordResolution.Unlock(options, format, scope, verify);
    }
}
