// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System.Collections.Immutable;

namespace PowerSharp.Security.Encryption;

/// <summary>
/// The standard <c>EncryptionInfo</c> of an encrypted OOXML package as typed values (spec 32 section 4.3, FR-SEC-040, SR-SEC-004; [MS-OFFCRYPTO]
/// 2.3.4.5 to 2.3.4.9): the <c>EncryptionHeader</c> and the <c>EncryptionVerifier</c>. The reader has checked that they agree with each other
/// (PS3208); it holds nothing that a password makes known.
/// </summary>
/// <param name="Version">The version and the flags of the stream: <c>fCryptoAPI</c> and <c>fAES</c> are set, and the flags equal <paramref name="HeaderFlags"/>.</param>
/// <param name="HeaderFlags">The <c>Flags</c> of the <c>EncryptionHeader</c>.</param>
/// <param name="AlgorithmId">The <c>AlgID</c> as the file has it: 0x660E, 0x660F, 0x6610, 0, or another value that a decryptor rejects.</param>
/// <param name="HashAlgorithmId">The <c>AlgIDHash</c> as the file has it: 0x8004 (SHA-1), 0, or another value that a decryptor rejects.</param>
/// <param name="KeySize">The <c>KeySize</c> in bits: 128, 192 or 256 for AES, which the <c>AlgID</c> fixes (128 when it is 0).</param>
/// <param name="ProviderType">The <c>ProviderType</c> as the file has it.</param>
/// <param name="CspName">The <c>CSPName</c> without its terminator; it is informational and is never used in a message or a description.</param>
/// <param name="Salt">The <c>Salt</c> of the verifier: 16 bytes.</param>
/// <param name="EncryptedVerifier">The <c>EncryptedVerifier</c>: 16 bytes.</param>
/// <param name="VerifierHashSize">The <c>VerifierHashSize</c>: 20, the size of a SHA-1 hash.</param>
/// <param name="EncryptedVerifierHash">The <c>EncryptedVerifierHash</c>: 32 bytes (the AES case).</param>
internal sealed record StandardEncryptionInfo(
    EncryptionVersion Version,
    uint HeaderFlags,
    uint AlgorithmId,
    uint HashAlgorithmId,
    int KeySize,
    uint ProviderType,
    string CspName,
    ImmutableArray<byte> Salt,
    ImmutableArray<byte> EncryptedVerifier,
    int VerifierHashSize,
    ImmutableArray<byte> EncryptedVerifierHash)
{
    /// <summary>Gets the cipher: <see cref="EncryptionCipherAlgorithm.Aes"/> for the AES identifiers and 0, else <see cref="EncryptionCipherAlgorithm.Unknown"/>.</summary>
    internal EncryptionCipherAlgorithm Cipher => AlgorithmId is 0 or EncryptionInfoReader.AlgIdAes128 or EncryptionInfoReader.AlgIdAes192 or EncryptionInfoReader.AlgIdAes256
        ? EncryptionCipherAlgorithm.Aes
        : EncryptionCipherAlgorithm.Unknown;

    /// <summary>Gets the hash: <see cref="EncryptionHashAlgorithm.Sha1"/> for 0x8004 and 0 (the only hash of the scheme), else <see cref="EncryptionHashAlgorithm.Unknown"/>.</summary>
    internal EncryptionHashAlgorithm Hash => HashAlgorithmId is 0 or EncryptionInfoReader.AlgIdSha1
        ? EncryptionHashAlgorithm.Sha1
        : EncryptionHashAlgorithm.Unknown;
}
