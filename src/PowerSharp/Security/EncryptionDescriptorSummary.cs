// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Formats.Odf.Manifest;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Security;

/// <summary>
/// Reads the few values of an encryption descriptor that <c>Inspect</c> reports without a password (spec 32 section 4.1, FR-SEC-006): the cipher,
/// the key size, the hash, the spin count and whether the package has an integrity value.
/// </summary>
/// <remarks>
/// <para>
/// This is the summary reader of the inspection, not the descriptor parser of the decryptors: it reads no salt, no encrypted key and no verifier,
/// so it cannot derive a key, and it accepts what the full parsers of the stories S32.01, S32.02 and S23 may later refuse (an algorithm it does not
/// know is reported as <see cref="EncryptionDescription.UnknownName"/>). When a decryptor answers <see cref="IEncryptionServices.Describe"/> its
/// description replaces this one.
/// </para>
/// <para>
/// A value of the document that reaches a description is a short token of letters, digits, hyphens and underscores, or
/// <see cref="EncryptionDescription.UnknownName"/>, so that a description never carries document text. A descriptor that is damaged or too short
/// is reported as a rejection with PS3208; nothing is thrown.
/// </para>
/// </remarks>
internal static class EncryptionDescriptorSummary
{
    /// <summary>The size of the largest agile descriptor that is read; real descriptors are a few kilobytes.</summary>
    internal const int MaxAgileDescriptorBytes = 1024 * 1024;

    /// <summary>The size of the largest standard <c>EncryptionHeader</c> that is read: the fixed fields and a CSP name.</summary>
    internal const int MaxStandardHeaderBytes = 4096;

    private const string EncryptionInfoName = "EncryptionInfo";
    private const string EncryptionNamespace = "http://schemas.microsoft.com/office/2006/encryption";
    private const string PasswordKeyEncryptorNamespace = "http://schemas.microsoft.com/office/2006/keyEncryptor/password";
    private const int MaxTokenLength = 32;
    private const int MaxKeyBits = 4096;

    private const uint AlgIdAes128 = 0x660E;
    private const uint AlgIdAes192 = 0x660F;
    private const uint AlgIdAes256 = 0x6610;
    private const uint AlgIdSha1 = 0x8004;

    /// <summary>
    /// Describes agile encryption from the whole <c>EncryptionInfo</c> stream ([MS-OFFCRYPTO] 2.3.4.10): the XML descriptor that follows the
    /// 8-byte version header.
    /// </summary>
    /// <param name="info">The bytes of the stream, at least the 8-byte header.</param>
    /// <param name="scope">The operation scope: limits and diagnostics of the XML reader.</param>
    /// <returns>The description, or the rejection (PS3208) when the XML is damaged or lacks the key data.</returns>
    internal static DescriptionResult DescribeAgile(ReadOnlyMemory<byte> info, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        if (info.Length <= EncryptedContainerDetector.EncryptionInfoHeadLength)
        {
            return Damaged("The agile EncryptionInfo has no descriptor after its version header.");
        }

        ReadOnlyMemory<byte> xml = info[EncryptedContainerDetector.EncryptionInfoHeadLength..];
        string? keyCipher = null;
        string? keyChaining = null;
        string? keyHash = null;
        int keyBits = 0;
        bool hasKeyData = false;
        bool hasIntegrity = false;
        int? spinCount = null;
        bool insidePasswordEncryptor = false;
        int passwordEncryptorDepth = -1;

        try
        {
            using var stream = new MemoryStream(xml.ToArray(), writable: false);
            using XmlReader reader = SafeXml.CreateReader(stream, SafeXmlReaderOptions.Default, scope, EncryptionInfoName);
            if (reader.MoveToContent() != XmlNodeType.Element)
            {
                return Damaged("The agile EncryptionInfo has no root element.");
            }

            if (reader.LocalName != "encryption" || reader.NamespaceURI != EncryptionNamespace)
            {
                return Damaged("The root element of the agile EncryptionInfo is not encryption.");
            }

            while (reader.Read())
            {
                if (reader.NodeType == XmlNodeType.EndElement)
                {
                    if (insidePasswordEncryptor && reader.Depth == passwordEncryptorDepth)
                    {
                        insidePasswordEncryptor = false;
                    }

                    continue;
                }

                if (reader.NodeType != XmlNodeType.Element)
                {
                    continue;
                }

                if (reader.Depth == 1 && reader.NamespaceURI == EncryptionNamespace)
                {
                    if (reader.LocalName == "keyData" && !hasKeyData)
                    {
                        hasKeyData = true;
                        keyCipher = reader.GetAttribute("cipherAlgorithm");
                        keyChaining = reader.GetAttribute("cipherChaining");
                        keyHash = reader.GetAttribute("hashAlgorithm");
                        if (!TryParseKeyBits(reader.GetAttribute("keyBits"), out keyBits))
                        {
                            return Damaged("The key size of the agile EncryptionInfo is missing or out of range.");
                        }
                    }
                    else if (reader.LocalName == "dataIntegrity")
                    {
                        hasIntegrity = true;
                    }

                    continue;
                }

                if (reader.Depth == 2 && reader.NamespaceURI == EncryptionNamespace && reader.LocalName == "keyEncryptor")
                {
                    insidePasswordEncryptor = reader.GetAttribute("uri") == PasswordKeyEncryptorNamespace && !reader.IsEmptyElement;
                    passwordEncryptorDepth = reader.Depth;
                    continue;
                }

                if (insidePasswordEncryptor
                    && spinCount is null
                    && reader.Depth == 3
                    && reader.LocalName == "encryptedKey"
                    && reader.NamespaceURI == PasswordKeyEncryptorNamespace
                    && int.TryParse(reader.GetAttribute("spinCount"), NumberStyles.None, CultureInfo.InvariantCulture, out int spin))
                {
                    spinCount = spin;
                }
            }
        }
        catch (XmlException)
        {
            return Damaged("The agile EncryptionInfo is not well-formed XML.");
        }

        if (!hasKeyData)
        {
            return Damaged("The agile EncryptionInfo has no keyData element.");
        }

        return new DescriptionResult(
            new EncryptionDescription(
                EncryptionKind.Agile,
                CipherName(Token(keyCipher), keyChaining),
                keyBits,
                Token(keyHash),
                spinCount,
                hasIntegrity),
            null);
    }

    /// <summary>
    /// Describes standard encryption from the start of the <c>EncryptionInfo</c> stream ([MS-OFFCRYPTO] 2.3.4.5): version, flags, the size of the
    /// header and its fixed fields.
    /// </summary>
    /// <param name="head">The first bytes of the stream: 12 for the version, the flags and the header size, and 32 for the fixed fields of the header.</param>
    /// <returns>The description, or the rejection (PS3208) when the header is too short or its values contradict each other.</returns>
    internal static DescriptionResult DescribeStandard(ReadOnlySpan<byte> head)
    {
        const int SizeField = 8;
        const int FixedFields = 32;
        int headerStart = SizeField + sizeof(uint);
        if (head.Length < headerStart)
        {
            return Damaged("The standard EncryptionInfo is too short to hold the header size.");
        }

        uint headerSize = BinaryPrimitives.ReadUInt32LittleEndian(head[SizeField..]);
        if (headerSize < FixedFields || headerSize > MaxStandardHeaderBytes)
        {
            return Damaged("The header of the standard EncryptionInfo has an invalid size.");
        }

        if (head.Length < headerStart + FixedFields)
        {
            return Damaged("The standard EncryptionInfo is too short to hold its header.");
        }

        ReadOnlySpan<byte> header = head[headerStart..];
        uint algorithm = BinaryPrimitives.ReadUInt32LittleEndian(header[8..]);
        uint hash = BinaryPrimitives.ReadUInt32LittleEndian(header[12..]);
        uint keySize = BinaryPrimitives.ReadUInt32LittleEndian(header[16..]);

        // AlgID 0 means the algorithm that the flags name, which is AES here (the detector accepted fAES); the key size then says which.
        int? expected = algorithm switch
        {
            AlgIdAes128 => 128,
            AlgIdAes192 => 192,
            AlgIdAes256 => 256,
            _ => null,
        };
        if (expected is { } bits && keySize != bits)
        {
            return Damaged("The key size of the standard EncryptionInfo does not match its algorithm.");
        }

        if (keySize == 0 || keySize > MaxKeyBits)
        {
            return Damaged("The key size of the standard EncryptionInfo is missing or out of range.");
        }

        bool aesKnown = expected is not null || (algorithm == 0 && keySize is 128 or 192 or 256);
        string hashName = hash is 0 or AlgIdSha1 ? "SHA1" : EncryptionDescription.UnknownName;
        return new DescriptionResult(
            new EncryptionDescription(
                EncryptionKind.Standard,
                aesKnown ? "AES-ECB" : EncryptionDescription.UnknownName,
                (int)keySize,
                hashName,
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
            new EncryptionRejection(DiagnosticDescriptors.InvalidEncryptionParametersOrStructure, message, EncryptionInfoName, IsStructural: true));
    }

    private static bool TryParseKeyBits(string? value, out int keyBits)
    {
        return int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out keyBits) && keyBits is > 0 and <= MaxKeyBits;
    }

    // Names an algorithm by its token and its chaining mode (ChainingModeCBC and ChainingModeCFB of [MS-OFFCRYPTO] 2.3.4.11).
    private static string CipherName(string algorithm, string? chaining)
    {
        string mode = chaining switch
        {
            "ChainingModeCBC" => "CBC",
            "ChainingModeCFB" => "CFB",
            _ => string.Empty,
        };
        return mode.Length == 0 ? algorithm : algorithm + "-" + mode;
    }

    // A value of the document reaches a description only when it is a short token of letters, digits, hyphens and underscores.
    private static string Token(string? value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > MaxTokenLength)
        {
            return EncryptionDescription.UnknownName;
        }

        foreach (char c in value)
        {
            if (!(c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= '0' and <= '9' or '-' or '_'))
            {
                return EncryptionDescription.UnknownName;
            }
        }

        return value;
    }
}

/// <summary>The outcome of reading a descriptor: the description, or the rejection that says why the descriptor cannot be described.</summary>
/// <param name="Description">The description, or <see langword="null"/> when the descriptor is damaged.</param>
/// <param name="Rejection">The rejection (PS3208), or <see langword="null"/> when the descriptor was described.</param>
internal readonly record struct DescriptionResult(EncryptionDescription? Description, EncryptionRejection? Rejection);
