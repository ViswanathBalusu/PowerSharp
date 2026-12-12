// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Collections.Immutable;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Manifest;
using PowerSharp.Primitives.Operations;
using PowerSharp.Security.Encryption;

namespace PowerSharp.Security;

/// <summary>
/// Describes the encryption of a container for <c>Inspect</c> without a password (spec 32 section 4.1, FR-SEC-006): the cipher, the key size, the
/// hash, the spin count and whether the package has an integrity value.
/// </summary>
/// <remarks>
/// <para>
/// The OOXML descriptions are views of the typed descriptors of <see cref="EncryptionInfoReader"/>, the single reader of the agile and standard
/// <c>EncryptionInfo</c>: what a load rejects as damaged, an inspection rejects with the same PS3208, and the values it reports are the ones a
/// decryptor would use. The summary reads no salt, no encrypted key and no verifier of its own and cannot derive a key; it accepts what a
/// decryptor refuses for an algorithm it does not support (an algorithm the reader does not recognize is reported as
/// <see cref="EncryptionDescription.UnknownName"/>). When a decryptor answers <see cref="IEncryptionServices.Describe"/> its description replaces this one.
/// </para>
/// <para>
/// A value that reaches a description is the name of a recognized algorithm or <see cref="EncryptionDescription.UnknownName"/>, so that a
/// description never carries document text. A descriptor that is damaged or too short is reported as a rejection with PS3208; nothing is thrown.
/// </para>
/// </remarks>
internal static class EncryptionDescriptorSummary
{
    /// <summary>The size of the largest agile descriptor that is read; real descriptors are a few kilobytes.</summary>
    internal const int MaxAgileDescriptorBytes = EncryptionInfoReader.MaxEncryptionInfoBytes;

    /// <summary>The size of the largest standard <c>EncryptionInfo</c> that is read: the version, the header with a CSP name and the verifier.</summary>
    internal const int MaxStandardHeaderBytes = EncryptionInfoReader.MaxStandardInfoBytes;

    private const int MaxKeyBits = 4096;

    /// <summary>
    /// Describes agile encryption from the whole <c>EncryptionInfo</c> stream ([MS-OFFCRYPTO] 2.3.4.10): the XML descriptor that follows the
    /// 8-byte version header.
    /// </summary>
    /// <param name="info">The bytes of the stream, at least the 8-byte header.</param>
    /// <param name="scope">The operation scope: limits and diagnostics of the XML reader.</param>
    /// <returns>The description, or the rejection (PS3208) when the XML is damaged or its parameters contradict each other.</returns>
    internal static DescriptionResult DescribeAgile(ReadOnlyMemory<byte> info, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        EncryptionInfoReadResult read = EncryptionInfoReader.TryRead(info, scope);
        if (read.Rejection is { } rejection)
        {
            return new DescriptionResult(null, rejection);
        }

        if (read.Agile is not { } agile)
        {
            return Damaged("The EncryptionInfo is not agile encryption.");
        }

        AgileCipherParameters keyData = agile.KeyData;
        return new DescriptionResult(
            new EncryptionDescription(
                EncryptionKind.Agile,
                CipherName(keyData.Cipher, keyData.Chaining),
                keyData.KeyBits,
                HashName(keyData.Hash),
                agile.PasswordKeyEncryptor is { } password ? (int)Math.Min(password.SpinCount, int.MaxValue) : null,
                agile.DataIntegrity is not null),
            null);
    }

    /// <summary>
    /// Describes standard encryption from the <c>EncryptionInfo</c> stream ([MS-OFFCRYPTO] 2.3.4.5): version, flags, the header and the verifier.
    /// </summary>
    /// <param name="info">The bytes of the stream: up to <see cref="MaxStandardHeaderBytes"/>, which hold the header and the verifier of every valid stream.</param>
    /// <returns>The description, or the rejection (PS3208) when the header or the verifier is too short or their values contradict each other.</returns>
    internal static DescriptionResult DescribeStandard(ReadOnlySpan<byte> info)
    {
        EncryptionInfoReadResult read = EncryptionInfoReader.TryReadStandard(info);
        if (read.Rejection is { } rejection)
        {
            return new DescriptionResult(null, rejection);
        }

        if (read.Standard is not { } standard)
        {
            return Damaged("The EncryptionInfo is not standard encryption.");
        }

        return new DescriptionResult(
            new EncryptionDescription(
                EncryptionKind.Standard,
                standard.Cipher == EncryptionCipherAlgorithm.Aes ? "AES-ECB" : EncryptionDescription.UnknownName,
                standard.KeySize,
                HashName(standard.Hash),
                EncryptionSettings.LegacySpinCount,
                HasIntegrity: false),
            null);
    }
    /// <summary>
    /// Describes the RC4 CryptoAPI encryption of a PPT: SHA-1, 50,000 iterations and no integrity value are fixed by [MS-OFFCRYPTO] 2.3.5; the key
    /// size is the one the session header gave.
    /// </summary>
    /// <param name="keyBits">The key size in bits: 40 to 128, in steps of 8.</param>
    /// <returns>The description.</returns>
    internal static EncryptionDescription DescribeRc4(int keyBits)
    {
        return new EncryptionDescription(EncryptionKind.Rc4CryptoApi, "RC4", keyBits, "SHA1", EncryptionSettings.LegacySpinCount, HasIntegrity: false);
    }

    /// <summary>
    /// Describes ODF encryption from the manifest entry that carries it (FR-ODP-340, FR-ODP-341, FR-ODP-346).
    /// </summary>
    /// <param name="data">The <c>manifest:encryption-data</c> of an encrypted entry.</param>
    /// <returns>The description; <see cref="EncryptionDescription.Kind"/> is <see langword="null"/>.</returns>
    internal static EncryptionDescription DescribeOdf(OdfEncryptionData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        string algorithm = data.AlgorithmName ?? string.Empty;
        string cipher;
        int keyBits;
        bool integrity = false;
        if (algorithm.Contains("aes256-gcm", StringComparison.OrdinalIgnoreCase))
        {
            cipher = "AES-GCM";
            keyBits = 256;
            integrity = true;
        }
        else if (algorithm.Contains("aes256-cbc", StringComparison.OrdinalIgnoreCase))
        {
            cipher = "AES-CBC";
            keyBits = 256;
        }
        else if (algorithm.Contains("blowfish", StringComparison.OrdinalIgnoreCase))
        {
            cipher = "Blowfish-CFB";
            keyBits = 128;
        }
        else
        {
            cipher = EncryptionDescription.UnknownName;
            keyBits = data.KeySize is > 0 and <= MaxKeyBits / 8 ? data.KeySize.Value * 8 : 0;
        }

        string start = data.StartKeyGenerationName ?? string.Empty;
        string hash = start.Length == 0 || start.Contains("sha1", StringComparison.OrdinalIgnoreCase)
            ? "SHA1"
            : start.Contains("sha256", StringComparison.OrdinalIgnoreCase)
                ? "SHA256"
                : start.Contains("sha512", StringComparison.OrdinalIgnoreCase) ? "SHA512" : EncryptionDescription.UnknownName;
        return new EncryptionDescription(null, cipher, keyBits, hash, data.IterationCount, integrity);
    }

    /// <summary>
    /// Picks the entry whose encryption data an ODF description is read from: <c>content.xml</c> when it is encrypted, else the first encrypted entry.
    /// </summary>
    /// <param name="entries">The entries of the manifest.</param>
    /// <returns>The encryption data, or <see langword="null"/> when no entry is encrypted.</returns>
    internal static OdfEncryptionData? FindOdfEncryption(ImmutableArray<ManifestEntry> entries)
    {
        OdfEncryptionData? first = null;
        foreach (ManifestEntry entry in entries)
        {
            if (entry.Encryption is not { } data)
            {
                continue;
            }

            if (string.Equals(entry.FullPath, "content.xml", StringComparison.Ordinal))
            {
                return data;
            }

            first ??= data;
        }

        return first;
    }

    private static DescriptionResult Damaged(string message)
    {
        return new DescriptionResult(
            null,
            new EncryptionRejection(DiagnosticDescriptors.InvalidEncryptionParametersOrStructure, message, "EncryptionInfo", IsStructural: true));
    }

    // Names an algorithm by its spelling in the descriptor and its chaining mode (ChainingModeCBC and ChainingModeCFB of [MS-OFFCRYPTO] 2.3.4.11).
    private static string CipherName(EncryptionCipherAlgorithm cipher, EncryptionCipherChaining chaining)
    {
        string name = cipher switch
        {
            EncryptionCipherAlgorithm.Aes => "AES",
            EncryptionCipherAlgorithm.Rc2 => "RC2",
            EncryptionCipherAlgorithm.Des => "DES",
            EncryptionCipherAlgorithm.TripleDes => "3DES",
            EncryptionCipherAlgorithm.TripleDes112 => "3DES_112",
            _ => EncryptionDescription.UnknownName,
        };
        return chaining switch
        {
            EncryptionCipherChaining.Cbc => name + "-CBC",
            EncryptionCipherChaining.Cfb => name + "-CFB",
            _ => name,
        };
    }

    private static string HashName(EncryptionHashAlgorithm hash)
    {
        return hash switch
        {
            EncryptionHashAlgorithm.Sha1 => "SHA1",
            EncryptionHashAlgorithm.Sha256 => "SHA256",
            EncryptionHashAlgorithm.Sha384 => "SHA384",
            EncryptionHashAlgorithm.Sha512 => "SHA512",
            EncryptionHashAlgorithm.Md5 => "MD5",
            EncryptionHashAlgorithm.Md4 => "MD4",
            EncryptionHashAlgorithm.Md2 => "MD2",
            EncryptionHashAlgorithm.Ripemd128 => "RIPEMD-128",
            EncryptionHashAlgorithm.Ripemd160 => "RIPEMD-160",
            EncryptionHashAlgorithm.Whirlpool => "WHIRLPOOL",
            _ => EncryptionDescription.UnknownName,
        };
    }
}
/// <summary>The outcome of reading a descriptor: the description, or the rejection that says why the descriptor cannot be described.</summary>
/// <param name="Description">The description, or <see langword="null"/> when the descriptor is damaged.</param>
/// <param name="Rejection">The rejection (PS3208), or <see langword="null"/> when the descriptor was described.</param>
internal readonly record struct DescriptionResult(EncryptionDescription? Description, EncryptionRejection? Rejection);
