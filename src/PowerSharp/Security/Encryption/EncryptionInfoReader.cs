// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml;
using PowerSharp.Diagnostics;
using PowerSharp.Packaging.Xml;
using PowerSharp.Primitives.Diagnostics;
using PowerSharp.Primitives.Operations;

namespace PowerSharp.Security.Encryption;

/// <summary>
/// What <see cref="EncryptionInfoReader"/> made of an <c>EncryptionInfo</c> stream: the scheme with the version it was selected by, and the typed
/// descriptor of that scheme.
/// </summary>
/// <param name="Container">
/// The classification of the version and flags (FR-SEC-002), with <see cref="EncryptedContainerInfo.Rejection"/> set when the stream cannot be
/// used: PS3207 for extensible encryption and other schemes that are not supported, PS3208 for a damaged or inconsistent descriptor.
/// </param>
/// <param name="Agile">The agile descriptor, or <see langword="null"/> when the scheme is not agile or the stream is rejected.</param>
/// <param name="Standard">The standard descriptor, or <see langword="null"/> when the scheme is not standard or the stream is rejected.</param>
internal sealed record EncryptionInfoReadResult(EncryptedContainerInfo Container, AgileEncryptionInfo? Agile, StandardEncryptionInfo? Standard)
{
    /// <summary>Gets the reason the stream cannot be used, or <see langword="null"/> when a descriptor was read.</summary>
    internal EncryptionRejection? Rejection => Container.Rejection;
}

/// <summary>
/// Reads the <c>EncryptionInfo</c> stream of an encrypted OOXML package into typed descriptors, the single source of the agile and standard
/// parameters for the decryptors and for <c>Inspect</c> (spec 32 sections 4.1 to 4.3, FR-SEC-002, FR-SEC-020, FR-SEC-022, FR-SEC-040, SR-SEC-003,
/// SR-SEC-004; [MS-OFFCRYPTO] 2.3.4).
/// </summary>
/// <remarks>
/// <para>
/// The version and flags select the scheme through <see cref="EncryptedContainerDetector.ClassifyEncryptionInfo"/>: agile (4.4, reserved value 0x40) and
/// standard (2.2, 3.2 and 4.2 with <c>fCryptoAPI</c> and <c>fAES</c>) are read; extensible (3.3 and 4.3) and every other version are rejected with PS3207.
/// The agile XML is read through <see cref="SafeXml"/> (DTDs prohibited, no resolver, the limits of the operation) and attribute by attribute, so
/// nothing is built that the descriptor does not need; a stream larger than <see cref="MaxEncryptionInfoBytes"/> is rejected before it is read.
/// </para>
/// <para>
/// The reader checks structure and consistency, not support: an algorithm it does not recognize is <c>Unknown</c> in the typed descriptor and the
/// parameters that depend on it are only range-checked, because the decryptors reject such algorithms with PS3207 (FR-SEC-021) and <c>Inspect</c>
/// reports them. The checks of FR-SEC-022 are made for a recognized algorithm: the hash size equals the output of the hash, the salt is as long as
/// <c>saltSize</c> and 1 to 65,536 bytes, the block size is the one of the cipher, and the key bits are valid for the cipher. Binary values are
/// decoded only after the length of their text is checked, so that a damaged descriptor never allocates more than its fixed limits.
/// </para>
/// <para>
/// <see cref="TryRead"/> reports a rejection in the result, which is what an inspection wants; <see cref="Read"/> throws it, which is what a load
/// does. No message carries a value of the document, and no value of the descriptor is secret: the salts and encrypted values are what the file stores.
/// </para>
/// </remarks>
internal static class EncryptionInfoReader
{
    /// <summary>The size of the largest <c>EncryptionInfo</c> stream that is read (FR-SEC-230).</summary>
    internal const int MaxEncryptionInfoBytes = SecurityLimits.MaxEncryptionInfoBytes;

    /// <summary>The largest salt of an agile descriptor in bytes (FR-SEC-022, FR-SEC-230).</summary>
    internal const int MaxSaltSize = SecurityLimits.MaxSaltSize;

    /// <summary>The size of the largest standard <c>EncryptionHeader</c> that is read: the fixed fields and a CSP name.</summary>
    internal const int MaxStandardHeaderBytes = 4096;

    /// <summary>The size of the standard <c>EncryptionVerifier</c> of AES: salt size, salt, verifier, hash size and the encrypted hash.</summary>
    internal const int StandardVerifierBytes = sizeof(uint) + 16 + 16 + sizeof(uint) + 32;

    /// <summary>The size of the largest standard <c>EncryptionInfo</c> stream that is read: version, flags and header size, the header and the verifier.</summary>
    internal const int MaxStandardInfoBytes = EncryptedContainerDetector.EncryptionInfoHeadLength + sizeof(uint) + MaxStandardHeaderBytes + StandardVerifierBytes;

    /// <summary>The <c>AlgID</c> of AES with a 128-bit key.</summary>
    internal const uint AlgIdAes128 = 0x660E;

    /// <summary>The <c>AlgID</c> of AES with a 192-bit key.</summary>
    internal const uint AlgIdAes192 = 0x660F;

    /// <summary>The <c>AlgID</c> of AES with a 256-bit key.</summary>
    internal const uint AlgIdAes256 = 0x6610;

    /// <summary>The <c>AlgIDHash</c> of SHA-1.</summary>
    internal const uint AlgIdSha1 = 0x8004;

    private const string EncryptionInfoName = "EncryptionInfo";
    private const string EncryptionNamespace = "http://schemas.microsoft.com/office/2006/encryption";
    private const string PasswordKeyEncryptorNamespace = "http://schemas.microsoft.com/office/2006/keyEncryptor/password";
    private const string CertificateKeyEncryptorNamespace = "http://schemas.microsoft.com/office/2006/keyEncryptor/certificate";
    private const int MaxEncryptedValueBytes = 2 * MaxSaltSize;
    private const int MaxHashSize = 1024;
    private const int MaxKeyBits = 2048;
    private const int MaxBlockSize = 4096;
    private const int StandardSaltSize = 16;
    private const int StandardVerifierHashSize = 20;
    private const int StandardEncryptedVerifierHashSize = 32;
    private const int StandardFixedHeaderBytes = 32;

    /// <summary>
    /// Reads an <c>EncryptionInfo</c> stream and throws when it cannot be used (a load).
    /// </summary>
    /// <param name="info">The whole stream.</param>
    /// <param name="scope">The operation scope: limits, diagnostics, cancellation.</param>
    /// <returns>The scheme and its descriptor.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="UnsupportedFormatException">The scheme is extensible or not defined (PS3207).</exception>
    /// <exception cref="CorruptDocumentException">The stream is damaged or its parameters contradict each other (PS3208).</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static EncryptionInfoReadResult Read(ReadOnlyMemory<byte> info, OperationScope scope)
    {
        EncryptionInfoReadResult result = TryRead(info, scope);
        EncryptedContainerDetector.ThrowIfRejected(result.Container, scope.Diagnostics);
        return result;
    }

    /// <summary>
    /// Reads an <c>EncryptionInfo</c> stream and reports what is wrong with it in the result instead of throwing (an inspection).
    /// </summary>
    /// <param name="info">The whole stream.</param>
    /// <param name="scope">The operation scope: limits, diagnostics, cancellation.</param>
    /// <returns>The scheme and its descriptor, or the scheme with the rejection; nothing is reported to the diagnostics.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="scope"/> is <see langword="null"/>.</exception>
    /// <exception cref="OperationCanceledException">The operation was cancelled.</exception>
    internal static EncryptionInfoReadResult TryRead(ReadOnlyMemory<byte> info, OperationScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        scope.Cancellation.ThrowIfCancellationRequested();

        int headLength = Math.Min(info.Length, EncryptedContainerDetector.EncryptionInfoHeadLength);
        EncryptedContainerInfo container = EncryptedContainerDetector.ClassifyEncryptionInfo(info.Span[..headLength]);
        if (container.Rejection is not null)
        {
            return new EncryptionInfoReadResult(container, null, null);
        }

        if (info.Length > MaxEncryptionInfoBytes)
        {
            return Damaged(
                container,
                string.Create(CultureInfo.InvariantCulture, $"The EncryptionInfo has {info.Length} bytes, more than the {MaxEncryptionInfoBytes} that are read."));
        }

        return container.Scheme switch
        {
            EncryptedContainerScheme.Agile => ReadAgile(container, info, scope),
            EncryptedContainerScheme.Standard => ReadStandard(container, info.Span),
            _ => Rejected(
                container,
                DiagnosticDescriptors.UnsupportedEncryptionSchemeOrAlgorithm,
                "The EncryptionInfo is not agile or standard encryption.",
                isStructural: false),
        };
    }

    /// <summary>
    /// Reads a standard <c>EncryptionInfo</c> stream without an operation scope, which only the agile XML needs, and reports what is wrong with it in the
    /// result (an inspection that has read the stream already).
    /// </summary>
    /// <param name="info">The whole stream, or at least <see cref="MaxStandardInfoBytes"/> of it.</param>
    /// <returns>The scheme and the standard descriptor, or the rejection; a stream of another scheme is rejected with PS3208.</returns>
    internal static EncryptionInfoReadResult TryReadStandard(ReadOnlySpan<byte> info)
    {
        EncryptedContainerInfo container = EncryptedContainerDetector.ClassifyEncryptionInfo(info[..Math.Min(info.Length, EncryptedContainerDetector.EncryptionInfoHeadLength)]);
        if (container.Rejection is not null)
        {
            return new EncryptionInfoReadResult(container, null, null);
        }

        return container.Scheme == EncryptedContainerScheme.Standard
            ? ReadStandard(container, info)
            : Damaged(container, "The EncryptionInfo is not standard encryption.");
    }
    /// <summary>The output size of a hash in bytes, or <see langword="null"/> for <see cref="EncryptionHashAlgorithm.Unknown"/>.</summary>
    /// <param name="hash">The hash.</param>
    /// <returns>The size.</returns>
    internal static int? HashOutputSize(EncryptionHashAlgorithm hash)
    {
        return hash switch
        {
            EncryptionHashAlgorithm.Sha1 or EncryptionHashAlgorithm.Ripemd160 => 20,
            EncryptionHashAlgorithm.Sha256 => 32,
            EncryptionHashAlgorithm.Sha384 => 48,
            EncryptionHashAlgorithm.Sha512 or EncryptionHashAlgorithm.Whirlpool => 64,
            EncryptionHashAlgorithm.Md5 or EncryptionHashAlgorithm.Md4 or EncryptionHashAlgorithm.Md2 or EncryptionHashAlgorithm.Ripemd128 => 16,
            _ => null,
        };
    }

    /// <summary>The block size of a cipher in bytes, or <see langword="null"/> for <see cref="EncryptionCipherAlgorithm.Unknown"/>.</summary>
    /// <param name="cipher">The cipher.</param>
    /// <returns>The size.</returns>
    internal static int? CipherBlockSize(EncryptionCipherAlgorithm cipher)
    {
        return cipher switch
        {
            EncryptionCipherAlgorithm.Aes => 16,
            EncryptionCipherAlgorithm.Rc2 or EncryptionCipherAlgorithm.Des or EncryptionCipherAlgorithm.TripleDes or EncryptionCipherAlgorithm.TripleDes112 => 8,
            _ => null,
        };
    }

    // ---- agile ----

    private static EncryptionInfoReadResult ReadAgile(EncryptedContainerInfo container, ReadOnlyMemory<byte> info, OperationScope scope)
    {
        if (info.Length <= EncryptedContainerDetector.EncryptionInfoHeadLength)
        {
            return Damaged(container, "The agile EncryptionInfo has no descriptor after its version header.");
        }

        ReadOnlyMemory<byte> xml = info[EncryptedContainerDetector.EncryptionInfoHeadLength..];
        using Stream stream = MemoryMarshal.TryGetArray(xml, out ArraySegment<byte> segment) && segment.Array is { } array
            ? new MemoryStream(array, segment.Offset, segment.Count, writable: false)
            : new MemoryStream(xml.ToArray(), writable: false);

        string? error;
        AgileEncryptionInfo? agile;
        try
        {
            using XmlReader reader = SafeXml.CreateReader(stream, SafeXmlReaderOptions.Default, scope, EncryptionInfoName);
            error = ReadAgileDescriptor(reader, out agile);
            while (error is null && reader.Read())
            {
                // The rest of the document is read so that damage after the root is found.
            }
        }
        catch (XmlException)
        {
            return Damaged(container, "The agile EncryptionInfo is not well-formed XML.");
        }

        return error is not null || agile is null
            ? Damaged(container, error ?? "The agile EncryptionInfo has no descriptor.")
            : new EncryptionInfoReadResult(container, agile, null);
    }

    private static string? ReadAgileDescriptor(XmlReader reader, out AgileEncryptionInfo? result)
    {
        result = null;
        if (reader.MoveToContent() != XmlNodeType.Element)
        {
            return "The agile EncryptionInfo has no root element.";
        }

        if (reader.LocalName != "encryption" || reader.NamespaceURI != EncryptionNamespace)
        {
            return "The root element of the agile EncryptionInfo is not encryption.";
        }

        AgileCipherParameters? keyData = null;
        RawIntegrity? integrity = null;
        bool hasKeyEncryptors = false;
        AgilePasswordKeyEncryptor? password = null;
        int certificates = 0;
        int ignored = 0;
        List<AgileCertificateKeyEncryptor> certificateEncryptors = [];
        int rootDepth = reader.Depth;
        if (!reader.IsEmptyElement)
        {
            reader.Read();
            while (!reader.EOF && reader.Depth > rootDepth)
            {
                if (reader.NodeType != XmlNodeType.Element || reader.NamespaceURI != EncryptionNamespace)
                {
                    reader.Skip();
                    continue;
                }

                string? error;
                switch (reader.LocalName)
                {
                    case "keyData":
                        if (keyData is not null)
                        {
                            return "The agile EncryptionInfo has more than one keyData element.";
                        }

                        error = ReadCipherParameters(reader, "keyData", out keyData);
                        reader.Skip();
                        break;

                    case "dataIntegrity":
                        if (integrity is not null)
                        {
                            return "The agile EncryptionInfo has more than one dataIntegrity element.";
                        }

                        error = ReadRawIntegrity(reader, out integrity);
                        reader.Skip();
                        break;

                    case "keyEncryptors":
                        if (hasKeyEncryptors)
                        {
                            return "The agile EncryptionInfo has more than one keyEncryptors element.";
                        }

                        hasKeyEncryptors = true;
                        error = ReadKeyEncryptors(reader, ref password, ref certificates, ref ignored, certificateEncryptors);
                        break;

                    default:
                        reader.Skip();
                        continue;
                }

                if (error is not null)
                {
                    return error;
                }
            }
        }

        if (keyData is null)
        {
            return "The agile EncryptionInfo has no keyData element.";
        }

        AgileDataIntegrity? dataIntegrity = null;
        if (integrity is { } raw)
        {
            if (!IsEncryptedValue(raw.EncryptedHmacKey, keyData.BlockSize, keyData.HashSize)
                || !IsEncryptedValue(raw.EncryptedHmacValue, keyData.BlockSize, keyData.HashSize))
            {
                return "The HMAC values of the agile EncryptionInfo are not whole blocks of at least the hash size.";
            }

            dataIntegrity = new AgileDataIntegrity(raw.EncryptedHmacKey, raw.EncryptedHmacValue);
        }

        result = new AgileEncryptionInfo(keyData, dataIntegrity, password, certificates, ignored) { CertificateKeyEncryptors = [.. certificateEncryptors] };
        return null;
    }

    private static string? ReadKeyEncryptors(XmlReader reader, ref AgilePasswordKeyEncryptor? password, ref int certificates, ref int ignored, List<AgileCertificateKeyEncryptor> certificateEncryptors)
    {
        int depth = reader.Depth;
        if (reader.IsEmptyElement)
        {
            reader.Skip();
            return null;
        }

        reader.Read();
        while (!reader.EOF && reader.Depth > depth)
        {
            if (reader.NodeType != XmlNodeType.Element || reader.NamespaceURI != EncryptionNamespace || reader.LocalName != "keyEncryptor")
            {
                reader.Skip();
                continue;
            }

            string? uri = reader.GetAttribute("uri");
            if (uri == PasswordKeyEncryptorNamespace && password is null)
            {
                string? error = ReadPasswordKeyEncryptor(reader, out password);
                if (error is not null)
                {
                    return error;
                }

                continue;
            }

            if (uri == CertificateKeyEncryptorNamespace)
            {
                certificates++;
                ReadCertificateKeyEncryptor(reader, certificateEncryptors);
                continue;
            }

            ignored++;
            reader.Skip();
        }

        return null;
    }

    // Reads the encryptedKey of a certificate key encryptor and leaves the reader after the key encryptor. A damaged one is not listed and
    // does not stop the password path; the number listed is bounded.
    private static void ReadCertificateKeyEncryptor(XmlReader reader, List<AgileCertificateKeyEncryptor> list)
    {
        int depth = reader.Depth;
        if (reader.IsEmptyElement)
        {
            reader.Skip();
            return;
        }

        reader.Read();
        while (!reader.EOF && reader.Depth > depth)
        {
            if (reader.NodeType == XmlNodeType.Element
                && reader.NamespaceURI == CertificateKeyEncryptorNamespace
                && reader.LocalName == "encryptedKey"
                && list.Count < SecurityLimits.MaxCertificateKeyEncryptors
                && TryDecode(reader.GetAttribute("X509Certificate"), SecurityLimits.MaxCertificateBytes, out ImmutableArray<byte> certificate)
                && TryDecode(reader.GetAttribute("encryptedKeyValue"), MaxEncryptedValueBytes, out ImmutableArray<byte> keyValue)
                && TryDecode(reader.GetAttribute("certVerifier"), MaxHashSize, out ImmutableArray<byte> verifier))
            {
                list.Add(new AgileCertificateKeyEncryptor(certificate, keyValue, verifier));
            }

            reader.Skip();
        }

        reader.Skip();
    }

    // Leaves the reader on the end tag of the key encryptor.
    private static string? ReadPasswordKeyEncryptor(XmlReader reader, out AgilePasswordKeyEncryptor? result)
    {
        result = null;
        int depth = reader.Depth;
        if (reader.IsEmptyElement)
        {
            reader.Skip();
            return "The password key encryptor of the agile EncryptionInfo has no encryptedKey element.";
        }

        reader.Read();
        while (!reader.EOF && reader.Depth > depth)
        {
            if (reader.NodeType == XmlNodeType.Element && reader.NamespaceURI == PasswordKeyEncryptorNamespace && reader.LocalName == "encryptedKey")
            {
                if (result is not null)
                {
                    return "The password key encryptor of the agile EncryptionInfo has more than one encryptedKey element.";
                }

                string? error = ReadEncryptedKey(reader, out result);
                if (error is not null)
                {
                    return error;
                }
            }

            reader.Skip();
        }

        return result is null ? "The password key encryptor of the agile EncryptionInfo has no encryptedKey element." : null;
    }

    private static string? ReadEncryptedKey(XmlReader reader, out AgilePasswordKeyEncryptor? result)
    {
        result = null;
        if (!uint.TryParse(reader.GetAttribute("spinCount"), NumberStyles.None, CultureInfo.InvariantCulture, out uint spinCount))
        {
            return "The spinCount of the password key encryptor is missing or not a number.";
        }

        string? error = ReadCipherParameters(reader, "encryptedKey", out AgileCipherParameters? parameters);
        if (error is not null || parameters is null)
        {
            return error;
        }

        if (!TryDecode(reader.GetAttribute("encryptedVerifierHashInput"), MaxEncryptedValueBytes, out ImmutableArray<byte> verifierInput)
            || !TryDecode(reader.GetAttribute("encryptedVerifierHashValue"), MaxEncryptedValueBytes, out ImmutableArray<byte> verifierValue)
            || !TryDecode(reader.GetAttribute("encryptedKeyValue"), MaxEncryptedValueBytes, out ImmutableArray<byte> keyValue))
        {
            return "An encrypted value of the password key encryptor is missing or not base64 within its limit.";
        }

        if (!IsEncryptedValue(verifierInput, parameters.BlockSize, parameters.SaltSize)
            || !IsEncryptedValue(verifierValue, parameters.BlockSize, parameters.HashSize)
            || !IsEncryptedValue(keyValue, parameters.BlockSize, parameters.KeyBits / 8))
        {
            return "An encrypted value of the password key encryptor is not whole blocks of at least the size of its plain value.";
        }

        result = new AgilePasswordKeyEncryptor(spinCount, parameters, verifierInput, verifierValue, keyValue);
        return null;
    }

    // Reads the attributes that keyData and encryptedKey share and checks them against each other (FR-SEC-022).
    private static string? ReadCipherParameters(XmlReader reader, string elementName, out AgileCipherParameters? result)
    {
        result = null;
        if (!TryGetNumber(reader, "saltSize", out int saltSize)
            || !TryGetNumber(reader, "blockSize", out int blockSize)
            || !TryGetNumber(reader, "keyBits", out int keyBits)
            || !TryGetNumber(reader, "hashSize", out int hashSize))
        {
            return elementName + " of the agile EncryptionInfo has a size attribute that is missing or not a number.";
        }

        string? cipherName = reader.GetAttribute("cipherAlgorithm");
        string? chainingName = reader.GetAttribute("cipherChaining");
        string? hashName = reader.GetAttribute("hashAlgorithm");
        if (cipherName is null || chainingName is null || hashName is null)
        {
            return elementName + " of the agile EncryptionInfo has no cipher, chaining or hash attribute.";
        }

        if (saltSize is < 1 or > MaxSaltSize)
        {
            return elementName + " of the agile EncryptionInfo has a saltSize outside 1 to 65,536.";
        }

        if (!TryDecode(reader.GetAttribute("saltValue"), MaxSaltSize, out ImmutableArray<byte> salt) || salt.Length != saltSize)
        {
            return elementName + " of the agile EncryptionInfo has a saltValue that is missing, not base64 or not saltSize bytes long.";
        }

        EncryptionCipherAlgorithm cipher = ParseCipher(cipherName);
        EncryptionHashAlgorithm hash = ParseHash(hashName);
        int? expectedBlock = CipherBlockSize(cipher);
        if (expectedBlock is { } block ? blockSize != block : blockSize is < 2 or > MaxBlockSize)
        {
            return elementName + " of the agile EncryptionInfo has a blockSize that does not match its cipher.";
        }

        if (!IsKeyBitsValid(cipher, keyBits))
        {
            return elementName + " of the agile EncryptionInfo has keyBits that its cipher does not allow.";
        }

        if (HashOutputSize(hash) is { } output ? hashSize != output : hashSize is < 1 or > MaxHashSize)
        {
            return elementName + " of the agile EncryptionInfo has a hashSize that does not match its hash algorithm.";
        }

        result = new AgileCipherParameters(saltSize, blockSize, keyBits, hashSize, cipher, ParseChaining(chainingName), hash, salt);
        return null;
    }

    private static string? ReadRawIntegrity(XmlReader reader, out RawIntegrity? result)
    {
        result = null;
        if (!TryDecode(reader.GetAttribute("encryptedHmacKey"), MaxEncryptedValueBytes, out ImmutableArray<byte> key)
            || !TryDecode(reader.GetAttribute("encryptedHmacValue"), MaxEncryptedValueBytes, out ImmutableArray<byte> value))
        {
            return "An HMAC value of the agile EncryptionInfo is missing or not base64 within its limit.";
        }

        result = new RawIntegrity(key, value);
        return null;
    }

    // A value of the cipher: a positive whole number of blocks that holds at least the plain value.
    private static bool IsEncryptedValue(ImmutableArray<byte> value, int blockSize, int minimumLength)
    {
        return value.Length > 0 && value.Length % blockSize == 0 && value.Length >= minimumLength;
    }

    private static bool IsKeyBitsValid(EncryptionCipherAlgorithm cipher, int keyBits)
    {
        return cipher switch
        {
            EncryptionCipherAlgorithm.Aes => keyBits is 128 or 192 or 256,
            EncryptionCipherAlgorithm.Des => keyBits == 64,
            EncryptionCipherAlgorithm.TripleDes => keyBits == 192,
            EncryptionCipherAlgorithm.TripleDes112 => keyBits == 128,
            EncryptionCipherAlgorithm.Rc2 => keyBits is >= 40 and <= 128 && keyBits % 8 == 0,
            _ => keyBits is >= 8 and <= MaxKeyBits && keyBits % 8 == 0,
        };
    }

    private static bool TryGetNumber(XmlReader reader, string name, out int value)
    {
        return int.TryParse(reader.GetAttribute(name), NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }

    // Base64 is decoded only when its text could not decode to more than the limit, so that no value allocates beyond it.
    private static bool TryDecode(string? text, int maxBytes, out ImmutableArray<byte> bytes)
    {
        bytes = default;
        if (string.IsNullOrEmpty(text) || text.Length > ((maxBytes + 2) / 3 * 4))
        {
            return false;
        }

        byte[] decoded;
        try
        {
            decoded = Convert.FromBase64String(text);
        }
        catch (FormatException)
        {
            return false;
        }

        if (decoded.Length == 0 || decoded.Length > maxBytes)
        {
            return false;
        }

        bytes = ImmutableCollectionsMarshal.AsImmutableArray(decoded);
        return true;
    }

    // Spellings are case-sensitive (SR-SEC-003); a name that is not listed is Unknown, which a decryptor rejects with PS3207.
    private static EncryptionCipherAlgorithm ParseCipher(string name)
    {
        return name switch
        {
            "AES" => EncryptionCipherAlgorithm.Aes,
            "RC2" => EncryptionCipherAlgorithm.Rc2,
            "DES" => EncryptionCipherAlgorithm.Des,
            "3DES" => EncryptionCipherAlgorithm.TripleDes,
            "3DES_112" => EncryptionCipherAlgorithm.TripleDes112,
            _ => EncryptionCipherAlgorithm.Unknown,
        };
    }

    private static EncryptionCipherChaining ParseChaining(string name)
    {
        return name switch
        {
            "ChainingModeCBC" => EncryptionCipherChaining.Cbc,
            "ChainingModeCFB" => EncryptionCipherChaining.Cfb,
            _ => EncryptionCipherChaining.Unknown,
        };
    }

    private static EncryptionHashAlgorithm ParseHash(string name)
    {
        return name switch
        {
            "SHA1" => EncryptionHashAlgorithm.Sha1,
            "SHA256" => EncryptionHashAlgorithm.Sha256,
            "SHA384" => EncryptionHashAlgorithm.Sha384,
            "SHA512" => EncryptionHashAlgorithm.Sha512,
            "MD5" => EncryptionHashAlgorithm.Md5,
            "MD4" => EncryptionHashAlgorithm.Md4,
            "MD2" => EncryptionHashAlgorithm.Md2,
            "RIPEMD-128" => EncryptionHashAlgorithm.Ripemd128,
            "RIPEMD-160" => EncryptionHashAlgorithm.Ripemd160,
            "WHIRLPOOL" => EncryptionHashAlgorithm.Whirlpool,
            _ => EncryptionHashAlgorithm.Unknown,
        };
    }

    // ---- standard ----

    private static EncryptionInfoReadResult ReadStandard(EncryptedContainerInfo container, ReadOnlySpan<byte> info)
    {
        const int SizeField = EncryptedContainerDetector.EncryptionInfoHeadLength;
        const int HeaderStart = SizeField + sizeof(uint);
        if (info.Length < HeaderStart)
        {
            return Damaged(container, "The standard EncryptionInfo is too short to hold the header size.");
        }

        uint headerSize = BinaryPrimitives.ReadUInt32LittleEndian(info[SizeField..]);
        if (headerSize < StandardFixedHeaderBytes || headerSize > MaxStandardHeaderBytes)
        {
            return Damaged(container, "The header of the standard EncryptionInfo has an invalid size.");
        }

        int verifierStart = HeaderStart + (int)headerSize;
        if (info.Length < verifierStart)
        {
            return Damaged(container, "The standard EncryptionInfo is too short to hold its header.");
        }

        EncryptionVersion version = container.Version ?? default;
        ReadOnlySpan<byte> header = info.Slice(HeaderStart, (int)headerSize);
        uint flags = BinaryPrimitives.ReadUInt32LittleEndian(header);
        uint sizeExtra = BinaryPrimitives.ReadUInt32LittleEndian(header[4..]);
        uint algorithm = BinaryPrimitives.ReadUInt32LittleEndian(header[8..]);
        uint hash = BinaryPrimitives.ReadUInt32LittleEndian(header[12..]);
        uint keySize = BinaryPrimitives.ReadUInt32LittleEndian(header[16..]);
        uint providerType = BinaryPrimitives.ReadUInt32LittleEndian(header[20..]);
        if (flags != version.Flags)
        {
            return Damaged(container, "The flags of the standard EncryptionHeader differ from the flags of the EncryptionInfo.");
        }

        if (sizeExtra != 0)
        {
            return Damaged(container, "The SizeExtra of the standard EncryptionHeader is not 0.");
        }

        // AlgID 0 means AES-128, which the flags select (FR-SEC-040); the key size must then be 128.
        int? expectedBits = algorithm switch
        {
            0 or AlgIdAes128 => 128,
            AlgIdAes192 => 192,
            AlgIdAes256 => 256,
            _ => null,
        };
        if (expectedBits is { } bits ? keySize != bits : keySize is 0 or > MaxKeyBits)
        {
            return Damaged(
                container,
                expectedBits is null
                    ? "The key size of the standard EncryptionInfo is missing or out of range."
                    : "The key size of the standard EncryptionInfo does not match its algorithm.");
        }

        ReadOnlySpan<byte> cspBytes = header[StandardFixedHeaderBytes..];
        if ((cspBytes.Length & 1) != 0)
        {
            return Damaged(container, "The CSP name of the standard EncryptionHeader is not whole UTF-16 code units.");
        }

        ReadOnlySpan<byte> verifier = info[verifierStart..];
        if (verifier.Length < StandardVerifierBytes)
        {
            return Damaged(container, "The standard EncryptionInfo is too short to hold its verifier.");
        }

        uint saltSize = BinaryPrimitives.ReadUInt32LittleEndian(verifier);
        if (saltSize != StandardSaltSize)
        {
            return Damaged(container, "The salt of the standard EncryptionVerifier is not 16 bytes.");
        }

        int offset = sizeof(uint);
        byte[] salt = verifier.Slice(offset, StandardSaltSize).ToArray();
        offset += StandardSaltSize;
        byte[] encryptedVerifier = verifier.Slice(offset, 16).ToArray();
        offset += 16;
        uint verifierHashSize = BinaryPrimitives.ReadUInt32LittleEndian(verifier[offset..]);
        offset += sizeof(uint);
        if (verifierHashSize != StandardVerifierHashSize)
        {
            return Damaged(container, "The verifier hash of the standard EncryptionVerifier is not 20 bytes.");
        }

        byte[] encryptedHash = verifier.Slice(offset, StandardEncryptedVerifierHashSize).ToArray();
        var standard = new StandardEncryptionInfo(
            version,
            flags,
            algorithm,
            hash,
            (int)keySize,
            providerType,
            CspNameOf(cspBytes),
            ImmutableCollectionsMarshal.AsImmutableArray(salt),
            ImmutableCollectionsMarshal.AsImmutableArray(encryptedVerifier),
            (int)verifierHashSize,
            ImmutableCollectionsMarshal.AsImmutableArray(encryptedHash));
        return new EncryptionInfoReadResult(container, null, standard);
    }

    // The CSP name is null-terminated UTF-16LE (SR-SEC-004); a missing terminator is tolerated and the name ends where the header does.
    // The header of the RC4 CryptoAPI session of a PPT (T32.02.01) has the same layout and reads its name here.
    internal static string CspNameOf(ReadOnlySpan<byte> bytes)
    {
        int length = 0;
        while (length + 1 < bytes.Length && (bytes[length] != 0 || bytes[length + 1] != 0))
        {
            length += 2;
        }

        return Encoding.Unicode.GetString(bytes[..length]);
    }

    // ---- results ----

    private static EncryptionInfoReadResult Damaged(EncryptedContainerInfo container, string message)
    {
        return Rejected(container, DiagnosticDescriptors.InvalidEncryptionParametersOrStructure, message, isStructural: true);
    }

    private static EncryptionInfoReadResult Rejected(EncryptedContainerInfo container, DiagnosticDescriptor descriptor, string message, bool isStructural)
    {
        return new EncryptionInfoReadResult(
            container with { Rejection = new EncryptionRejection(descriptor, message, EncryptionInfoName, isStructural) },
            null,
            null);
    }

    private sealed record RawIntegrity(ImmutableArray<byte> EncryptedHmacKey, ImmutableArray<byte> EncryptedHmacValue);
}
